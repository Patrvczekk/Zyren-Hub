using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZyrenHub.Core;

public static class Updates
{
    public static bool ValidRepo(string repo) => Regex.IsMatch(repo, @"^[\w-]+/[\w.-]+$");

    public static bool IsNewer(string tag, Version current) =>
        Version.TryParse(tag.TrimStart('v', 'V'), out var v) && v > current;

    /// <summary>Tag najnowszego wydania z publicznego repozytorium; null, gdy wydań brak.</summary>
    public static async Task<string?> LatestAsync(string repo)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ZyrenHub", "0.1"));
        using var response = await http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest");
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("tag_name").GetString();
    }
}
