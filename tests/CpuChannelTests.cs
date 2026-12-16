using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace Pulse
{
    internal static class CpuChannelTests
    {
        sealed class FakeCpu : ICpuReader
        {
            public CpuReading Read()
            {
                var r = new CpuReading();
                r.Add(0, "CPU Package", false, 66);
                r.Add(0, "P-Core #1", false, 82);
                r.Add(0, "E-Core #2", false, 54.5);
                r.Add(0, "CPU Package", true, 14.7);
                return r;
            }
            public void Dispose() { }
        }
        static void Check(bool ok, string reason) { if (!ok) throw new Exception("CPU helper: " + reason); }
        public static int FakeSender(string id) => Guid.TryParseExact(id, "N", out _) ?
            CpuChannel.Send(id, () => new FakeCpu()) : 2;
        public static void Run()
        {
            foreach (var state in new[] { "disabled", "unsupported", "active", "connecting", "reader_wait", null })
                Check(!CpuChannel.Available(state, false), "unexpected consent " + state);
            foreach (var state in new[] { "access_denied", "no_data", "reader_empty", "reader_stopped" })
                Check(CpuChannel.Available(state, false) && !CpuChannel.Available(state, true), "access " + state);
            Check(CpuChannel.Available("driver_missing", true) && CpuChannel.Available("driver_missing", false), "install");
            Check(CpuChannel.Reader(new[] { "--cpu-reader", "name/other" }) == 2, "bad name");
            Check(CpuChannel.Reader(new[] { "--cpu-reader", Guid.NewGuid().ToString("N"), "--watch" }) == 2, "extra args");
            var now = Stopwatch.GetTimestamp();
            Check(!new CpuChannel.Frame(now - Stopwatch.Frequency * 4, null).Fresh(now) &&
                  !new CpuChannel.Frame(now + 1, null).Fresh(now), "expired/future message");
            using (var channel = new CpuChannel())
            using (var monitor = new CpuMonitor(() => throw new Exception("no hardware"), () => null))
            {
                var sample = new Sample { Hw = "ok", CpuT = 45 };
                monitor.Apply(sample, channel);
                Check(sample.CpuState == "connecting" && sample.CpuT == 45, "fallback while connecting");
                using (var sender = Process.Start(new ProcessStartInfo(typeof(CpuChannelTests).Assembly.Location,
                    "--fake-sender " + channel.Id) { UseShellExecute = false, CreateNoWindow = true }))
                {
                    channel.Receive(sender.Id);
                    Check(SpinWait.SpinUntil(() => channel.Current != null, 4500), "pipe did not connect");
                    sample = new Sample();
                    monitor.Apply(sample, channel);
                    sample.Check();
                    Check(sample.CpuState == "active" && sample.CpuT == 66 && sample.CoreT == 82 && sample.CpuW == 14.7 &&
                        sample.PerCore.Contains("E-Core #2=54.5") && sample.Critical, "cross-pipe values");
                    var high = new Sample { Hw = "ok", CpuT = 91 };
                    monitor.Apply(high, channel);
                    Check(high.CpuT == 91 && high.PackageSource == "HWiNFO", "higher alternate");
                    channel.Dispose();
                    sample = new Sample();
                    monitor.Apply(sample, channel);
                    Check(sample.CpuT < 0 && sample.CoreT < 0 && sample.CpuState == "reader_stopped", "discard on close");
                    Check(sender.WaitForExit(4500), "client did not stop");
                }
            }
            using (var channel = new CpuChannel())
            {
                channel.Receive(-1);
                var task = Task.Run(() => CpuChannel.Send(channel.Id, () => new FakeCpu()));
                Check(SpinWait.SpinUntil(() => channel.Closed, 4000) && channel.Current == null &&
                    task.Wait(4500), "wrong sender");
            }
            Console.WriteLine("PASS synthetic CPU pipe, sender PID, no stale samples, permission choices and disconnect");
        }
    }
}
