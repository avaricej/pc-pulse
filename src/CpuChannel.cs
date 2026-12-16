using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Pulse
{
    // A separate, opt-in process can read protected CPU sensors. Its only
    // output is a one-way local stream. It cannot receive commands or paths.
    sealed class CpuChannel : IDisposable
    {
        readonly string id = Guid.NewGuid().ToString("N");
        readonly NamedPipeServerStream server;
        volatile Frame latest;
        int closed;
        const string Prefix = "PCPulse.Cpu.";
        internal sealed class Frame
        {
            public readonly long Time;
            public readonly CpuReading Reading;
            public Frame(long time, CpuReading reading) { Time = time; Reading = reading; }
            public bool Fresh(long now) => Time > 0 && now >= Time && now - Time <= Stopwatch.Frequency * 3L;
        }
        public Frame Current => latest;
        public bool Closed => Volatile.Read(ref closed) != 0;
        internal static bool Available(string state, bool elevated) =>
            state == "driver_missing" || (!elevated &&
                (state == "no_data" || state == "access_denied" || state == "reader_stopped" || state == "reader_empty"));
        public static bool Elevated
        {
            get
            {
                using (var id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        public CpuChannel()
        {
            server = new NamedPipeServerStream(Prefix + id, PipeDirection.In, 1,
                PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);

        public void Start(string exe)
        {
            try
            {
                using (var process = Process.Start(new ProcessStartInfo(exe, "--cpu-reader " + id)
                {
                    Verb = "runas", UseShellExecute = true,
                    WorkingDirectory = Environment.SystemDirectory, WindowStyle = ProcessWindowStyle.Hidden
                }))
                {
                    if (process == null) throw new IOException("Не удалось открыть доступ к CPU.");
                    Receive(process.Id);
                }
            }
            catch { Dispose(); throw; }
        }

        internal string Id => id;
        internal void Receive(int expectedPid)
        {
            Task.Run(async () =>
            {
                try
                {
                    var connect = server.WaitForConnectionAsync();
                    if (await Task.WhenAny(connect, Task.Delay(10000)) != connect) return;
                    await connect;
                    uint pid;
                    if (!GetNamedPipeClientProcessId(server.SafePipeHandle, out pid) || pid != expectedPid) return;
                    using (var timeout = new Timer(_ => Dispose(), null, 12000, Timeout.Infinite))
                    using (var input = new BinaryReader(server, Encoding.UTF8, true))
                    {
                        while (!Closed)
                        {
                            var frame = new Frame(input.ReadInt64(), CpuReading.ReadFrame(input));
                            timeout.Change(8000, Timeout.Infinite);
                            latest = frame;
                        }
                    }
                }
                catch (IOException) { }
                catch (InvalidDataException) { }
                catch (InvalidOperationException) { }
                catch (FormatException) { }
                catch (OperationCanceledException) { }
                finally { Dispose(); }
            });
        }

        // This entry point runs before the GUI, log, GPU and --watch parsing.
        public static int Reader(string[] args)
        {
            if (args.Length != 2 || !Guid.TryParseExact(args[1], "N", out _) ||
                !Elevated || CpuMonitor.DriverStatus() != null) return 2;
            return Send(args[1], () => new LibreCpu());
        }

        internal static int Send(string key, Func<ICpuReader> open)
        {
            try
            {
                using (var pipe = new NamedPipeClientStream(".", Prefix + key, PipeDirection.Out,
                    PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous))
                {
                    pipe.Connect(5000);
                    using (var cpu = open())
                    {
                        int missing = 0;
                        while (pipe.IsConnected)
                        {
                            var reading = cpu.Read();
                            if (!reading.HasTemperature) missing++; else missing = 0;
                            using (var buffer = new MemoryStream())
                            using (var writer = new BinaryWriter(buffer))
                            {
                                writer.Write(Stopwatch.GetTimestamp());
                                reading.WriteFrame(writer);
                                var payload = buffer.ToArray();
                                if (!pipe.WriteAsync(payload, 0, payload.Length).Wait(2500)) return 3;
                            }
                            if (missing >= 3) break;
                            Thread.Sleep(1000);
                        }
                    }
                }
                return 0;
            }
            catch (Exception) { return 1; }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref closed, 1) == 0) server.Dispose();
        }
    }
}
