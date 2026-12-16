using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using System.IO.Compression;
using System.Diagnostics;
namespace Pulse
{
    sealed class Log : IDisposable
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string Num(double v) => v < 0 || double.IsNaN(v) || double.IsInfinity(v) ? "" : v.ToString("0.##", Inv);
        static string Iso(DateTimeOffset t) => t.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", Inv);
        static string Safe(string x)
        {
            if (string.IsNullOrEmpty(x))
                return "";
            x = x.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Replace(';', ' ').Replace('"', '\'');
            if (x.TrimStart().Length > 0 && "=+-@".Contains(x.TrimStart()[0]))
                x = "'" + x;
            return x;
        }
        const string Sys = "time_local;interval_s;cpu_pct;cpu_unattributed_pct;processes;access_denied;ram_pct;ram_free_mb;cpu_package_c;cpu_core_max_c;cpu_package_w;cpu_thermal_now;cpu_thermal_max_hw_session;cores_flagged_now;gpu_pct;gpu_c;gpu_w;gpu_memory_mb;gpu_hotspot_c;gpu_memory_c;gpu_thermal_signal;fan_rpm;fan_sensor;gpu_fan_rpm;nv_fan_pct;hw_status;hw_unix;gpu_source;gpu_reserved_mb;gpu_legacy_mb;nv_software_thermal;nv_hardware_thermal;nv_power_cap;nv_power_brake;cpu_peak_hw_session_c;event;cpu_reader_status;cpu_package_source;cpu_core_max_source;cpu_power_source;cpu_cores_c";
        const string Procs = "time_local;image;pid;created_filetime;cpu_pct;working_set_mb";
        const string Events = "time_local;type;detail";
        const string Info = @"PC Pulse • Журнал диагностики
Локальное время содержит сдвиг UTC. Интервал измерения указан в секундах. Пустое поле означает отсутствие данных.
system.csv — загрузка CPU и RAM, датчики, флаги и источники показаний CPU и GPU. Текущий Thermal Throttling и максимум со старта HWiNFO записаны отдельно.
processes.csv — время CPU по именам и PID, в процентах от всего CPU. Записаны активные процессы, 12 первых по CPU и 5 первых по объёму памяти. Для объединения по программе сложите CPU одноимённых процессов в одном отсчёте. Имя процесса может быть сокращено Windows. Working set включает общие страницы.
Доля CPU без атрибуции включает недоступные, короткоживущие процессы и расхождения между отсчётами. Сумма может немного отличаться от общей загрузки.
events.csv — метки пользователя и предупреждения. Метка не означает, что звук распознан автоматически. Микрофон не используется.
Мощность CPU Package относится ко всему процессору. На NVIDIA читается устройство 0. NVML v2 отдаёт использование и резерв видеопамяти раздельно. При наличии только NVML v1 итог указан в gpu_legacy_mb, он может включать резерв. Для CPU используются свежие данные LibreHardwareMonitor и HWiNFO. При двух показаниях одной величины в журнал попадает большее, при равных — встроенное. Датчики отдельных ядер записаны в cpu_cores_c, если они доступны.
cpu_reader_status отражает состояние встроенного опроса. Источники итоговых значений указаны в cpu_package_source, cpu_core_max_source, cpu_power_source. Флаги ограничения CPU и дополнительные датчики берутся из HWiNFO при доступной общей памяти. Пустые RPM не означают остановку вентиляторов.
Пороги информируют о наблюдаемых значениях и не диагностируют неисправность. В обычном режиме программа не останавливает другие приложения.
Архив содержит имена приложений и время работы. Проверьте его перед передачей.";
        sealed class Part
        {
            public DateTimeOffset At; public string Row, Apps, Event;
        }
        Queue<Part> history = new Queue<Part>();
        StreamWriter sys, procs, events;
        readonly object sync = new object();
        public readonly string Root, Session;
        int segment;
        DateTimeOffset opened;
        public Log(string root)
        {
            Root = root;
            Session = Path.Combine(Root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(Session);
        }
        StreamWriter Writer(string file, string header)
        {
            var w = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(true));
            w.WriteLine(header);
            w.Flush();
            return w;
        }
        void Ensure(DateTimeOffset t)
        {
            if (sys != null && (t - opened).TotalHours < 1)
                return;
            Close();
            opened = t;
            var folder = Path.Combine(Session, (++segment).ToString("0000"));
            Directory.CreateDirectory(folder);
            sys = Writer(Path.Combine(folder, "system.csv"), Sys);
            procs = Writer(Path.Combine(folder, "processes.csv"), Procs);
            events = Writer(Path.Combine(folder, "events.csv"), Events);
            File.WriteAllText(Path.Combine(folder, "Прочти.txt"), Info, new UTF8Encoding(true));
        }
        void Keep(Part p)
        {
            history.Enqueue(p);
            while (history.Count > 0 && ((p.At - history.Peek().At).TotalMinutes > 15 || history.Count > 2400))
                history.Dequeue();
        }
        public void Event(string type, string detail)
        {
            DateTimeOffset t = DateTimeOffset.Now;
            string row = Iso(t) + ";" + Safe(type) + ";" + Safe(detail);
            lock (sync)
            {
                Ensure(t);
                events.WriteLine(row);
                events.Flush();
                Keep(new Part { At = t, Event = row });
            }
        }
        public void Write(Sample r)
        {
            var time = Iso(r.At);
            string row = string.Join(";", time, Num(r.Seconds), Num(r.Cpu), Num(r.Unattributed), r.ProcessCount.ToString(), r.Unread.ToString(),
                Num(r.Ram), Num(r.FreeMb), Num(r.CpuT), Num(r.CoreT), Num(r.CpuW), Num(r.Thermal), Num(r.PastThermal), Safe(r.HotCores),
                Num(r.Gpu), Num(r.GpuT), Num(r.GpuW), Num(r.VideoRam), Num(r.Spot), Num(r.MemoryT), Num(r.GpuThermal), Num(r.Fan), Safe(r.FanName), Num(r.GpuFan), Num(r.NvFanPercent),
                r.Hw, r.HwStamp > 0 ? r.HwStamp.ToString() : "", r.GpuSource, Num(r.Reserved), Num(r.LegacyRam), Num(r.GpuSoft), Num(r.GpuHard), Num(r.GpuCap), Num(r.GpuBrake), Num(r.CpuHwMax), Safe(r.Alert),
                Safe(r.CpuState), Safe(r.PackageSource), Safe(r.CoreSource), Safe(r.PowerSource), Safe(r.PerCore));
            var apps = new StringBuilder();
            foreach (var p in r.Processes.OrderByDescending(x => x.Cpu).Take(12).Concat(r.Processes.Where(x => x.Cpu >= 0.1)).Concat(r.Processes.OrderByDescending(x => x.MB).Take(5)).Distinct())
                apps.AppendLine(string.Join(";", time, Safe(p.Name), p.Pid.ToString(), p.Born.ToString(), Num(p.Cpu), Num(p.MB)));
            var chunk = apps.ToString();
            lock (sync)
            {
                Ensure(r.At);
                sys.WriteLine(row);
                procs.Write(chunk);
                sys.Flush();
                procs.Flush();
                Keep(new Part { At = r.At, Row = row, Apps = chunk });
            }
        }
        static StreamWriter Entry(ZipArchive zip, string name) => new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(true));
        public void Save(string file)
        {
            Part[] a;
            lock (sync)
            {
                a = history.Where(p => DateTimeOffset.Now - p.At <= TimeSpan.FromMinutes(15)).ToArray();
            }
            var tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var z = ZipFile.Open(tmp, ZipArchiveMode.Create))
                {
                    using (var w = Entry(z, "system.csv"))
                    {
                        w.WriteLine(Sys);
                        foreach (var p in a)
                        if (p.Row != null)
                            w.WriteLine(p.Row);
                    }
                    using (var w = Entry(z, "processes.csv"))
                    {
                        w.WriteLine(Procs);
                        foreach (var p in a)
                        if (p.Apps != null)
                            w.Write(p.Apps);
                    }
                    using (var w = Entry(z, "events.csv"))
                    {
                        w.WriteLine(Events);
                        foreach (var p in a)
                        if (p.Event != null)
                            w.WriteLine(p.Event);
                    }
                    using (var w = Entry(z, "Readme.txt"))
                        w.WriteLine(Info);
                }
                if (File.Exists(file))
                    File.Replace(tmp, file, null);
                else
                    File.Move(tmp, file);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        void Close()
        {
            sys?.Dispose();
            procs?.Dispose();
            events?.Dispose();
            sys = procs = events = null;
        }
        public void Dispose()
        {
            lock (sync)
                Close();
        }
    }
    // A cooperating task updates monitor.csv and checks for a STOP file.
    // Never select a process by name, and never terminate a process from here.
    sealed class Link
    {
        readonly string dir;

        public Link(string folder)
        {
            if (folder == null)
                return;
            if (!System.Text.RegularExpressions.Regex.IsMatch(folder, @"^[a-zA-Z]:[\\/]"))
                throw new ArgumentException("Для --watch нужен полный локальный путь.");
            dir = Path.GetFullPath(folder);
            var drive = new DriveInfo(Path.GetPathRoot(dir));
            if ((drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) || !Directory.Exists(dir) || !LocalDirectory())
                throw new ArgumentException("Укажите существующую папку на локальном диске без ссылок.");
        }
        bool LocalDirectory()
        {
            var node = new DirectoryInfo(dir);
            if (node.Parent == null)
                return false;
            for (; node != null; node = node.Parent)
                if ((node.Attributes & FileAttributes.ReparsePoint) != 0)
                    return false;
            return true;
        }
        public bool Linked => dir != null;
        string PathFor(string f) => Path.Combine(dir, f);
        public bool Active
        {
            get
            {
                if (!Linked)
                    return false;
                try
                {
                    if (!LocalDirectory() || File.Exists(PathFor("STOP")) || File.Exists(PathFor("summary.json")))
                        return false;
                    var file = new FileInfo(PathFor("monitor.csv"));
                    if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0)
                        return false;
                    double age = (DateTime.UtcNow - file.LastWriteTimeUtc).TotalSeconds;
                    return age >= 0 && age < 5;
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }
        }
        public bool Request()
        {
            if (!Active)
                return false;
            using (new FileStream(PathFor("STOP"), FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite))
            {
            }
            return true;
        }
    }
}
