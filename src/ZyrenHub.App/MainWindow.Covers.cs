using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private static readonly HttpClient CoverHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly Dictionary<string, Task<string?>> _covers = new();

    private Grid Art(Game game, double width, double height)
    {
        var art = new Grid { Width = width, Height = height, CornerRadius = new CornerRadius(16), Background = Brush(90, 109, 63, 217) };
        art.Children.Add(new TextBlock { Text = game.Name, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12), VerticalAlignment = VerticalAlignment.Bottom, FontFamily = new FontFamily("Bahnschrift") });
        LoadCover(game, art);
        return art;
    }

    private async void LoadCover(Game game, Grid art)
    {
        try
        {
            if (!_covers.TryGetValue(game.Id, out var task)) _covers[game.Id] = task = FindCoverAsync(game);
            if (await task is { } file)
                {
                var source = new BitmapImage { DecodePixelWidth = 360 };
                var image = new Image { Stretch = Stretch.UniformToFill, Source = source };
                image.ImageOpened += (_, _) =>
                {
                    if (source.PixelWidth > source.PixelHeight * 0.9) { image.Stretch = Stretch.Uniform; image.Margin = new Thickness(14); }
                };
                source.UriSource = new Uri(file);
                art.Children.Add(image);
            }
        }
        catch (Exception ex) { Log.Warning(ex, "Okładka: {Game}", game.Name); }
    }

    // najpierw dysk, potem sklep Steam po numerze lub nazwie gry
    private static async Task<string?> FindCoverAsync(Game game)
    {
        var steam = (Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string)?.Replace('/', '\\');
        if (Covers.Find(game.Id, CoverDir, steam) is { } local) return local;

        // FiveM nie ma strony w Steam, więc dostaje okładkę GTA V
        var appId = game.Id.StartsWith("steam:") ? game.Id["steam:".Length..] : game.Name == "FiveM" ? "271590" : await SteamIdAsync(game.Name);
        var url = appId is null ? null : await SteamArtAsync(appId, "library_capsule_2x", "library_capsule", "header");
        if (url is null && game.Name.EndsWith(" Demo", StringComparison.OrdinalIgnoreCase)
            && await SteamIdAsync(game.Name[..^5]) is { } full) url = await SteamArtAsync(full, "library_capsule_2x", "library_capsule", "header");
        url ??= (await WikiAsync(game.Name, "en"))?.Image;
        if (url is null) { Log.Information("Brak okładki: {Game}", game.Name); return null; }

        var temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"zyren-{Guid.NewGuid():N}.jpg");
        await File.WriteAllBytesAsync(temp, await DownloadAsync(url));
        Covers.Set(game.Id, CoverDir, temp);
        File.Delete(temp);
        return Covers.Find(game.Id, CoverDir, steam);
    }

    // nowsze gry mają grafiki pod zmiennym adresem, więc pytamy o niego Steam
    private static async Task<string?> SteamArtAsync(string appId, params string[] keys)
    {
        if (!int.TryParse(appId, out var id)) return null;
        var query = JsonSerializer.Serialize(new { ids = new[] { new { appid = id } }, context = new { language = "english", country_code = "PL" }, data_request = new { include_assets = true } });
        using var doc = JsonDocument.Parse(await CoverHttp.GetStringAsync($"https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json={Uri.EscapeDataString(query)}"));
        if (!doc.RootElement.GetProperty("response").TryGetProperty("store_items", out var items) || items.GetArrayLength() == 0
            || !items[0].TryGetProperty("assets", out var assets) || !assets.TryGetProperty("asset_url_format", out var format)) return null;
        foreach (var key in keys)
            if (assets.TryGetProperty(key, out var file))
                return "https://shared.akamai.steamstatic.com/store_item_assets/" + format.GetString()!.Replace("${FILENAME}", file.GetString());
        return null;
    }

    // porównujemy nazwy bez znaków i dopisków typu „Legacy” czy „Demo”
    private static string Plain(string title)
    {
        var text = title.Split(" (")[0].ToLowerInvariant();
        foreach (var extra in new[] { " legacy", " enhanced", " demo", " definitive edition" }) text = text.Replace(extra, "");
        return new(text.Where(char.IsLetterOrDigit).ToArray());
    }

    private static async Task<string?> SteamIdAsync(string title)
    {
        if (Plain(title) == "grandtheftautov") return "271590";
        var json = await CoverHttp.GetStringAsync($"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(title)}&l=english&cc=PL");
        using var doc = JsonDocument.Parse(json);
        // tylko dokładna nazwa, żeby nie przypisać okładki innej gry
        foreach (var item in doc.RootElement.GetProperty("items").EnumerateArray())
            if (Plain(item.GetProperty("name").GetString() ?? "") == Plain(title))
                return item.GetProperty("id").GetInt32().ToString();
        return null;
    }

    private static async Task<byte[]> DownloadAsync(string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("ZyrenHub/0.2");
        using var response = await CoverHttp.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync();
    }

    // Wikipedia: opis i grafika dla gier, których nie ma w Steam (bez klucza API)
    private static async Task<(string? Image, string Text)?> WikiAsync(string name, string language)
    {
        var query = Uri.EscapeDataString($"{name} video game".Replace(" video game", language == "en" ? " video game" : " gra komputerowa"));
        var bytes = await DownloadAsync($"https://{language}.wikipedia.org/w/api.php?action=query&format=json&generator=search&gsrsearch={query}&gsrlimit=5"
            + "&prop=pageimages|extracts&piprop=thumbnail&pithumbsize=600&pilicense=any&exintro=1&explaintext=1&exlimit=max");
        using var doc = JsonDocument.Parse(bytes);
        if (!doc.RootElement.TryGetProperty("query", out var result)) return null;
        // tylko artykuł o tej samej nazwie, w kolejności wyników wyszukiwania
        foreach (var page in result.GetProperty("pages").EnumerateObject().Select(p => p.Value).OrderBy(p => p.GetProperty("index").GetInt32()))
        {
            if (Plain(page.GetProperty("title").GetString() ?? "") != Plain(name)) continue;
            var image = page.TryGetProperty("thumbnail", out var thumb) ? thumb.GetProperty("source").GetString() : null;
            return (image, page.TryGetProperty("extract", out var text) ? text.GetString() ?? "" : "");
        }
        return null;
    }

}
