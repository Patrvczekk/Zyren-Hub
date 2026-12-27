using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;

namespace ZyrenHub.Core;

public sealed record Finding(string Title, string Severity, string Evidence, string Advice);

public static class Diagnostics
{
    public static List<Finding> Check(Snapshot s)
    {
        var list = new List<Finding>();
        void Add(Reading r, double limit, string title, string severity, string advice)
        {
            if (r.Value > limit) list.Add(new(title, severity, $"Odczyt: {r} (próg {limit:0})", advice));
        }
        Add(s.CpuTemp, 90, "Wysoka temperatura procesora", "Ostrzeżenie", "Sprawdź chłodzenie i kurz. Pojedynczy odczyt nie oznacza usterki.");
        Add(s.GpuTemp, 85, "Wysoka temperatura karty graficznej", "Ostrzeżenie", "Sprawdź wentylatory i przepływ powietrza.");
        Add(s.RamLoad, 90, "Prawie pełna pamięć RAM", "Informacja", "Zamknij programy, których nie używasz.");
        foreach (var d in s.Disks) Add(d.Used, 90, $"Mało miejsca: {d.Name}", "Informacja", "Zwolnij miejsce na dysku.");
        return list;
    }
}

public sealed record Stats(int Count, TimeSpan Total, TimeSpan Average, TimeSpan Longest, IReadOnlyList<(DateOnly Day, TimeSpan Time)> Days)
{
    public static Stats From(IReadOnlyList<Session> sessions, DateTime localNow)
    {
        var lengths = sessions.Select(s => (s.End - s.Start).Ticks).ToList();
        var today = DateOnly.FromDateTime(localNow);
        var days = Enumerable.Range(0, 7).Select(i => today.AddDays(-i)).Select(day => (day,
            new TimeSpan(sessions.Where(s => DateOnly.FromDateTime(s.Start.ToLocalTime()) == day).Sum(s => (s.End - s.Start).Ticks)))).ToList();
        return new(lengths.Count, new(lengths.Sum()), new(lengths.Count == 0 ? 0 : (long)lengths.Average()),
            new(lengths.DefaultIfEmpty().Max()), days);
    }
}

public static class Benchmarks
{
    public static double CpuMbPerSecond(TimeSpan duration)
    {
        long blocks = 0;
        var clock = Stopwatch.StartNew();
        Parallel.For(0, Environment.ProcessorCount, _ =>
        {
            var data = new byte[1 << 20];
            // co najmniej jeden blok, także gdy wątek ruszy z opóźnieniem
            do { SHA256.HashData(data); Interlocked.Increment(ref blocks); } while (clock.Elapsed < duration);
        });
        return blocks / clock.Elapsed.TotalSeconds;
    }

    public static double MemoryGbPerSecond(TimeSpan duration)
    {
        var a = new byte[64 << 20];
        var b = new byte[64 << 20];
        long copies = 0;
        var clock = Stopwatch.StartNew();
        do { a.CopyTo(b, 0); copies++; } while (clock.Elapsed < duration);
        return copies * 64 / 1024.0 / clock.Elapsed.TotalSeconds;
    }

    public static double DiskWriteMbPerSecond(string folder, int megabytes)
    {
        var file = Path.Combine(folder, $"bench-{Guid.NewGuid():N}.tmp");
        var data = new byte[1 << 20];
        Random.Shared.NextBytes(data);
        try
        {
            var clock = Stopwatch.StartNew();
            using (var f = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                for (var i = 0; i < megabytes; i++) f.Write(data);
            return megabytes / clock.Elapsed.TotalSeconds;
        }
        finally { File.Delete(file); }
    }
}

public static class NetworkTools
{
    public static async Task<string> ReportAsync()
    {
        var lines = new List<string>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
            lines.Add($"{n.Name}: DNS {string.Join(", ", n.GetIPProperties().DnsAddresses)}");
        foreach (var host in new[] { "1.1.1.1", "8.8.8.8" })
        {
            try
            {
                using var ping = new Ping();
                var r = await ping.SendPingAsync(IPAddress.Parse(host), 2000);
                lines.Add($"Ping {host}: {(r.Status == IPStatus.Success ? $"{r.RoundtripTime} ms" : "brak odpowiedzi")}");
            }
            catch (PingException) { lines.Add($"Ping {host}: błąd"); }
        }
        return string.Join("\n", lines);
    }
}
