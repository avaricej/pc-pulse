using System;
using LibreHardwareMonitor.Hardware;

namespace Pulse
{
    sealed class LibreCpu : ICpuReader
    {
        readonly Computer computer = new Computer();
        bool disposed;

        public LibreCpu()
        {
            try
            {
                // Open with all groups off so Close can unwind a failed CPU probe.
                computer.Open();
                computer.IsCpuEnabled = true;
            }
            catch
            {
                computer.Close();
                throw;
            }
        }

        public static string Version() => typeof(Computer).Assembly.GetName().Version.ToString();

        static bool Wanted(ISensor sensor) =>
            sensor.SensorType == SensorType.Temperature || sensor.SensorType == SensorType.Power;

        public CpuReading Read()
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(LibreCpu));

            var reading = new CpuReading();
            int packageIndex = 0;
            foreach (var cpu in computer.Hardware)
            {
                if (cpu.HardwareType != HardwareType.Cpu)
                    continue;

                // LHM can retain Value on a skipped read. This private minimum is
                // repopulated on a fresh write, even if the value did not change.
                var sensors = cpu.Sensors;
                foreach (var sensor in sensors)
                    if (Wanted(sensor))
                        sensor.ResetMin();

                cpu.Update();
                foreach (var sensor in sensors)
                {
                    if (!Wanted(sensor) || !sensor.Min.HasValue)
                        continue;
                    float value = sensor.Value.GetValueOrDefault();
                    if (value <= 0 || float.IsNaN(value) || float.IsInfinity(value))
                        continue;
                    reading.Add(packageIndex, sensor.Name, sensor.SensorType == SensorType.Power, value);
                }
                packageIndex++;
            }
            return reading;
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            computer.Close();
        }
    }
}
