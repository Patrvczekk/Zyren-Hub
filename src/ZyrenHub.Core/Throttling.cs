namespace ZyrenHub.Core;

public sealed record ClockSample(double Load, double Temperature, double Clock);

public static class Throttling
{
    /// <summary>Heurystyka: gorący, obciążony procesor wyraźnie zwalnia względem najwyższego taktowania z próbki.</summary>
    public static Finding? Check(IReadOnlyList<ClockSample> samples)
    {
        if (samples.Count < 5) return null;
        var max = samples.Max(s => s.Clock);
        var slow = samples.Count(s => s.Temperature >= 90 && s.Load >= 70 && s.Clock < max * 0.8);
        return slow >= 3
            ? new("Możliwy thermal throttling", "Ostrzeżenie",
                $"{slow} z {samples.Count} próbek: co najmniej 90 °C, duże obciążenie i taktowanie poniżej 80% z {max:0} MHz",
                "Sprawdź chłodzenie. To przypuszczenie, nie potwierdzona usterka.")
            : null;
    }

    public static ClockSample? From(IReadOnlyList<RawSensor> sensors)
    {
        var s = Snapshot.From(sensors);
        var clocks = sensors.Where(x => x.Kind == DeviceKind.Cpu && x.Type == SensorKind.Clock && x.Name.Contains("Core") && x.Value > 0)
            .Select(x => x.Value!.Value).ToList();
        return s.CpuLoad.Value is double load && s.CpuTemp.Value is double temp && clocks.Count > 0
            ? new(load, temp, clocks.Average()) : null;
    }
}
