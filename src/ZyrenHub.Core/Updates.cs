using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZyrenHub.Core;

public static class Updates
{
    public static bool ValidRepo(string repo) => Regex.IsMatch(repo, @"^[\w-]+/[\w.-]+$");

    public static bool IsNewer(string tag, Version current) =>
        Version.TryParse(tag.TrimStart('v', 'V'), out var v) && v > current;

    public sealed record Release(string Tag, string? SetupUrl, string? Sha256);

    /// <summary>Najnowsze wydanie z publicznego repozytorium; null, gdy wydań brak.</summary>
    public static async Task<Release?> LatestAsync(string repo)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZyrenHub", "0.2"));
        using var response = await http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest");
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var tag = doc.RootElement.GetProperty("tag_name").GetString()!;
        foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != "ZyrenHub-Setup.exe") continue;
            var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
            return new(tag, asset.GetProperty("browser_download_url").GetString(),
                digest?.StartsWith("sha256:") == true ? digest[7..] : null);
        }
        return new(tag, null, null);
    }
}
