using System;
using System.Reflection;
using System.Linq;

namespace Pulse
{
    static class CpuTests
    {
        sealed class Reader : ICpuReader
        {
            public Func<CpuReading> Next;
            public bool Closed;
            public CpuReading Read() => Next();
            public void Dispose() { Closed = true; }
        }

        static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("CPU test failed: " + what);
        }

        // Explicit local single poll. Not called by CI, no logger or process/GPU enumeration.
        internal static void Probe()
        {
            var sample = new Sample();
            new Hardware().Read(sample);
            using (var source = new CpuMonitor(true)) source.Apply(sample);
            Console.WriteLine("LHM={0} status={1} source={2} package={3} core_max={4} watts={5} shared={6}",
                LibreCpu.Version(), sample.CpuState, sample.CpuSource, sample.CpuT, sample.CoreT, sample.CpuW, sample.Hw);
        }

        internal static void Run()
        {
            var libs = Assembly.GetExecutingAssembly().GetManifestResourceNames()
                .Where(n => n.StartsWith("PCPulse.Lib.") && n.EndsWith(".dll")).ToArray();
            // Check normal, lazy provider resolution before loading the whole graph.
            Check(LibreCpu.Version() == "0.9.6.0", "expected CPU assembly");
            foreach (string lib in libs)
            {
                var name = lib.Substring("PCPulse.Lib.".Length, lib.Length - "PCPulse.Lib.".Length - 4);
                Check(Assembly.Load(name).GetName().Name == name, "embedded library " + name);
            }
            Check(libs.Length > 1 && !string.IsNullOrEmpty(LibreCpu.Version()), "load embedded CPU library");
            Console.WriteLine("PASS embedded CPU libraries: " + libs.Length + ", LHM " + LibreCpu.Version());

            var intel = new CpuReading();
            intel.Add(0, "CPU Package", false, 73);
            intel.Add(0, "P-Core #1", false, 80);
            intel.Add(0, "E-Core #2", false, 52.5);
            intel.Add(0, "Core Max", false, 81);
            intel.Add(0, "CPU Core #3 Distance to TjMax", false, 99);
            intel.Add(0, "Core Average", false, 98);
            intel.Add(0, "CPU Package", true, 33.5);
            intel.Add(0, "CPU Cores", true, 70);
            var reader = new Reader { Next = () => intel };
            using (var source = new CpuMonitor(() => null, () => reader))
            {
                var x = new Sample();
                source.Apply(x);
                x.Check();
                Check(x.CpuT == 73 && x.CoreT == 81 && x.CpuW == 33.5 && x.Thermal == -1 &&
                    x.CpuState == "active" && x.CpuSource == "LibreHardwareMonitor" && x.PerCore.Contains("E-Core #2=52.5") &&
                    x.Critical && x.Alert.Contains("80"), "Intel 12th generation, temperature warning and power");
                var hot = new Sample { Hw = "ok", CpuT = 85, CoreT = 75, CpuW = 44, Thermal = 1 };
                source.Apply(hot);
                Check(hot.CpuSource == "HWiNFO" && hot.CpuT == 85 && hot.CoreT == 81 &&
                    hot.CoreSource == "LibreHardwareMonitor" && hot.CpuW == 44 && hot.Thermal == 1, "independent safety values");
                reader.Next = () => new CpuReading();
                var lost = new Sample { Hw = "ok", CpuT = 59, CoreT = 61, CpuW = 11 };
                source.Apply(lost);
                Check(lost.CpuState == "no_data" && lost.CpuT == 59 && lost.CpuW == 11 &&
                    lost.CpuSource == "HWiNFO" && lost.PerCore == "" && reader.Closed, "fallback on data loss");
                var stale = new Sample { Hw = "stale", CpuT = 88, CoreT = 91, CpuW = 62 };
                source.Apply(stale);
                stale.Check();
                Check(stale.CpuT < 0 && stale.CoreT < 0 && stale.CpuW < 0 && !stale.Critical, "no stale data");
            }

            var amd = new CpuReading();
            amd.Add(0, "Core (Tctl)", false, 90);
            amd.Add(0, "Core (Tctl/Tdie)", false, 62);
            amd.Add(0, "Package", true, 17);
            amd.Add(1, "Core (Tdie)", false, 68);
            Check(amd.Package == 68 && amd.Hottest < 0 && amd.Watts < 0, "AMD without partial power");
            amd.Add(1, "Package", true, 19);
            Check(amd.Watts == 36, "socket aggregation");
            var bad = new CpuReading();
            foreach (double v in new[] { 0, -1, double.MinValue, double.NaN, double.PositiveInfinity, 150 })
                bad.Add(0, "CPU Package", false, v);
            bad.Add(0, "Package", true, 55);
            Check(!bad.HasTemperature && bad.Watts < 0, "invalid values and orphaned power");
            using (var missing = new CpuMonitor(() => "driver_missing", () => throw new Exception()))
            {
                var x = new Sample();
                missing.Apply(x);
                Check(x.CpuState == "driver_missing" && x.CpuSource == "" && x.CpuT < 0, "driver missing");
            }
            using (var disabled = new CpuMonitor(false))
            {
                var x = new Sample { Hw = "ok", CpuT = 62 };
                disabled.Apply(x);
                Check(x.CpuState == "disabled" && x.CpuSource == "HWiNFO", "explicit opt out");
            }
            using (var denied = new CpuMonitor(() => null, () => throw new UnauthorizedAccessException()))
            {
                var x = new Sample { Hw = "ok", CoreT = 82, GpuT = 48 };
                denied.Apply(x);
                x.Check();
                Check(x.CpuState == "access_denied" && x.CpuSource == "HWiNFO" && x.GpuT == 48 && x.Critical, "access denied");
            }
            using (var failed = new CpuMonitor(() => null, () => new Reader { Next = () => throw new InvalidOperationException() }))
            {
                var x = new Sample { GpuT = 82 };
                failed.Apply(x);
                x.Check();
                Check(x.CpuState == "error" && x.Critical && x.GpuT == 82, "GPU logging independent");
            }
            Console.WriteLine("PASS CPU reader selection, hot cores, power, warnings, stale data and fallback");
        }
    }
}
