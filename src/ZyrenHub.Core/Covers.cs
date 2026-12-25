using System.Security.Cryptography;
using System.Text;

namespace ZyrenHub.Core;

public static class Covers
{
    private static readonly string[] Types = [".jpg", ".jpeg", ".png"];

    private static string Key(string gameId) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(gameId)))[..16];

    /// <summary>Okładka wybrana przez użytkownika ma pierwszeństwo przed pamięcią podręczną Steama.</summary>
    public static string? Find(string gameId, string coverDir, string? steamDir)
    {
        var own = Types.Select(t => Path.Combine(coverDir, Key(gameId) + t)).FirstOrDefault(File.Exists);
        if (own is not null || steamDir is null || !gameId.StartsWith("steam:")) return own;

        var appId = gameId["steam:".Length..];
        var cache = Path.Combine(steamDir, "appcache", "librarycache");
        var flat = Path.Combine(cache, $"{appId}_library_600x900.jpg");
        if (File.Exists(flat)) return flat;
        var folder = Path.Combine(cache, appId);
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "library_600x900.jpg", SearchOption.AllDirectories).FirstOrDefault()
            : null;
    }

    public static void Set(string gameId, string coverDir, string source)
    {
        var type = Path.GetExtension(source).ToLowerInvariant();
        if (!Types.Contains(type)) throw new ArgumentException("Obsługiwane są pliki JPG i PNG.");
        Directory.CreateDirectory(coverDir);
        var target = Path.Combine(coverDir, Key(gameId) + type);
        File.Copy(source, target, overwrite: true);
        foreach (var other in Types.Where(t => t != type)) File.Delete(Path.Combine(coverDir, Key(gameId) + other));
    }
}
