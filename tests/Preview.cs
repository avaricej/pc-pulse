using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
namespace Pulse
{
    // Built only with -Preview. Never read system sensors or enumerate running applications.
    sealed partial class PanelForm
    {
        internal void DrawExample(string destination)
        {
            var end = new DateTimeOffset(2026, 1, 1, 14, 8, 0, TimeSpan.Zero);
            FormBorderStyle = FormBorderStyle.None;
            MinimumSize = Size.Empty;
            scale = 1.25f;
            ClientSize = new Size(Px(1080), Px(726));
            Arrange();
            started = DateTimeOffset.Now.AddMinutes(-8);
            var rng = new Random(15);
            for (int i = 0; i <= 120; i++)
            {
                double wave = Math.Exp(-Math.Pow((i - 76) / 13.0, 2));
                double burst = Math.Exp(-Math.Pow((i - 35) / 8.0, 2));
                var sample = new Sample
                {
                    At = end.AddSeconds(i - 120),
                    Cpu = 14 + burst * 25 + wave * 19 + rng.Next(2, 11),
                    Gpu = 7 + burst * 9 + wave * 44 + rng.Next(0, 6),
                    CpuW = 17.6,
                    GpuW = 13.4,
                    GpuT = 47,
                    CoreT = 47 + wave * 18 + burst * 9 + rng.Next(0, 5),
                    CpuT = 49,
                    Spot = 56,
                    MemoryT = 54,
                    Ram = 42,
                    FreeMb = 9503,
                    Fan = 1750,
                    ProcessCount = 138,
                    Hw = "ok",
                    CpuState = "active",
                    PackageSource = "LibreHardwareMonitor",
                    CoreSource = "LibreHardwareMonitor",
                    Thermal = 0,
                    GpuSource = "NVML 0"
                };
                readings.Enqueue(sample);
                last = sample;
                peakCpu = Math.Max(peakCpu, sample.Cpu);
                peakTemp = Math.Max(peakTemp, sample.CoreT);
            }
            last.Groups.Add(new AppLoad { Name = "VideoEditor.exe", Cpu = 8.2, MB = 1776, Pid = 1012 });
            last.Groups.Add(new AppLoad { Name = "Browser.exe", OtherIds = " × 4", Cpu = 4.6, MB = 853, Pid = 3044 });
            last.Groups.Add(new AppLoad { Name = "AudioPlayer.exe", Cpu = 2.2, MB = 81, Pid = 4108 });
            last.Groups.Add(new AppLoad { Name = "Explorer.exe", Cpu = 1.3, MB = 128, Pid = 2304 });
            last.Groups.Add(new AppLoad { Name = "Notes.exe", Cpu = 0.3, MB = 39, Pid = 5876 });
            last.Groups.Add(new AppLoad { Name = "PCPulse.exe", Cpu = 0.1, MB = 42, Pid = 6884 });
            notes.Add(Tuple.Create(end.AddSeconds(-10), "Архив ZIP сохранён", teal));
            notes.Add(Tuple.Create(end.AddSeconds(-42), "Отмечен шум", orange));
            notes.Add(Tuple.Create(end.AddMinutes(-8), "Начало записи", teal));
            SaveExample(destination, false);
            // Exercise the small-window layout without connecting to a job or starting the sampler.
            paused = true;
            rec.Text = "Продолжить";
            rec.Glyph = Symbol.Play;
            foreach (var point in readings)
            {
                point.CpuT = point.CoreT = point.Spot = point.MemoryT = point.Fan = -1;
                point.Hw = "";
                point.CpuState = "driver_missing";
                point.PackageSource = point.CoreSource = "";
            }
            peakTemp = -1;
            foreach (var factor in new[] { 1f, 1.25f, 1.5f, 1.75f, 2f })
            {
                scale = factor;
                ClientSize = new Size(Px(906), Px(600));
                Arrange();
                emergency.Visible = true;
                emergency.Enabled = true;
                if (emergency.Left < Px(396) || info.Left < Px(398))
                    throw new InvalidOperationException("Status and actions overlap");
                foreach (Control button in Controls)
                {
                    if (!ClientRectangle.Contains(button.Bounds))
                        throw new InvalidOperationException("Clipped action: " + button.Text);
                    foreach (Control other in Controls)
                        if (button != other && other.Bounds.IntersectsWith(button.Bounds))
                            throw new InvalidOperationException("Overlapping actions: " + button.Text);

                    using (var image = new Bitmap(button.Width, button.Height))
                    {
                        using (var g = Graphics.FromImage(image)) g.Clear(Color.Black);
                        button.DrawToBitmap(image, new Rectangle(Point.Empty, button.Size));
                        foreach (int x in new[] { 0, button.Width - 1 })
                        foreach (int y in new[] { 0, button.Height - 1 })
                            if (image.GetPixel(x, y).ToArgb() != button.BackColor.ToArgb())
                                throw new InvalidOperationException("Button corner: " + button.Text);
                    }
                }
                if (factor == 1.5f)
                {
                    SaveExample(Path.Combine(Program.Home, "preview-compact.png"), true);
                    paused = false;
                    showCpuAction = true;
                    rec.Text = "Пауза";
                    rec.Glyph = Symbol.Pause;
                    SaveExample(Path.Combine(Program.Home, "preview-enable.png"), false);
                }
                foreach (bool install in new[] { false, true })
                using (var dlg = CpuSetup.Prompt(install, false, factor))
                {
                    foreach (Control widget in dlg.Controls)
                    {
                        if (!dlg.ClientRectangle.Contains(widget.Bounds))
                            throw new InvalidOperationException("Dialog bounds: " + widget.Text);
                        if (widget is Label && TextRenderer.MeasureText(widget.Text, widget.Font,
                                new Size(widget.Width, int.MaxValue), TextFormatFlags.WordBreak).Height > widget.Height)
                            throw new InvalidOperationException("Dialog text: " + widget.Text);
                    }
                    if (factor != 1.25f) continue;
                    dlg.FormBorderStyle = FormBorderStyle.None;
                    using (var stamp = new Bitmap(dlg.Width, dlg.Height))
                    {
                        dlg.DrawToBitmap(stamp, new Rectangle(Point.Empty, dlg.Size));
                        foreach (Control c in dlg.Controls) c.DrawToBitmap(stamp, c.Bounds);
                        stamp.Save(Path.Combine(Program.Home, install ? "preview-install.png" : "preview-access.png"), ImageFormat.Png);
                    }
                }
            }
        }
        void SaveExample(string destination, bool withStop)
        {
            using (var bmp = new Bitmap(Width, Height))
            {
                DrawToBitmap(bmp, new Rectangle(Point.Empty, Size));
                foreach (Control b in Controls)
                if ((withStop || b != emergency) && (showCpuAction || b != cpuEnable))
                    b.DrawToBitmap(bmp, b.Bounds);
                bmp.Save(destination, ImageFormat.Png);
            }
        }
    }
    static class Preview
    {
        [STAThread]
        static int Main()
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var log = new Log(Path.Combine(Program.Home, "Preview")))
                using (var form = new PanelForm(log, new Link(null), true, true, false))
                    form.DrawExample(Path.Combine(Program.Home, "preview.png"));
                return 0;
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(Program.Home, "preview-error.txt"), ex.ToString());
                return 1;
            }
        }
    }
}
