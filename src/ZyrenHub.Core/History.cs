namespace ZyrenHub.Core;

public sealed record BenchmarkResult(DateTime Time, double Cpu, double Ram, double Disk, int Threads);

public static class SessionEdit
{
    /// <summary>Sesji w toku nie wolno zmieniać, bo śledzenie nadpisałoby poprawkę.</summary>
    public static bool Allowed(Session s, DateTime utcNow) => utcNow - s.End > TimeSpan.FromMinutes(1);

    public static Session? WithMinutes(Session s, double minutes, DateTime utcNow) =>
        Allowed(s, utcNow) && minutes > 0 && minutes <= 24 * 60 && s.Start.AddMinutes(minutes) <= utcNow
            ? s with { End = s.Start.AddMinutes(minutes) } : null;
}
