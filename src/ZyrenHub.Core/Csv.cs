using System.Globalization;

namespace ZyrenHub.Core;

public static class Csv
{
    public static string Line(params object[] cells) => string.Join(",", cells.Select(Cell));

    private static string Cell(object value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        // tekst zaczynający się jak formuła nie może się wykonać w arkuszu
        if (value is string && text.Length > 0 && "=+-@\t\r".Contains(text[0])) text = "'" + text;
        return text.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }

    public static IEnumerable<string> Sessions(IEnumerable<Session> sessions, Func<string, string> name) =>
        sessions.Select(s => Line(name(s.GameId), s.Start.ToString("O"), Math.Round((s.End - s.Start).TotalMinutes, 1)))
            .Prepend("gra,start_utc,minuty");

    public static IEnumerable<string> Benchmarks(IEnumerable<BenchmarkResult> results) =>
        results.Select(b => Line(b.Time.ToString("O"), b.Cpu, b.Ram, b.Disk, b.Threads))
            .Prepend("czas_utc,cpu_mb_s,ram_gb_s,dysk_mb_s,watki");
}
