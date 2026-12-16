using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace Pulse
{
    sealed class AppLoad
    {
        public string Name;
        public int Pid;
        public long Born;
        public double Cpu, MB;
        public string OtherIds;
    }
    sealed class Sample
    {
        public DateTimeOffset At = DateTimeOffset.Now;
        public double Seconds, Cpu = -1, Ram, TotalMb, FreeMb, CpuT = -1, CpuHwMax = -1, CoreT = -1, CpuW = -1, Gpu = -1, GpuT = -1, GpuW = -1, VideoRam = -1, Reserved = -1, LegacyRam = -1, Spot = -1, MemoryT = -1, Fan = -1, GpuFan = -1, NvFanPercent = -1, Unattributed = -1;
        public int Thermal = -1, PastThermal = -1, GpuThermal = -1, GpuSoft = -1, GpuBrake = -1, GpuHard = -1, GpuCap = -1, Unread, ProcessCount;
        public string Hw = "off", GpuSource = "—", HotCores = "", FanName = "";
        public string CpuState = "off", PackageSource = "", CoreSource = "", PowerSource = "", PerCore = "";
        public string CpuSource => CoreT > CpuT ? CoreSource : PackageSource;
        public long HwStamp;
        public List<AppLoad> Processes = new List<AppLoad>(), Groups = new List<AppLoad>();
        public string Alert = "";
        public bool Critical;
        public void Check()
        {
            var a = new List<string>();
            if (Thermal == 1)
                a.Add("Ограничение CPU");
            if (GpuThermal == 1)
                a.Add(GpuHard == 1 ? "Аппаратный сигнал GPU" : GpuSoft == 1 ? "Программный сигнал GPU" : "Сигнал GPU");
            if (GpuBrake == 1)
                a.Add("Ограничение питания GPU");
            if (Math.Max(CpuT, CoreT) >= 80)
                a.Add("CPU ≥ 80 °C");
            if (CpuW >= 40)
                a.Add("CPU ≥ 40 Вт");
            if (GpuT >= 80)
                a.Add("GPU ≥ 80 °C");
            if (MemoryT >= 85 || Spot >= 90)
                a.Add("Нагрев памяти или горячей точки");
            Critical = a.Count > 0;
            if (Cpu >= 70)
                a.Add("CPU ≥ 70%");
            if (Ram >= 94)
                a.Add("ОЗУ ≥ 94%");
            if (Seconds > 3)
                a.Add("Пропуск замеров");
            Alert = string.Join(", ", a);
        }
    }
    sealed class Sensors : IDisposable
    {
        [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32")] static extern IntPtr OpenProcess(int rights, bool inherit, int pid);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32")] static extern bool GetProcessTimes(IntPtr h, out long birth, out long end, out long kernel, out long user);
        [StructLayout(LayoutKind.Sequential)]
        struct Mem
        {
            public uint len, pct; public ulong total, free, paging, pagingFree, va, vaFree, extra;
        }
        [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Mem m);
        struct Times
        {
            public long Start, Time;
        }
        Dictionary<int, Times> prior = new Dictionary<int, Times>();
        long total, idle, tick;
        readonly Nvidia nv;
        readonly Hardware hw = new Hardware();
        readonly CpuMonitor cpu;
        readonly Func<CpuChannel> channel;
        public Sensors(bool readGpu, bool readCpu = true, Func<CpuChannel> channel = null)
        {
            this.channel = readCpu ? channel : null;
            cpu = new CpuMonitor(readCpu);
            if (readGpu)
                nv = new Nvidia();
        }
        // Read one OS snapshot for the process list, including system services.
        // Layout of SYSTEM_PROCESS_INFORMATION (Windows 10/11). Fall back if unavailable.
        [DllImport("ntdll.dll")]
        static extern int NtQuerySystemInformation(int cls, IntPtr buffer, int length, out int bytes);
        List<AppLoad> Snapshot()
        {
            int capacity = 1024 * 1024;
            for (int attempt = 0; attempt < 4 && capacity <= 32 * 1024 * 1024; attempt++)
            {
                IntPtr buffer = Marshal.AllocHGlobal(capacity);
                try
                {
                    int used, status = NtQuerySystemInformation(5, buffer, capacity, out used);
                    if (status == unchecked((int)0xC0000004))
                    {
                        capacity = Math.Max(capacity * 2, used + 65536);
                        continue;
                    }
                    if (status != 0 || used < 152 || used > capacity)
                        return null;
                    var list = new List<AppLoad>();
                    bool x64 = IntPtr.Size == 8;
                    for (int pos = 0; pos >= 0 && pos <= used - 152;)
                    {
                        IntPtr p = IntPtr.Add(buffer, pos);
                        int next = Marshal.ReadInt32(p);
                        long pid = Marshal.ReadIntPtr(p, x64 ? 80 : 68).ToInt64();
                        if (pid > 0 && pid <= int.MaxValue)
                        {
                            int len = (ushort)Marshal.ReadInt16(p, 56);
                            IntPtr ptr = Marshal.ReadIntPtr(p, x64 ? 64 : 60);
                            long delta = ptr.ToInt64() - buffer.ToInt64();
                            string name = pid == 4 ? "System" : "PID " + pid;
                            if (len > 0 && len % 2 == 0 && delta >= 0 && delta <= used - len)
                                name = Marshal.PtrToStringUni(ptr, len / 2);
                            long ws = x64 ? Marshal.ReadInt64(p, 144) : (uint)Marshal.ReadInt32(p, 104);
                            list.Add(new AppLoad { Name = name, Pid = (int)pid, Born = Marshal.ReadInt64(p, 32), Cpu = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48), MB = ws / 1048576.0 });
                        }
                        if (next == 0)
                            return list.Count > 0 ? list : null;
                        if (next < 152 || next > used - pos)
                            return null;
                        pos += next;
                    }
                }
                catch (Exception) { return null; }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            return null;
        }
        public Sample Read()
        {
            var r = new Sample();
            long i, k, u, t = Stopwatch.GetTimestamp();
            if (!GetSystemTimes(out i, out k, out u))
                throw new IOException("Нет показаний CPU");
            long dt = k + u - total;
            r.Seconds = tick > 0 ? (t - tick) / (double)Stopwatch.Frequency : 0;
            if (tick > 0 && dt > 0)
                r.Cpu = Math.Max(0, Math.Min(100, 100.0 * (dt - i + idle) / dt));
            tick = t;
            total = k + u;
            idle = i;
            var m = new Mem();
            m.len = (uint)Marshal.SizeOf(m);
            if (!GlobalMemoryStatusEx(ref m))
                throw new IOException("Нет показаний ОЗУ");
            r.FreeMb = m.free / 1048576.0;
            r.TotalMb = m.total / 1048576.0;
            r.Ram = 100 * (1 - r.FreeMb / r.TotalMb);
            var current = new Dictionary<int, Times>();
            var list = Snapshot();
            if (list != null)
            {
                foreach (var p in list)
                {
                    r.ProcessCount++;
                    long value = (long)p.Cpu;
                    current[p.Pid] = new Times { Start = p.Born, Time = value };
                    Times prev;
                    p.Cpu = -1;
                    if (dt > 0 && r.Seconds > 0)
                    {
                        if (prior.TryGetValue(p.Pid, out prev) && prev.Start == p.Born)
                            p.Cpu = Math.Max(0, Math.Min(100, 100.0 * (value - prev.Time) / dt));
                        else if (p.Born > r.At.UtcDateTime.AddSeconds(-r.Seconds).ToFileTimeUtc())
                            p.Cpu = Math.Min(100, 100.0 * value / dt);
                    }
                    r.Processes.Add(p);
                }
            }
            else
            foreach (var p in Process.GetProcesses())
            {
                IntPtr h = IntPtr.Zero;
                try
                {
                    int id = p.Id;
                    if (id <= 0)
                        continue;
                    r.ProcessCount++;
                    h = OpenProcess(0x1000, false, id);
                    long born, end, pk, pu;
                    if (h == IntPtr.Zero || !GetProcessTimes(h, out born, out end, out pk, out pu))
                    {
                        r.Unread++;
                        continue;
                    }
                    long value = pk + pu;
                    Times prev;
                    double pct = -1;
                    if (dt > 0 && r.Seconds > 0)
                    {
                        if (prior.TryGetValue(id, out prev) && prev.Start == born)
                            pct = Math.Max(0, Math.Min(100, 100.0 * (value - prev.Time) / dt));
                        else if (born > r.At.UtcDateTime.AddSeconds(-r.Seconds).ToFileTimeUtc())
                            pct = Math.Min(100, 100.0 * value / dt);
                    }
                    current[id] = new Times { Start = born, Time = value };
                    var name = p.ProcessName;
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        name += ".exe";
                    r.Processes.Add(new AppLoad { Name = name, Pid = id, Born = born, Cpu = pct, MB = p.WorkingSet64 / 1048576.0 });
                }
                catch { r.Unread++; }
                finally { if (h != IntPtr.Zero) CloseHandle(h); p.Dispose(); }
            }
            prior = current;
            r.Groups = r.Processes.GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => new AppLoad { Name = g.Key, Pid = g.OrderByDescending(x => x.Cpu).First().Pid, OtherIds = g.Count() > 1 ? " × " + g.Count() : "", Cpu = g.All(x => x.Cpu < 0) ? -1 : g.Sum(x => Math.Max(0, x.Cpu)), MB = g.Sum(x => x.MB) })
                .OrderByDescending(a => a.Cpu).ThenByDescending(a => a.MB).ToList();
            if (r.Cpu >= 0)
                r.Unattributed = Math.Max(0, r.Cpu - r.Groups.Sum(g => Math.Max(0, g.Cpu)));
            if (nv != null)
                nv.Read(r);
            hw.Read(r);
            cpu.Apply(r, channel?.Invoke());
            r.Check();
            return r;
        }
        public void Dispose()
        {
            cpu.Dispose();
            if (nv != null)
                nv.Dispose();
        }
    }
    sealed class Nvidia : IDisposable
    {
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlInit_v2();
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlShutdown();
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetHandleByIndex_v2(uint id, out IntPtr h);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetTemperature(IntPtr h, uint index, out uint value);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetPowerUsage(IntPtr h, out uint mw);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetFanSpeed(IntPtr h, out uint pct);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetUtilizationRates(IntPtr h, out Use value);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetMemoryInfo(IntPtr h, out Mem value);
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr h, out ulong mask);
        [StructLayout(LayoutKind.Sequential)]
        struct Use
        {
            public uint gpu, memory;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Mem
        {
            public ulong total, free, used;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Mem2
        {
            public uint version; public ulong total, reserved, free, used;
        }
        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)] static extern int nvmlDeviceGetMemoryInfo_v2(IntPtr h, ref Mem2 value);
        bool init, noV2; IntPtr handle;
        public Nvidia()
        {
            try
            {
                if (!File.Exists(Path.Combine(Environment.SystemDirectory, "nvml.dll")))
                    return;
                init = nvmlInit_v2() == 0;
                if (init && nvmlDeviceGetHandleByIndex_v2(0, out handle) != 0)
                    handle = IntPtr.Zero;
            }
            catch { handle = IntPtr.Zero; }
        }
        public void Read(Sample s)
        {
            if (handle == IntPtr.Zero)
                return;
            try
            {
                uint x;
                Use u;
                Mem m;
                ulong t;
                if (nvmlDeviceGetTemperature(handle, 0, out x) == 0 && x <= 150)
                    s.GpuT = x;
                if (nvmlDeviceGetUtilizationRates(handle, out u) == 0 && u.gpu <= 100)
                    s.Gpu = u.gpu;
                if (nvmlDeviceGetPowerUsage(handle, out x) == 0 && x < 2000000)
                    s.GpuW = x / 1000.0;
                if (!noV2)
                {
                    var v = new Mem2 { version = (2u << 24) | (uint)Marshal.SizeOf(typeof(Mem2)) };
                    try
                    {
                        if (nvmlDeviceGetMemoryInfo_v2(handle, ref v) == 0 && v.total > 0 && v.free <= v.total && v.reserved <= v.total && v.used <= v.total)
                        {
                            s.Reserved = v.reserved / 1048576.0;
                            s.VideoRam = v.used / 1048576.0;
                        }
                    }
                    catch (EntryPointNotFoundException) { noV2 = true; }
                }
                if (s.VideoRam < 0 && nvmlDeviceGetMemoryInfo(handle, out m) == 0)
                    s.LegacyRam = m.used / 1048576.0;
                if (s.Gpu >= 0 || s.GpuT >= 0)
                    s.GpuSource = "NVML 0";
                if (nvmlDeviceGetFanSpeed(handle, out x) == 0)
                    s.NvFanPercent = x;
                if (nvmlDeviceGetCurrentClocksThrottleReasons(handle, out t) == 0)
                {
                    s.GpuThermal = (t & 0x60) != 0 ? 1 : 0;
                    s.GpuSoft = (t & 32) != 0 ? 1 : 0;
                    s.GpuHard = (t & 64) != 0 ? 1 : 0;
                    s.GpuCap = (t & 4) != 0 ? 1 : 0;
                    s.GpuBrake = (t & 128) != 0 ? 1 : 0;
                }
            }
            catch (EntryPointNotFoundException) { }
        }
        public void Dispose()
        {
            if (init)
                try
                {
                    nvmlShutdown();
                }
                catch { }
            init = false;
        }
    }
    sealed class Hardware
    {
        static int N(byte[] b, int p) => BitConverter.ToInt32(b, p);
        static string S(byte[] b, int p)
        {
            int n = 0;
            while (n < 128 && b[p + n] != 0)
                n++;
            return Encoding.ASCII.GetString(b, p, n);
        }
        static bool Has(string a, string b) => a.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0;
        public void Read(Sample s)
        {
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(@"Global\HWiNFO_SENS_SM2", MemoryMappedFileRights.Read))
                    ReadMap(s, map);
            }
            catch (FileNotFoundException) { s.Hw = "off"; }
            catch (UnauthorizedAccessException) { s.Hw = "access"; }
            catch { s.Hw = "error"; }
        }
        internal void ReadMap(Sample s, MemoryMappedFile map)
        {

            using (var v = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
            {
                byte[] b = new byte[44];
                v.ReadArray(0, b, 0, b.Length);
                int so = N(b, 20), sz = N(b, 24), sc = N(b, 28), ro = N(b, 32), rs = N(b, 36), rc = N(b, 40);
                if (Encoding.ASCII.GetString(b, 0, 4) != "HWiS" || N(b, 4) != 2 || so < 44 || ro < 44 || sz < 264 || rs < 316 || sc < 1 || sc > 2048 || rc < 1 || rc > 50000)
                    throw new InvalidDataException();
                long end = Math.Max(so + (long)sz * sc, ro + (long)rs * rc);
                if (end > v.Capacity || end > 32000000)
                    throw new InvalidDataException();
                long stamp = BitConverter.ToInt64(b, 12);
                s.HwStamp = stamp;
                if (Math.Abs(s.At.ToUnixTimeSeconds() - stamp) > 5)
                {
                    s.Hw = "stale";
                    return;
                }
                b = new byte[(int)end];
                v.ReadArray(0, b, 0, b.Length);
                if (v.ReadInt64(12) != stamp || N(b, 28) != sc || N(b, 40) != rc)
                {
                    s.Hw = "refresh";
                    return;
                }
                s.Hw = "ok";
                string[] chips = new string[sc];
                for (int i = 0; i < sc; i++)
                    chips[i] = S(b, so + i * sz + 8);
                int best = -1, gidx = -1;
                for (int z = 0; z < sc; z++)
                if (Has(chips[z], "GPU") && ((gidx < 0 && s.GpuSource == "—") || Has(chips[z], "NVIDIA")))
                {
                    gidx = z;
                    if (Has(chips[z], "NVIDIA"))
                        break;
                }
                for (int i = 0; i < rc; i++)
                {
                    int p = ro + i * rs, type = N(b, p), id = N(b, p + 4);
                    if (id < 0 || id >= sc)
                        continue;
                    string chip = chips[id], label = S(b, p + 12);
                    double x = BitConverter.ToDouble(b, p + 284), mx = BitConverter.ToDouble(b, p + 300);
                    if (double.IsNaN(x) || double.IsInfinity(x) || x < 0)
                        continue;
                    if (type == 3 && x < 60000)
                    {
                        if (Has(label, "GPU"))
                            s.GpuFan = x;
                        else if (s.Fan < 0 || Has(label, "CPU"))
                        {
                            s.Fan = x;
                            s.FanName = label;
                        }
                    }
                    if (Has(chip, "CPU") && !Has(chip, "GPU"))
                    {
                        int priority = Has(chip, "DTS") ? 3 : (label == "CPU Package" || Has(label, "Tctl/Tdie")) ? 2 : 1;
                        if (type == 1 && x < 150 && (label == "CPU Package" || Has(label, "Tctl/Tdie") || label == "CPU Die (average)" || label == "CPU Temperature") && priority > best)
                        {
                            s.CpuT = x;
                            best = priority;
                        }
                        if (type == 1 && label == "Core Max" && x < 150)
                            s.CoreT = x;
                        if (type == 1 && mx >= 0 && mx < 150 && (label == "CPU Package" || label == "Core Max" || Has(label, "Tctl/Tdie") || label == "CPU Die (average)"))
                            s.CpuHwMax = Math.Max(s.CpuHwMax, Math.Max(x, mx));
                        if (label == "CPU Package Power")
                            s.CpuW = x;
                        if (Has(label, "Thermal Throttling"))
                        {
                            s.Thermal = Math.Max(s.Thermal, x > 0 ? 1 : 0);
                            s.PastThermal = Math.Max(s.PastThermal, mx > 0 ? 1 : 0);
                            if (x > 0)
                                s.HotCores += (s.HotCores == "" ? "" : " / ") + label.Replace(" Thermal Throttling", "");
                        }
                    }
                    if (id == gidx)
                    {
                        if (label == "GPU Temperature" && s.GpuT < 0)
                            s.GpuT = x;
                        if (label == "GPU Core Load" && s.Gpu < 0)
                            s.Gpu = x;
                        if (label == "GPU Hot Spot Temperature")
                            s.Spot = x;
                        if (label == "GPU Memory Junction Temperature")
                            s.MemoryT = x;
                        if (label == "GPU Power" && s.GpuW < 0)
                            s.GpuW = x;
                        if (label == "Performance Limit - Thermal")
                            s.GpuThermal = Math.Max(s.GpuThermal, x > 0 ? 1 : 0);
                        if (s.GpuSource == "—" && (s.Gpu >= 0 || s.GpuT >= 0))
                            s.GpuSource = "HWiNFO";
                    }
                }
            }
        }
    }
}
