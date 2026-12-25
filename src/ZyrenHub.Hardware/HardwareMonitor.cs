using LibreHardwareMonitor.Hardware;
using ZyrenHub.Core;

namespace ZyrenHub.Hardware;

public sealed class HardwareMonitor : IDisposable
{
    private readonly object _gate = new();
    private Computer? _computer;
    private bool _disposed;

    public IReadOnlyList<RawSensor> Read()
    {
        lock (_gate)
        {
            if (_disposed) return [];
            if (_computer is null)
            {
                var c = new Computer
                {
                    IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true,
                    IsMotherboardEnabled = true, IsStorageEnabled = true, IsNetworkEnabled = true
                };
                c.Open();
                _computer = c;
            }
            var result = new List<RawSensor>();
            foreach (var h in _computer.Hardware) Add(h, result);
            return result;
        }
    }

    private static void Add(IHardware h, List<RawSensor> result)
    {
        h.Update();
        var kind = h.HardwareType switch
        {
            HardwareType.Cpu => DeviceKind.Cpu,
            HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => DeviceKind.Gpu,
            HardwareType.Memory => DeviceKind.Memory,
            HardwareType.Motherboard or HardwareType.SuperIO => DeviceKind.Motherboard,
            HardwareType.Storage => DeviceKind.Storage,
            HardwareType.Network => DeviceKind.Network,
            _ => DeviceKind.Other
        };
        var id = h.Identifier.ToString();
        // wpis bez czujników, żeby urządzenie było widoczne na liście
        result.Add(new(id, h.Name, kind, "", SensorKind.Other, null));
        foreach (var s in h.Sensors)
        {
            var type = s.SensorType switch
            {
                SensorType.Load => SensorKind.Load,
                SensorType.Temperature => SensorKind.Temperature,
                SensorType.Clock => SensorKind.Clock,
                SensorType.Data => SensorKind.Data,
                SensorType.SmallData => SensorKind.SmallData,
                _ => SensorKind.Other
            };
            result.Add(new(id, h.Name, kind, s.Name, type, s.Value));
        }
        foreach (var sub in h.SubHardware) Add(sub, result);
    }

    public void Dispose()
    {
        lock (_gate) { _disposed = true; _computer?.Close(); _computer = null; }
    }
}
