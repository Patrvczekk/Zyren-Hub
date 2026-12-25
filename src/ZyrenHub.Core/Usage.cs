namespace ZyrenHub.Core;

public static class Usage
{
    public static (TimeSpan Week, TimeSpan Month) Periods(IEnumerable<Session> sessions, DateTime localNow)
    {
        var monday = localNow.Date.AddDays(-(((int)localNow.DayOfWeek + 6) % 7));
        var first = new DateTime(localNow.Year, localNow.Month, 1);
        TimeSpan Since(DateTime from) => new(sessions.Where(s => s.Start.ToLocalTime() >= from).Sum(s => (s.End - s.Start).Ticks));
        return (Since(monday), Since(first));
    }

    /// <summary>Rozmiary podfolderów. Niedostępne pliki i dowiązania są pomijane.</summary>
    public static List<(string Name, long Bytes)> FolderSizes(string root)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        return new DirectoryInfo(root).EnumerateDirectories("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Select(d => (d.Name, d.EnumerateFiles("*", options).Sum(f => f.Length)))
            .OrderByDescending(x => x.Item2).ToList();
    }
}
