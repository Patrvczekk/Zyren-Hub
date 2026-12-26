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
                art.Children.Add(new Image { Stretch = Stretch.UniformToFill, Source = new BitmapImage(new Uri(file)) { DecodePixelWidth = 360 } });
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
        if (url is null) { Log.Information("Brak okładki: {Game}", game.Name); return null; }

        var temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"zyren-{Guid.NewGuid():N}.jpg");
        await File.WriteAllBytesAsync(temp, await CoverHttp.GetByteArrayAsync(url));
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

    private static async Task<string?> SteamIdAsync(string title)
    {
        static string Plain(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        var json = await CoverHttp.GetStringAsync($"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(title)}&l=english&cc=PL");
        using var doc = JsonDocument.Parse(json);
        // tylko dokładna nazwa, żeby nie przypisać okładki innej gry
        foreach (var item in doc.RootElement.GetProperty("items").EnumerateArray())
            if (Plain(item.GetProperty("name").GetString() ?? "") == Plain(title))
                return item.GetProperty("id").GetInt32().ToString();
        return null;
    }
}
