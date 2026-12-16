using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Pulse
{
    interface ICpuReader : IDisposable
    {
        CpuReading Read();
    }

    // Each reading belongs to a single poll. Never reuse an earlier value when a sensor disappears.
    sealed class CpuReading
    {
        static readonly Regex CoreLabel = new Regex(@"^(?:CPU Core(?: #\d+)?|[PE]-Core #\d+)$", RegexOptions.CultureInvariant);
        readonly Dictionary<int, double> powerByChip = new Dictionary<int, double>();
        readonly HashSet<int> active = new HashSet<int>();
        readonly Dictionary<string, double> cores = new Dictionary<string, double>();
        public double Package { get; private set; } = -1;
        public double Hottest { get; private set; } = -1;
        public bool HasTemperature => active.Count != 0;
        public double Watts => active.Count > 0 && active.All(powerByChip.ContainsKey)
            ? active.Sum(id => powerByChip[id]) : -1;
        public string PerCore => string.Join(" | ", cores.Select(k => k.Key + "=" +
            k.Value.ToString("0.#", CultureInfo.InvariantCulture)));

        public void WriteFrame(BinaryWriter output)
        {
            output.Write(Package);
            output.Write(Hottest);
            output.Write(Watts);
            output.Write(cores.Count);
            foreach (var item in cores) { output.Write(item.Key); output.Write(item.Value); }
        }

        public static CpuReading ReadFrame(BinaryReader input)
        {
            var r = new CpuReading();
            r.Add(0, "CPU Package", false, input.ReadDouble());
            r.Add(0, "Core Max", false, input.ReadDouble());
            r.Add(0, "CPU Package", true, input.ReadDouble());
            int n = input.ReadInt32();
            if (n < 0 || n > 4096) throw new InvalidDataException();
            for (int i = 0; i < n; i++)
            {
                var name = input.ReadString();
                double value = input.ReadDouble();
                int split = name.IndexOf(' ');
                if (split < 4 || split > 9 || !Regex.IsMatch(name.Substring(0, split), @"^CPU[0-9]+$") ||
                    !CoreLabel.IsMatch(name.Substring(split + 1)) || !(value > 0 && value <= r.Hottest))
                    throw new InvalidDataException();
                r.cores[name] = value;
            }
            return r;
        }

        public void Add(int packageIndex, string name, bool power, double value)
        {
            if (string.IsNullOrEmpty(name) || !(value > 0) || double.IsInfinity(value)) return;
            if (power)
            {
                if (name == "CPU Package" || name == "Package")
                    powerByChip[packageIndex] = value;
                return;
            }
            if (value >= 150) return;
            if (name == "CPU Package" || name == "Core (Tdie)" || name == "Core (Tctl/Tdie)")
                Package = Math.Max(Package, value);
            else if (name == "Core Max" || CoreLabel.IsMatch(name))
            {
                Hottest = Math.Max(Hottest, value);
                if (name != "Core Max")
                    cores["CPU" + packageIndex + " " + name] = value;
            }
            else return; // e.g. distance to TjMax is not the current temperature.
            active.Add(packageIndex);
        }
    }

    sealed class CpuMonitor : IDisposable
    {
        const string Native = "LibreHardwareMonitor";
        const string Shared = "HWiNFO";
        readonly Func<string> availability;
        readonly Func<ICpuReader> factory;
        ICpuReader reader;
        string state;
        long nextAttempt;

        public CpuMonitor(bool enabled) : this(enabled ? (Func<string>)DriverStatus : () => "disabled", () => new LibreCpu()) { }

        internal CpuMonitor(Func<string> availability, Func<ICpuReader> factory)
        {
            this.availability = availability;
            this.factory = factory;
        }

        internal static string DriverStatus()
        {
            if (!Environment.Is64BitProcess ||
                !string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "AMD64", StringComparison.OrdinalIgnoreCase))
                return "unsupported";
            // Presence is only a hint. Successful, fresh temperature readings determine readiness.
            using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO"))
            using (var installed = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                return key == null && installed == null ? "driver_missing" : null;
        }

        CpuReading Poll()
        {
            if (reader == null && System.Diagnostics.Stopwatch.GetTimestamp() < nextAttempt) return null;
            try
            {
                if (reader == null)
                {
                    state = availability();
                    if (state != null) { Defer(); return null; }
                    reader = factory();
                }
                var result = reader.Read();
                if (result != null && result.HasTemperature)
                {
                    state = "active";
                    return result;
                }
                state = "no_data";
            }
            catch (UnauthorizedAccessException) { state = "access_denied"; }
            catch (SecurityException) { state = "access_denied"; }
            catch (Exception) { state = "error"; }
            Defer();
            return null;
        }

        void Defer()
        {
            Dispose();
            nextAttempt = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency * 30L;
        }

        public void Apply(Sample sample, CpuChannel channel = null)
        {
            CpuReading cpu;
            if (channel == null)
            {
                cpu = Poll();
                sample.CpuState = state;
            }
            else
            {
                var frame = channel.Current;
                bool freshFrame = frame != null && frame.Fresh(System.Diagnostics.Stopwatch.GetTimestamp());
                cpu = !channel.Closed && freshFrame && frame.Reading.HasTemperature ? frame.Reading : null;
                sample.CpuState = cpu != null ? "active" :
                    channel.Closed ? (frame != null && !frame.Reading.HasTemperature ? "reader_empty" : "reader_stopped") :
                    frame == null ? "connecting" : "reader_wait";
            }
            // Preserve a valid higher measurement from an independent sensor for warnings.
            bool fresh = sample.Hw == "ok";
            double hwPackage = fresh && sample.CpuT > 0 && sample.CpuT < 150 ? sample.CpuT : -1;
            double hwCore = fresh && sample.CoreT > 0 && sample.CoreT < 150 ? sample.CoreT : -1;
            double hwPower = fresh && sample.CpuW >= 0 && !double.IsInfinity(sample.CpuW) ? sample.CpuW : -1;
            sample.CpuT = Math.Max(cpu?.Package ?? -1, hwPackage);
            sample.CoreT = Math.Max(cpu?.Hottest ?? -1, hwCore);
            sample.CpuW = Math.Max(cpu?.Watts ?? -1, hwPower);
            sample.PackageSource = Source(sample.CpuT, cpu?.Package);
            sample.CoreSource = Source(sample.CoreT, cpu?.Hottest);
            sample.PowerSource = Source(sample.CpuW, cpu?.Watts);
            sample.PerCore = cpu?.PerCore ?? "";
        }

        static string Source(double value, double? direct) => value < 0 ? "" : value == direct ? Native : Shared;

        public void Dispose()
        {
            try { reader?.Dispose(); }
            catch (Exception) { /* Releasing the optional reader must not stop the main log. */ }
            finally { reader = null; }
        }
    }
}
