namespace ZyrenHub.Core;

public enum DeviceKind { Cpu, Gpu, Memory, Motherboard, Storage, Network, Other }
public enum SensorKind { Load, Temperature, Clock, Data, SmallData, Other }

public sealed record RawSensor(string DeviceId, string Device, DeviceKind Kind, string Name, SensorKind Type, double? Value);

public sealed record Reading(double? Value, string Unit)
{
    public override string ToString() => Value is double v ? $"{v:0.#} {Unit}" : "Brak odczytu";
}

public sealed record DiskUsage(string Name, Reading Used);

public sealed record Snapshot(Reading CpuLoad, Reading CpuTemp, string? GpuName, Reading GpuLoad, Reading GpuTemp,
    Reading RamLoad, Reading VramUsed, Reading VramTotal, IReadOnlyList<DiskUsage> Disks)
{
    public static Snapshot From(IReadOnlyList<RawSensor> all)
    {
        var cpu = all.Where(s => s.Kind == DeviceKind.Cpu).ToList();
        // przy iGPU + karcie dedykowanej wybieramy tę z największą pamięcią
        var gpu = all.Where(s => s.Kind == DeviceKind.Gpu).GroupBy(s => s.DeviceId)
            .OrderByDescending(g => Pick(g, SensorKind.SmallData, "GPU Memory Total") ?? 0)
            .FirstOrDefault()?.ToList() ?? [];
        var ram = all.Where(s => s.Kind == DeviceKind.Memory && !s.Device.Contains("Virtual"));
        var disks = all.Where(s => s.Kind == DeviceKind.Storage && s.Type == SensorKind.Load && s.Name == "Used Space")
            .Select(s => new DiskUsage(s.Device, new(s.Value, "% zajęte"))).ToList();

        return new(
            new(Pick(cpu, SensorKind.Load, "CPU Total"), "%"),
            Temp(Pick(cpu, SensorKind.Temperature, "CPU Package", "Core (Tctl/Tdie)", "Core (Tctl)")),
            gpu.FirstOrDefault()?.Device,
            new(Pick(gpu, SensorKind.Load, "GPU Core", "D3D 3D"), "%"),
            Temp(Pick(gpu, SensorKind.Temperature, "GPU Core")),
            new(Pick(ram, SensorKind.Load, "Memory"), "%"),
            new(Pick(gpu, SensorKind.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used"), "MB"),
            new(Pick(gpu, SensorKind.SmallData, "GPU Memory Total"), "MB"),
            disks);
    }

    // temperatura 0 oznacza w praktyce brak dostępu do czujnika
    private static Reading Temp(double? v) => new(v > 0 ? v : null, "°C");

    private static double? Pick(IEnumerable<RawSensor> list, SensorKind type, params string[] names) =>
        names.Select(n => list.FirstOrDefault(s => s.Type == type && s.Name == n && s.Value is not null)?.Value)
             .FirstOrDefault(v => v is not null);
}
