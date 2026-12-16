using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;
namespace Pulse
{
    class LinkTests
    {
        static void Check(bool ok, string msg)
        {
            if (!ok)
                throw new Exception(msg);
        }
        // Synthetic data in a private buffer. No system sensors or real processes.
        static void ReadSensors()
        {
            using (var m = MemoryMappedFile.CreateNew(null, 8192))
            using (var v = m.CreateViewAccessor())
            {
                var s = new Sample();
                Action<int, string> str = (i, t) => { var a = Encoding.ASCII.GetBytes(t); v.WriteArray(i, a, 0, a.Length); };
                str(0, "HWiS");
                v.Write(4, 2);
                v.Write(12, s.At.ToUnixTimeSeconds());
                v.Write(20, 44);
                v.Write(24, 264);
                v.Write(28, 3);
                v.Write(32, 836);
                v.Write(36, 316);
                v.Write(40, 8);
                str(52, "CPU [#0]: Example CPU: DTS");
                str(316, "CPU [#0]: Example CPU: Enhanced");
                str(580, "dGPU [#1]: NVIDIA Example Device");
                int n = 0;
                Action<int, string, double, double, int> row = (chip, title, now, peak, kind) =>
                {
                    int p = 836 + 316 * n++;
                    v.Write(p, kind);
                    v.Write(p + 4, chip);
                    str(p + 12, title);
                    v.Write(p + 284, now);
                    v.Write(p + 300, peak);
                };
                row(0, "CPU Package", 76, 82, 1);
                row(0, "Core Max", 77, 80, 1);
                row(0, "Package/Ring Thermal Throttling", 1, 1, 8);
                row(1, "CPU Package", 69, 79, 1);
                row(1, "CPU Package Power", 44.5, 46.5, 5);
                row(2, "GPU Temperature", 48.5, 49.5, 1);
                row(2, "GPU Memory Junction Temperature", 60, 62, 1);
                row(2, "GPU Hot Spot Temperature", 58, 58.5, 1);
                var hw = new Hardware();
                hw.ReadMap(s, m);
                s.Check();
                Check(s.Hw == "ok" && s.CpuT == 76 && s.CoreT == 77 && s.CpuHwMax == 82 && s.CpuW == 44.5, "replayed CPU");
                Check(s.Critical && s.Thermal == 1 && s.PastThermal == 1 && s.GpuT == 48.5 && s.MemoryT == 60 && s.Spot == 58, "replayed signal and GPU");
                v.Write(836 + 316 * 2 + 284, 0.0);
                v.Write(836 + 316 * 4 + 284, 12.0);
                var clean = new Sample();
                hw.ReadMap(clean, m);
                clean.Check();
                Check(!clean.Critical && clean.PastThermal == 1 && clean.Thermal == 0, "current vs peak");
                v.Write(12, s.At.ToUnixTimeSeconds() - 70);
                var stale = new Sample();
                hw.ReadMap(stale, m);
                Check(stale.Hw == "stale" && stale.CpuT < 0, "stale flag");
                Console.WriteLine("PASS simulated CPU 76, peak 82, power 44.5, throttle, GPU, memory, hotspot, stale");
            }
        }
        static void TestLink(string root)
        {
            var dir = Path.Combine(root, "job");
            string file = Path.Combine(dir, "monitor.csv"), stop = Path.Combine(dir, "STOP");
            Directory.CreateDirectory(dir);
            foreach (string path in new[] { @"..\job", @"\\example\share", "job" })
            {
                try
                {
                    new Link(path);
                    throw new Exception("nonlocal path accepted");
                }
                catch (ArgumentException) { }
            }
            Check(!new Link(null).Request(), "unlinked");
            var task = new Link(dir);
            Check(task.Linked && !task.Active && !task.Request(), "no sensor file");
            File.WriteAllText(file, "test");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-1));
            Check(!task.Active && !task.Request(), "expired");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
            Check(!task.Request(), "future");
            File.AppendAllText(file, "test");
            Check(task.Active && task.Request() && File.Exists(stop) && !task.Request(), "single stop");
            var ended = dir + "-finished";
            Directory.CreateDirectory(ended);
            File.WriteAllText(Path.Combine(ended, "monitor.csv"), "test");
            File.WriteAllText(Path.Combine(ended, "summary.json"), "{}");
            Check(!new Link(ended).Request(), "already ended");
            Console.WriteLine("PASS local stop protocol, stale and missing files, duplicate, future, finished");
        }
        static void TestLog(string root)
        {
            var target = Path.Combine(root, "test.zip");
            using (var log = new Log(root))
            {
                log.Write(new Sample { At = DateTimeOffset.Now.AddMinutes(-20), Cpu = 44 });
                log.Event("MARK", "test");
                var r = new Sample { Cpu = 25.3, Ram = 60, VideoRam = 2760, Reserved = 180,
                    CpuT = 62, CpuState = "active", PackageSource = "LibreHardwareMonitor", PerCore = "CPU0 P-Core #1=62.5" };
                r.Processes.Add(new AppLoad { Name = "=1+1;fake\r\nrow", Pid = 112, Cpu = 1.25, MB = 20 });
                log.Write(r);
                log.Save(target);
                log.Event("END", "test");
                log.Save(target);
            }
            using (var zip = System.IO.Compression.ZipFile.OpenRead(target))
            {
                Check(zip.Entries.Count == 4, "zip manifest");
                foreach (var entry in zip.Entries)
                {
                    if (!entry.Name.EndsWith(".csv"))
                        continue;
                    using (var reader = new StreamReader(entry.Open()))
                    {
                        string[] columns = reader.ReadLine().Split(';');
                        int width = columns.Length;
                        string row;
                        int count = 0;
                        while ((row = reader.ReadLine()) != null)
                        {
                            count++;
                            Check(row.Split(';').Length == width, "column count");
                            if (entry.Name == "processes.csv")
                                Check(row.Contains(";'=1+1"), "formula escape");
                            if (entry.Name == "system.csv")
                            {
                                Check(row.Contains(";25.3;"), "window and invariant culture");
                                var cells = row.Split(';');
                                Check(cells[Array.IndexOf(columns, "cpu_package_source")] == "LibreHardwareMonitor" &&
                                    cells[Array.IndexOf(columns, "cpu_cores_c")] == "CPU0 P-Core #1=62.5", "CPU sources in ZIP");
                            }
                        }
                        Check(count == (entry.Name == "events.csv" ? 2 : 1), "row count");
                    }
                }
            }
            Console.WriteLine("PASS rolling ZIP, replacement, column count, spreadsheet escaping, events");
        }
        static void Main(string[] args)
        {
            Embedded.Initialize();
            if (args.Length == 2 && args[0] == "--fake-sender") { Environment.ExitCode = CpuChannelTests.FakeSender(args[1]); return; }
            if (Array.IndexOf(args, "--cpu-adapter-check") >= 0)
            {
                using (var adapter = new LibreCpu())
                {
                    var snapshot = adapter.Read();
                    Console.WriteLine("Adapter open/read completed, fresh CPU temperature: " + snapshot.HasTemperature);
                }
                return;
            }
            if (Array.IndexOf(args, "--cpu-check") >= 0) { CpuTests.Probe(); return; }
            if (args.Length == 2 && args[0] == "--check-setup") { PawnInstallerTests.VerifyLocal(args[1]); return; }
            if (args.Length == 1 && args[0] == "--check-download") { PawnInstallerTests.VerifyDownload(); return; }
            CpuTests.Run();
            CpuChannelTests.Run();
            PawnInstallerTests.Run();
            var root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            ReadSensors();
            TestLink(root);
            TestLog(root);
        }
    }
}
