using System.Text.RegularExpressions;

namespace ZyrenHub.Core;

public sealed record Game(string Id, string Name, string Source, string Path)
{
    public bool Owns(string exe)
    {
        var file = exe[(exe.LastIndexOf('\\') + 1)..].ToLowerInvariant();
        if (file.Contains("crash") || file.StartsWith("unins")) return false;
        return Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? exe.Equals(Path, StringComparison.OrdinalIgnoreCase)
            : exe.StartsWith(Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }
}

public sealed record Session(string Id, string GameId, DateTime Start, DateTime End);

public sealed class SessionTracker
{
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);
    private readonly Dictionary<string, Session> _open = new();

    /// <summary>Zwraca sesje do zapisania (otwarte mają End = ostatnio widziana).</summary>
    public IReadOnlyList<Session> Update(IEnumerable<Game> running, DateTime utcNow)
    {
        var games = running.DistinctBy(g => g.Id).ToList();
        if (games.Any(g => g.Id == "fivem"))
            games.RemoveAll(g => g.Name.StartsWith("Grand Theft Auto V", StringComparison.OrdinalIgnoreCase));

        foreach (var (id, s) in _open.ToList())
            if (utcNow - s.End > Grace) _open.Remove(id);
        foreach (var g in games)
            _open[g.Id] = _open.TryGetValue(g.Id, out var s)
                ? s with { End = utcNow }
                : new(Guid.NewGuid().ToString("N"), g.Id, utcNow, utcNow);
        return _open.Values.ToList();
    }
}

public static class Vdf
{
    public static IEnumerable<string> Values(string text, string key) =>
        Regex.Matches(text, "\"" + Regex.Escape(key) + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"")
            .Select(m => m.Groups[1].Value.Replace(@"\\", @"\"));
}
