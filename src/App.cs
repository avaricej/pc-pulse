using System;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Reflection;
[assembly: AssemblyTitle("PC Pulse")]
[assembly: AssemblyProduct("PC Pulse")]
[assembly: AssemblyCopyright("Copyright (c) 2026 avaricej")]
[assembly: AssemblyInformationalVersion("1.2.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
[assembly: AssemblyVersion("1.2.0.0")]
namespace Pulse
{
    static class Program
    {
        public static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--cpu-reader")
            {
                try { Embedded.Initialize(); Environment.ExitCode = CpuChannel.Reader(args); }
                catch (Exception) { Environment.ExitCode = 1; }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool test = args.Contains("--test");
            try
            {
                Embedded.Initialize();
                if (args.Contains("--licenses"))
                {
                    using (var dialog = new SaveFileDialog { FileName = "THIRD-PARTY.txt", Filter = "Текст|*.txt" })
                        if (dialog.ShowDialog() == DialogResult.OK) Embedded.SaveNotices(dialog.FileName);
                    return;
                }
                var path = args.Contains("--local") || test ? Path.Combine(Home, "Logs") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCPulse", "Logs");
                int index = Array.IndexOf(args, "--watch");
                if (index >= 0 && index + 1 == args.Length)
                    throw new ArgumentException("Укажите папку после --watch.");
                string name = index >= 0 ? args[index + 1] : null;
                using (var log = new Log(path))
                using (var w = new PanelForm(log, new Link(name), test, args.Contains("--no-nv"), args.Contains("--tray"), args.Contains("--no-lhm")))
                    Application.Run(w);
            }
            catch (Exception ex)
            {
                if (test)
                {
                    Environment.ExitCode = 1;
                    File.WriteAllText(Path.Combine(Home, "test-error.txt"), ex.ToString());
                }
                else
                    MessageBox.Show("Не удалось запустить мониторинг.\n" + ex.Message, "PC Pulse", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
    static class Art
    {
        public static Color C(string value) => ColorTranslator.FromHtml("#" + value);
        public static GraphicsPath Round(RectangleF r, float v)
        {
            var p = new GraphicsPath();
            var n = v * 2;
            p.AddArc(r.Left, r.Top, n, n, 180, 90);
            p.AddArc(r.Right - n, r.Top, n, n, 270, 90);
            p.AddArc(r.Right - n, r.Bottom - n, n, n, 0, 90);
            p.AddArc(r.Left, r.Bottom - n, n, n, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
    enum Symbol { Flag, Download, Sensors, Pause, Play, Folder, Tray, Stop }

    sealed class ActionButton : Button
    {
        readonly Color fill;
        readonly bool light;
        bool hover, keyDown;
        public float UiScale { get; set; } = 1f;
        public Symbol Glyph { get; set; }

        public ActionButton(string caption, string color, Symbol glyph)
        {
            Text = caption;
            Glyph = glyph;
            fill = Art.C(color);
            light = color == "FFFFFF";
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            DoubleBuffered = true;
            UseVisualStyleBackColor = false;
            BackColor = Art.C("F2F5F9");
            SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { keyDown = true; Invalidate(); }
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { keyDown = false; Invalidate(); }
            base.OnKeyUp(e);
        }
        protected override void OnLostFocus(EventArgs e) { keyDown = false; base.OnLostFocus(e); Invalidate(); }

        void IconAt(Graphics g, Color color, float x, float y)
        {
            var state = g.Save();
            g.TranslateTransform(x, y);
            using (var p = new Pen(color, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (Glyph)
                {
                    case Symbol.Flag:
                        g.DrawLine(p, 3, 1, 3, 15);
                        g.DrawLines(p, new[] { new Point(3,2), new Point(13,2), new Point(11,6), new Point(13,10), new Point(3,10) });
                        break;
                    case Symbol.Download:
                        g.DrawLine(p, 8, 1, 8, 10);
                        g.DrawLines(p, new[] { new Point(4,6), new Point(8,10), new Point(12,6) });
                        g.DrawLines(p, new[] { new Point(1,11), new Point(1,14), new Point(15,14), new Point(15,11) });
                        break;
                    case Symbol.Sensors:
                        g.DrawLines(p, new[] { new Point(1,8), new Point(4,8), new Point(6,2), new Point(10,14), new Point(12,8), new Point(15,8) });
                        break;
                    case Symbol.Pause:
                        p.Width = 2.6f;
                        g.DrawLine(p, 5, 3, 5, 13);
                        g.DrawLine(p, 11, 3, 11, 13);
                        break;
                    case Symbol.Play:
                        g.DrawPolygon(p, new[] { new Point(4,2), new Point(14,8), new Point(4,14) });
                        break;
                    case Symbol.Folder:
                        g.DrawPolygon(p, new[] { new Point(1,3), new Point(6,3), new Point(8,5), new Point(15,5), new Point(15,14), new Point(1,14) });
                        break;
                    case Symbol.Tray:
                        g.DrawLines(p, new[] { new Point(3,5), new Point(8,10), new Point(13,5) });
                        g.DrawLine(p, 2, 14, 14, 14);
                        break;
                    case Symbol.Stop:
                        g.DrawRectangle(p, 3, 3, 10, 10);
                        break;
                }
            }
            g.Restore(state);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            // Flat Button can skip background erasure. Paint every pixel, including the four corners.
            g.Clear(BackColor);
            if (Width < 2 || Height < 2) return;
            var state = g.Save();
            g.ScaleTransform(UiScale, UiScale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float w = Width / UiScale, h = Height / UiScale;
            bool pressed = Enabled && (keyDown || (Capture && hover && MouseButtons == MouseButtons.Left));
            Color bg = !Enabled ? Art.C("E1E7EE") :
                light ? Art.C(pressed ? "DCE8F6" : hover ? "EDF5FF" : "FFFFFF") :
                pressed ? ControlPaint.Dark(fill, .13f) : hover ? ControlPaint.Light(fill, .08f) : fill;
            Color fg = !Enabled ? Art.C("62768B") : light ? Art.C("233C59") : Color.White;
            using (var shape = Art.Round(new RectangleF(.65f, .65f, w - 1.3f, h - 1.3f), 8))
            using (var brush = new SolidBrush(bg))
            {
                g.FillPath(brush, shape);
                if (light)
                using (var pen = new Pen(Art.C(hover && Enabled ? "8CAED4" : "C8D6E6")))
                    g.DrawPath(pen, shape);
            }
            if (Focused && ShowFocusCues)
            using (var ring = Art.Round(new RectangleF(3, 3, w - 6, h - 6), 6))
            using (var pen = new Pen(light ? Art.C("2563D9") : Color.White, 1.4f))
                g.DrawPath(pen, ring);

            bool shortcut = Glyph == Symbol.Flag;
            float center = h / 2 + (pressed ? 1 : 0);
            using (var font = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(fg))
            using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                float label = Math.Min(w - (shortcut ? 70 : 38), (float)Math.Ceiling(g.MeasureString(Text, font).Width));
                float x = (w - label - 22 - (shortcut ? 32 : 0)) / 2;
                IconAt(g, fg, x, center - 8);
                g.DrawString(Text, font, brush, new RectangleF(x + 22, center - 12, label, 24), sf);
                if (shortcut)
                {
                    var badge = new RectangleF(w - x - 25, center - 10, 25, 20);
                    using (var shape = Art.Round(badge, 4))
                    using (var key = new Font("Segoe UI", 11, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var border = new Pen(Color.FromArgb(145, fg)))
                    {
                        g.DrawPath(border, shape);
                        sf.Alignment = StringAlignment.Center;
                        g.DrawString("F8", key, brush, badge, sf);
                    }
                }
            }
            g.Restore(state);
        }
    }
    sealed partial class PanelForm : Form
    {
        static readonly Color ink = Art.C("172C45"), muted = Art.C("556B82"), edge = Art.C("D9E2ED"), paper = Color.White,
            blue = Art.C("2364DA"), teal = Art.C("00846D"), orange = Art.C("CC661A"), violet = Art.C("7954C3"), red = Art.C("BC333E");
        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        readonly List<Tuple<DateTimeOffset, string, Color>> notes = new List<Tuple<DateTimeOffset, string, Color>>();
        readonly Queue<Sample> readings = new Queue<Sample>();
        readonly Log log; readonly Link link; readonly bool test, quietGpu, bootTray, noLibre;
        readonly NotifyIcon tray; readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly ToolTip tip = new ToolTip();
        ActionButton marker, zip, open, hide, rec, emergency, info;
        ToolStripMenuItem trayStop, trayMark;
        Sample last; DateTimeOffset started;
        float scale = 1; bool closing, paused, sortingRam, saving; int offset, visibleRows;
        int runningSamples; bool checkedShot; string priorAlert = "", failure = ""; DateTimeOffset lastNotify = DateTimeOffset.MinValue;
        double peakCpu = -1, peakTemp = -1, peakGpu = -1;
        readonly ManualResetEvent done = new ManualResetEvent(false); Thread worker;
        volatile bool suspended = false;
        ActionButton Btn(string text, string color, Symbol glyph, Action a, string help)
        {
            var b = new ActionButton(text, color, glyph);
            b.Click += (o, e) => a();
            Controls.Add(b);
            tip.SetToolTip(b, help);
            return b;
        }
        public PanelForm(Log log, Link link, bool test, bool noNv, bool startTray, bool noLhm = false)
        {
            this.log = log;
            this.link = link;
            this.test = test;
            quietGpu = noNv;
            noLibre = noLhm;
            bootTray = startTray;
            Text = "PC Pulse   •   Локальный монитор";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor = Art.C("F2F5F9");
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            using (var g = CreateGraphics())
                scale = g.DpiX / 96f;
            var area = Screen.FromControl(this).WorkingArea;
            scale = Math.Max(.65f, Math.Min(scale, Math.Min((area.Width - 30) / 910f, (area.Height - 54) / 600f)));
            MinimumSize = new Size(Px(906) + 16, Px(600) + 40);
            ClientSize = new Size(Math.Min(Px(1080), area.Width - 24), Math.Min(Px(726), area.Height - 52));
            StartPosition = FormStartPosition.CenterScreen;
            marker = Btn("Отметить шум", "087664", Symbol.Flag, Mark, "Отметить момент в журнале. F8 работает, когда окно активно.");
            marker.AccessibleName = "Отметить шум, F8";
            zip = Btn("Сохранить ZIP", "1C3859", Symbol.Download, Export, "Сохранить последние 15 минут наблюдений в локальный архив");
            open = Btn("Журналы", "FFFFFF", Symbol.Folder, Folder, "Открыть папку текущего сеанса");
            rec = Btn("Пауза", "FFFFFF", Symbol.Pause, Pause, "Приостановить или продолжить сбор показаний. Приложения продолжат работать.");
            hide = Btn("В трей", "FFFFFF", Symbol.Tray, HideToTray, "Скрыть окно и продолжить запись в фоне");
            info = Btn("Датчики", "FFFFFF", Symbol.Sensors, Details, "Подробные данные, источники и ограничения");
            cpuEnable = Btn("Включить датчик", "087664", Symbol.Sensors, EnableCpu, "Подключить датчик температуры процессора");
            cpuEnable.BackColor = Color.White;
            cpuEnable.Visible = false;
            emergency = Btn("Стоп задачи", "B42634", Symbol.Stop, RequestStop, "Остановить только подключённую задачу и записать метку");
            tray = new NotifyIcon { Icon = Icon, Text = "PC Pulse", ContextMenuStrip = menu, Visible = !test };
            tray.DoubleClick += (s, e) => Restore();
            menu.Items.Add("Открыть PC Pulse", null, (s, e) => Restore());
            trayMark = (ToolStripMenuItem)menu.Items.Add("Отметить шум", null, (s, e) => Mark());
            trayStop = (ToolStripMenuItem)menu.Items.Add("Остановить задачу", null, (s, e) => RequestStop());
            trayStop.Visible = link.Linked;
            menu.Items.Add("Сохранить ZIP за 15 минут", null, (s, e) => { Restore(); Export(); });
            menu.Items.Add("Завершить мониторинг", null, (s, e) => Close());
            KeyDown += (s, e) => { if (e.KeyCode == Keys.F8 && !e.Alt) { Mark(); e.Handled = true; } };
            Resize += (s, e) => { if (WindowState == FormWindowState.Minimized) HideToTray(); else Arrange(); };
            MouseWheel += (s, e) => { if (last != null) { offset = Math.Max(0, Math.Min(last.Groups.Count - visibleRows, offset - Math.Sign(e.Delta) * 3)); Invalidate(); } };
            MouseClick += (s, e) => { if (e.Y / scale >= ChartBottom + 40 && e.Y / scale <= ChartBottom + 72 && e.X / scale < Split) { sortingRam = !sortingRam; offset = 0; Invalidate(); } };
            if (test)
            {
                StartPosition = FormStartPosition.Manual;
                Location = new Point(-20000, -20000);
                ShowInTaskbar = false;
            }
            Arrange();
        }
        int Px(float n) => (int)Math.Round(scale * n);
        float W => ClientSize.Width / scale;
        float H => ClientSize.Height / scale;
        float Split => (float)Math.Round(W * .615);
        float ChartBottom => Math.Min(387, Math.Max(326, H * .52f));
        void Place(ActionButton b, float x, float y, float w, float h = 37)
        {
            b.UiScale = scale;
            b.SetBounds(Px(x), Px(y), Px(x + w) - Px(x), Px(y + h) - Px(y));
        }
        void Arrange()
        {
            if (emergency == null)
                return;
            Place(zip, W - 174, 17, 150, 40);
            Place(marker, W - 358, 17, 174, 40);
            Place(emergency, W - 504, 17, 136, 40);
            emergency.Visible = link.Linked;
            emergency.Enabled = trayStop.Enabled = link.Active;
            Place(hide, W - 119, H - 49, 95, 36);
            Place(open, W - 239, H - 49, 112, 36);
            Place(rec, W - 381, H - 49, 134, 36);
            Place(info, W - 498, H - 49, 109, 36);
            float meterWidth = (W - 84) / 4;
            Place(cpuEnable, W - 24 - meterWidth + 15, 151, meterWidth - 30, 31);
            Invalidate();
        }
        void Restore()
        {
            emergency.Visible = link.Linked;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            Invalidate();
        }
        void HideToTray()
        {
            if (!test)
            {
                Hide();
                WindowState = FormWindowState.Normal;
            }
        }
        void Folder()
        {
            try
            {
                Process.Start(new ProcessStartInfo(log.Session) { UseShellExecute = true });
            }
            catch (Exception e) { MessageBox.Show(e.Message); }
        }
        void Notify(string title, string body)
        {
            if (!test && tray.Visible)
            {
                tray.BalloonTipTitle = title;
                tray.BalloonTipText = body;
                tray.ShowBalloonTip(2500);
            }
        }
        void Note(string kind, string msg, Color c)
        {
            notes.Insert(0, Tuple.Create(DateTimeOffset.Now, msg, c));
            if (notes.Count > 64)
                notes.RemoveAt(notes.Count - 1);
            try
            {
                log.Event(kind, msg);
            }
            catch { failure = "Ошибка записи журнала"; }
            Invalidate();
        }
        void Mark()
        {
            if (closing)
                return;
            var msg = (test ? "Тестовая метка" : "Отмечен шум") + (paused ? " • пауза" : "");
            Note(test ? "TEST_MARK" : "MARK", msg, orange);
            if (!Visible)
                Notify("Метка добавлена", DateTime.Now.ToString("HH:mm:ss"));
        }
        void RequestStop()
        {
            try
            {
                if (link.Request())
                {
                    Note("STOP", "Запрошена остановка задачи", red);
                    Notify("Остановка запрошена", "Сигнал отправлен приложению.");
                }
                else
                    Note("INFO", "Нет активной задачи", muted);
            }
            catch { Note("ERROR", "Не удалось отправить сигнал остановки", red); }
            emergency.Enabled = trayStop.Enabled = link.Active;
        }
        void Pause()
        {
            paused = !paused;
            suspended = paused;
            if (paused) DisconnectCpu();
            UpdateCpuButton();
            rec.Glyph = paused ? Symbol.Play : Symbol.Pause;
            rec.Text = paused ? "Продолжить" : "Пауза";
            if (!paused)
            {
                readings.Clear();
                priorAlert = "";
                started = DateTimeOffset.Now;
            }
            Note(paused ? "PAUSE" : "RESUME", paused ? "Запись приостановлена" : "Запись продолжена", paused ? orange : teal);
            tray.Text = paused ? "PC Pulse • пауза" : "PC Pulse • запись";
            Invalidate();
        }
        async void Export()
        {
            if (saving)
                return;
            string path;
            using (var dlg = new SaveFileDialog { Title = "Сохранить локальный журнал за последние 15 минут", FileName = "PCPulse-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".zip", Filter = "Архив ZIP|*.zip", DefaultExt = "zip", AddExtension = true, OverwritePrompt = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;
                path = dlg.FileName;
            }
            saving = true;
            zip.Enabled = false;
            try
            {
                await Task.Run(() => log.Save(path));
                if (!closing)
                    Note("SAVED", "Архив ZIP сохранён", teal);
            }
            catch (Exception ex) { if (!closing) MessageBox.Show(this, ex.Message, "Ошибка сохранения"); }
            finally { saving = false; if (!closing) zip.Enabled = true; }
        }
        string CpuStatus(Sample s)
        {
            switch (s.CpuState)
            {
                case "active": return "Работает встроенный опрос через LibreHardwareMonitor и PawnIO.";
                case "disabled": return "Встроенный опрос выключен параметром --no-lhm.";
                case "driver_missing": return "Драйвер PawnIO не установлен. Нажмите «Включить датчик» для установки.";
                case "unsupported": return "Встроенный опрос доступен на Windows x64 с процессором Intel или AMD.";
                case "access_denied": return "Windows отказала в доступе к датчикам CPU.";
                case "no_data": return elevated ? "Драйвер есть, но данных CPU нет. Проверьте его работу и поддержку процессора." :
                    "PawnIO установлен. Для чтения может потребоваться разрешение администратора.";
                case "connecting": return "Ожидание первого показания CPU…";
                case "reader_wait": return "Нет свежих показаний CPU. Ожидание датчика…";
                case "reader_empty": return "После запроса доступа показаний CPU нет. Проверьте поддержку процессора и состояние драйвера.";
                case "reader_stopped": return "Связь с процессом чтения CPU прервалась.";
                default: return "Не удалось прочитать встроенные датчики CPU.";
            }
        }
        static string From(string source) => string.IsNullOrEmpty(source) ? "" : "  ·  " + source;
        void Details()
        {
            var r = last;
            if (r == null)
                return;
            string txt = CpuStatus(r) +
                "\n\nПроцессор   " + V(r.CpuT, " °C") + From(r.PackageSource) +
                "\nСамое горячее ядро   " + V(r.CoreT, " °C") + From(r.CoreSource) +
                "\nМощность   " + V(r.CpuW, " Вт", 1) + From(r.PowerSource);
            if (r.PerCore.Length > 0)
            {
                var cores = r.PerCore.Split(new[] { " | " }, StringSplitOptions.RemoveEmptyEntries);
                txt += "\n\nТемпература ядер, °C";
                for (int i = 0; i < Math.Min(24, cores.Length); i++)
                    txt += (i % 3 == 0 ? "\n" : "      ") + cores[i].Replace("=", "   ");
                if (cores.Length > 24) txt += "\nВсе ядра записаны в system.csv.";
            }
            if (r.Hw == "ok")
                txt += "\n\nПик HWiNFO   " + V(r.CpuHwMax, " °C") + "     Ограничение CPU сейчас   " +
                    Flag(r.Thermal) + "     За сеанс   " + Flag(r.PastThermal);
            txt += "\n\nGPU  •  " + r.GpuSource + "     " + V(r.GpuT, " °C") + "     " + V(r.GpuW, " Вт") + "     " + V(r.VideoRam, " МБ") + "    Резерв  " + V(r.Reserved, " МБ") +
                "\nГорячая точка  " + V(r.Spot, " °C") + "     Память GPU  " + V(r.MemoryT, " °C") +
                "\nВентилятор  " + V(r.Fan, " об/мин") + "     GPU  " + V(r.GpuFan, " об/мин") + "     NVML  " + V(r.NvFanPercent, "%") +
                "\n\nПрочерк означает отсутствие данных. Для дополнительных датчиков и резервного чтения CPU можно использовать HWiNFO с общей памятью." +
                "\n\nF8 сохраняет метку без записи звука. Архив содержит имена процессов. При закрытии окна запись завершается.";
            if (MayEnableCpu) ShowCpuDialog(txt);
            else MessageBox.Show(this, txt, "Датчики и журнал", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        string Flag(int x) => x < 0 ? "—" : x == 0 ? "нет" : "да";
        System.Windows.Forms.Timer deadline;
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            started = DateTimeOffset.Now;
            Note("START", "Начало записи", teal);
            if (Environment.GetCommandLineArgs().Contains("--capture") || test)
            {
                var clock = Stopwatch.StartNew();
                deadline = new System.Windows.Forms.Timer { Interval = 500 };
                deadline.Tick += (s, a) =>
                {
                    if (!saving && (clock.Elapsed.TotalSeconds > (test ? 18 : 1500) || File.Exists(Path.Combine(log.Session, "finish.request"))))
                    {
                        deadline.Stop();
                        if (!test)
                            try
                            {
                                log.Save(Path.Combine(log.Session, "capture.zip"));
                            }
                            catch (Exception) { Note("ERROR", "Ошибка архива", red); }
                        Close();
                    }
                };
                deadline.Start();
            }
            if (bootTray)
                BeginInvoke(new Action(HideToTray));
            worker = new Thread(Work) { IsBackground = true, Name = "Sensor reader", Priority = ThreadPriority.BelowNormal };
            worker.Start();
        }
        void Work()
        {
            Sensors reader = null;
            bool reset = false;
            int n = 0;
            try
            {
                while (!done.WaitOne(0))
                {
                    if (suspended)
                    {
                        if (reader != null)
                        {
                            reader.Dispose();
                            reader = null;
                        }
                        reset = true;
                        done.WaitOne(250);
                        continue;
                    }
                    var timer = Stopwatch.StartNew();
                    try
                    {
                        if (reader == null)
                            reader = new Sensors(!quietGpu, !noLibre, () => cpuChannel);
                        var r = reader.Read();
                        if (done.WaitOne(0))
                            break;
                        if (!suspended)
                        {
                            if (reset)
                            {
                                reset = false;
                                n = 0;
                            }
                            log.Write(r);
                            n++;
                            if (n % 60 == 0)
                            {
                                var space = new DriveInfo(Path.GetPathRoot(log.Root));
                                if (space.IsReady && space.AvailableFreeSpace < 256L * 1024 * 1024)
                                    throw new IOException("Осталось меньше 256 МБ на диске");
                            }
                            BeginInvoke(new Action(() => { if (!closing && !paused) Accept(r); }));
                        }
                    }
                    catch (Exception ex)
                    {
                        if (done.WaitOne(0))
                            break;
                        suspended = true;
                        BeginInvoke(new Action(() => { failure = "Сбой записи"; paused = true; DisconnectCpu(); UpdateCpuButton(); rec.Glyph = Symbol.Play; rec.Text = "Продолжить"; Note("ERROR", ex is IOException ? "Проверьте папку журнала и место на диске" : "Сбой чтения датчиков", red); Notify("Запись остановлена", ex.Message); }));
                    }
                    done.WaitOne((int)Math.Max(60, 1000 - timer.ElapsedMilliseconds));
                }
            }
            finally { reader?.Dispose(); }
        }
        void Accept(Sample r)
        {
            if (Visible && emergency.Visible != link.Linked)
                emergency.Visible = link.Linked;
            trayStop.Visible = link.Linked;
            failure = "";
            var old = last;
            last = r;
            UpdateCpuButton();
            if (old?.CpuState != r.CpuState && (r.CpuState == "reader_empty" || r.CpuState == "reader_stopped"))
                Note("SENSOR", r.CpuState == "reader_empty" ? "Нет показаний CPU" : "Потеряна связь с датчиком CPU", orange);
            runningSamples++;
            readings.Enqueue(r);
            while (readings.Count > 121)
                readings.Dequeue();
            peakCpu = Math.Max(peakCpu, r.Cpu);
            peakTemp = Math.Max(peakTemp, Math.Max(r.CpuT, r.CoreT));
            peakGpu = Math.Max(peakGpu, r.Gpu);
            if (old != null && old.Hw == "ok" && (r.Hw == "off" || r.Hw == "stale"))
                Note("SENSOR", "Нет свежих данных HWiNFO", orange);
            if (old != null && old.CpuSource != r.CpuSource)
            {
                if (r.CpuSource == "")
                    Note("SENSOR", "Температура CPU недоступна", orange);
                else
                    Note("SENSOR", "Температура CPU · " + r.CpuSource, teal);
            }
            if (r.Alert != "" && r.Alert != priorAlert)
            {
                Note("WARNING", r.Alert, r.Critical ? red : orange);
                if (!test && r.Critical && (r.At - lastNotify).TotalSeconds > 45)
                {
                    Notify("PC Pulse • показания", r.Alert);
                    lastNotify = r.At;
                }
            }
            if (priorAlert != "" && r.Alert == "")
                Note("CLEAR", "Сигнал больше не активен", muted);
            priorAlert = r.Alert;
            emergency.Enabled = trayStop.Enabled = link.Active;
            tray.Text = "PC Pulse   CPU " + V(r.Cpu, "%") + "   GPU " + V(r.Gpu, "%") + "   ОЗУ " + V(r.Ram, "%");
            if (Visible)
                Invalidate();
            if (test)
            {
                if (runningSamples == 3)
                    Mark();
                if (runningSamples == 6 && !checkedShot)
                {
                    checkedShot = true;
                    using (var shot = new Bitmap(Width, Height))
                    {
                        DrawToBitmap(shot, new Rectangle(Point.Empty, Size));
                        shot.Save(Path.Combine(Program.Home, "test.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                    log.Save(Path.Combine(log.Session, "sample.zip"));
                }
                if (runningSamples >= 9)
                    Close();
            }
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (saving && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                return;
            }
            deadline?.Stop();
            deadline?.Dispose();
            closing = true;
            DisconnectCpu();
            done.Set();
            tray.Visible = false;
            if (worker != null)
                worker.Join(1500);
            if (worker == null || !worker.IsAlive)
                Note("EXIT", "Мониторинг завершён", muted);
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tray?.Dispose();
                menu.Dispose();
                tip.Dispose();
                foreach (var f in fonts.Values)
                    f.Dispose();
                fonts.Clear();
            }
            base.Dispose(disposing);
        }
        string V(double n, string unit, int digits = 0) => n < 0 ? "—" : n.ToString("F" + digits, CultureInfo.CurrentCulture) + unit;
        Font F(float sz, bool bold)
        {
            string key = sz.ToString(CultureInfo.InvariantCulture) + (bold ? "b" : "r");
            Font f;
            if (!fonts.TryGetValue(key, out f))
                fonts[key] = f = new Font("Segoe UI", sz, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            return f;
        }
        void T(Graphics g, string s, float x, float y, float w, float h, float size, Color color, bool bold = false, bool right = false)
        {
            using (var b = new SolidBrush(color))
            using (var sf = new StringFormat { Alignment = right ? StringAlignment.Far : StringAlignment.Near, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(s, F(size, bold), b, new RectangleF(x, y, w, h), sf);
        }
        void Box(Graphics g, float x, float y, float w, float h, Color c)
        {
            using (var b = new SolidBrush(c))
                g.FillRectangle(b, x, y, w, h);
        }
        void Dot(Graphics g, float x, float y, float d, Color c)
        {
            using (var b = new SolidBrush(c))
                g.FillEllipse(b, x, y, d, d);
        }
        void Card(Graphics g, float x, float y, float w, float h)
        {
            using (var p = Art.Round(new RectangleF(x, y, w, h), 13))
            using (var pen = new Pen(edge))
            {
                g.FillPath(Brushes.White, p);
                g.DrawPath(pen, p);
            }
        }
        void Meter(Graphics g, int i, string title, string value, string foot, Color col, double n)
        {
            float width = (W - 84) / 4, x = 24 + (width + 12) * i;
            Card(g, x, 78, width, 113);
            Dot(g, x + 17, 96, 8, col);
            T(g, title, x + 31, 86, width - 39, 26, 14, muted, true);
            T(g, value == "—" ? "Нет данных" : value, x + 15, 107, width - 23, 43, value == "—" ? 20 : 30, value == "—" ? muted : ink, true);
            T(g, foot, x + 16, 147, width - 24, 24, 13, muted);
            if (n < 0) return;
            Box(g, x + 18, 176, width - 36, 4, Art.C("E8EEF6"));
            Box(g, x + 18, 176, (width - 36) * (float)Math.Min(1, n / 100), 4, col);
        }
        void Trace(Graphics g, Func<Sample, double> key, Color c, float x, float y, float w, float h)
        {
            if (readings.Count < 2)
                return;
            using (var pen = new Pen(c, 2.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                PointF? prev = null;
                DateTimeOffset before = DateTimeOffset.MinValue;
                foreach (var r in readings)
                {
                    double v = key(r), age = (last.At - r.At).TotalSeconds;
                    if (v < 0 || age > 120 || age < 0)
                    {
                        prev = null;
                        continue;
                    }
                    var pt = new PointF(x + w * (1 - (float)age / 120), y + h * (1 - (float)Math.Min(v, 100) / 100));
                    if (prev.HasValue && (r.At - before).TotalSeconds < 3)
                        g.DrawLine(pen, prev.Value, pt);
                    prev = pt;
                    before = r.At;
                }
                if (prev.HasValue)
                    Dot(g, prev.Value.X - 3, prev.Value.Y - 3, 6, c);
            }
        }
        void Legend(Graphics g, float x, string t, Color c)
        {
            Dot(g, x, 223, 8, c);
            T(g, t, x + 13, 215, 112, 24, 13, muted);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (marker == null)
                return;
            var g = e.Graphics;
            g.Clear(BackColor);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var a = last ?? new Sample();
            // Draw in the same logical coordinates as the heading, including at high DPI.
            using (var logo = Art.Round(new RectangleF(24, 15, 44, 44), 11))
            using (var pulse = new Pen(Art.C("53F4D0"), 2.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.FillPath(Brushes.MidnightBlue, logo);
                g.DrawLines(pulse, new[] { new Point(31,37), new Point(37,37), new Point(41,26), new Point(48,48), new Point(53,33), new Point(56,37), new Point(61,37) });
            }
            T(g, "PC Pulse", 77, 11, 138, 30, 22, ink, true);
            T(g, "Локальный монитор", 78, 38, 138, 20, 12, muted);
            Color status = failure != "" ? red : paused ? orange : teal;
            using (var badge = Art.Round(new RectangleF(220, 21, 171, 32), 16))
            using (var tint = new SolidBrush(failure != "" ? Art.C("FCE6E8") : paused ? Art.C("FDECD8") : Art.C("DDF4ED")))
                g.FillPath(tint, badge);
            Dot(g, 233, 33, 8, status);
            string elapsed = (DateTimeOffset.Now - started).ToString(@"hh\:mm\:ss");
            T(g, failure != "" ? failure : paused ? "Пауза" : last == null ? "Запуск…" : "Запись   " + elapsed, 246, 21, 142, 32, 13, status, true);
            double hot = Math.Max(a.CoreT, a.CpuT);
            Meter(g, 0, "Процессор", V(a.Cpu, "%"), "Пик " + V(peakCpu, "%") + (a.CpuW < 0 ? "" : "    •    " + V(a.CpuW, " Вт", 1)), blue, a.Cpu);
            Meter(g, 1, "Видеокарта", V(a.Gpu, "%"), a.GpuSource == "—" ? "Нет данных GPU" : V(a.GpuT, " °C") + "    •    " + V(a.GpuW, " Вт", 1), teal, a.Gpu);
            Meter(g, 2, "Память", last == null ? "—" : V(a.Ram, "%"), last == null ? "Подключение…" : "Свободно " + V(a.FreeMb / 1024, " ГБ", 1), violet, a.Ram);
            string cpuFoot = last == null ? "Подключение…" : hot < 0 ?
                (a.CpuState == "driver_missing" ? "PawnIO  ·  «Датчики»" : "См. «Датчики»") :
                "Пик " + V(peakTemp, " °C") + "   •   " + (a.Thermal == 1 ? "Ограничение" :
                a.CpuSource == "LibreHardwareMonitor" ? "Встроенный" : "HWiNFO");
            Meter(g, 3, "Температура CPU", V(hot, " °C"), showCpuAction ? "" : cpuFoot, hot >= 80 ? red : orange, hot);
            float cb = ChartBottom, top = 248, baseY = cb - 29, x0 = 75, span = W - x0 - 51;
            Card(g, 24, 203, W - 48, cb - 203);
            T(g, "Последние 2 минуты", 42, 209, 290, 34, 17, ink, true);
            bool hasTemperature = readings.Any(r => r.CoreT >= 0 || r.CpuT >= 0);
            float legendX = W - (hasTemperature ? 300 : 212);
            Legend(g, legendX, "CPU, %", blue);
            Legend(g, legendX + 88, "GPU, %", teal);
            if (hasTemperature) Legend(g, legendX + 176, "CPU, °C", orange);
            for (int i = 0; i <= 2; i++)
            {
                float y = top + i * (baseY - top) / 2;
                Box(g, x0, y, span, 1, edge);
                T(g, (100 - i * 50).ToString(), 34, y - 9, 33, 18, 12, muted, false, true);
            }
            Trace(g, r => r.Cpu, blue, x0, top, span, baseY - top);
            Trace(g, r => r.Gpu, teal, x0, top, span, baseY - top);
            Trace(g, r => Math.Max(r.CpuT, r.CoreT), orange, x0, top, span, baseY - top);
            foreach (var entry in notes.Where(v => v.Item3 == orange && v.Item2.Contains("метк") || v.Item2.StartsWith("Отмечен")))
            {
                double sec = (a.At - entry.Item1).TotalSeconds;
                if (sec < 0 || sec > 120)
                    continue;
                float x = x0 + span * (1 - (float)sec / 120);
                var markColor = Art.C("9B56CE");
                Box(g, x, top, 1.5f, baseY - top, markColor);
                T(g, "Метка", Math.Max(x0, x - 52), top, 52, 17, 12, markColor, true);
            }
            T(g, "−2 мин", x0, baseY + 3, 85, 22, 12, muted);
            T(g, "−1 мин", x0 + span / 2 - 21, baseY + 3, 84, 22, 12, muted);
            T(g, paused ? "Пауза" : "Сейчас", W - 141, baseY + 3, 91, 22, 12, muted, false, true);
            float y0 = cb + 12, height = H - y0 - 61, w = Split - 30;
            Card(g, 24, y0, w, height);
            Card(g, Split + 6, y0, W - Split - 30, height);
            T(g, "Процессы", 42, y0 + 5, 187, 32, 17, ink, true);
            T(g, "Всего " + a.ProcessCount + "   •   Без доступа " + a.Unread, Split - 324, y0 + 6, 302, 32, 12, muted, false, true);
            Box(g, 25, y0 + 40, w - 2, 29, Art.C("F4F7FA"));
            T(g, "Программа", 43, y0 + 40, w - 230, 29, 13, muted, true);
            T(g, "PID", Split - 297, y0 + 40, 58, 29, 12, muted, true, true);
            T(g, sortingRam ? "CPU" : "CPU ↓", Split - 209, y0 + 40, 73, 29, 12, muted, true, true);
            T(g, sortingRam ? "ОЗУ ↓" : "ОЗУ", Split - 126, y0 + 40, 99, 29, 12, muted, true, true);
            visibleRows = (int)((height - 77) / 30);
            var rows = sortingRam ? a.Groups.OrderByDescending(q => q.MB).ToList() : a.Groups;
            offset = Math.Min(offset, Math.Max(0, rows.Count - visibleRows));
            for (int idx = 0; idx < visibleRows && idx + offset < rows.Count; idx++)
            {
                var row = rows[offset + idx];
                float y = y0 + 71 + 30 * idx;
                T(g, row.Name + row.OtherIds, 43, y, w - 321, 30, 14, ink, idx == 0 && offset == 0);
                T(g, row.Pid.ToString(), Split - 302, y, 63, 30, 13, muted, false, true);
                Box(g, Split - 217, y + 7, 84, 17, Art.C("F0F5FD"));
                Box(g, Split - 217, y + 7, (float)Math.Max(0, Math.Min(84, .84 * row.Cpu)), 17, Art.C("CADDFD"));
                T(g, V(row.Cpu, "%", 1), Split - 210, y, 71, 30, 13, blue, true, true);
                T(g, row.MB >= 1024 ? V(row.MB / 1024, " ГБ", 1) : V(row.MB, " МБ"), Split - 130, y, 103, 30, 13, ink, false, true);
            }
            if (rows.Count == 0)
                T(g, "Собираю показания…", 43, y0 + 76, w - 51, 35, 14, muted);
            float sx = Split + 24, sw = W - sx - 41;
            T(g, "События", sx, y0 + 5, sw, 32, 17, ink, true);
            for (int i = 0; i < Math.Min(notes.Count, (int)((height - 108) / 32)); i++)
            {
                var note = notes[i];
                float y = y0 + 41 + i * 32;
                Dot(g, sx + 3, y + 11, 8, note.Item3);
                T(g, note.Item1.ToString("HH:mm:ss"), sx + 16, y, 67, 29, 12, muted);
                T(g, note.Item2, sx + 84, y, sw - 84, 29, 13, note.Item3 == red ? red : ink, note.Item3 == red);
            }
            Box(g, sx, y0 + height - 63, sw, 1, edge);
            T(g, "Вентилятор    " + (a.Fan >= 0 ? V(a.Fan, " об/мин") : a.GpuFan >= 0 ? "GPU " + V(a.GpuFan, " об/мин") : a.NvFanPercent >= 0 ? "GPU " + V(a.NvFanPercent, "%") : "нет данных об оборотах"), sx, y0 + height - 58, sw, 25, 13, muted);
            T(g, "Горячая точка GPU  " + V(a.Spot, " °C") + "     Память  " + V(a.MemoryT, " °C"), sx, y0 + height - 34, sw, 24, 13, muted);
            string hw = a.CpuState == "active" ? "CPU · PawnIO" :
                a.Hw == "ok" ? "HWiNFO подключена" : a.Hw == "stale" ? "HWiNFO устарела" : "CPU · " + (hot < 0 ? "нет датчика" : "HWiNFO");
            T(g, "Локально    •    " + hw + "    •    " + (a.GpuSource == "—" ? "Без GPU" : a.GpuSource), 24, H - 49, W - 538, 36, 12, muted);
        }
    }
}
