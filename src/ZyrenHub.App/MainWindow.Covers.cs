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

        var appId = game.Id.StartsWith("steam:") ? game.Id["steam:".Length..] : await SteamIdAsync(game.Name);
        if (appId is null) return null;
        foreach (var name in new[] { "library_600x900.jpg", "header.jpg" })
        {
            using var response = await CoverHttp.GetAsync($"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/{name}");
            if (!response.IsSuccessStatusCode) continue;
            var temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"zyren-{Guid.NewGuid():N}.jpg");
            await File.WriteAllBytesAsync(temp, await response.Content.ReadAsByteArrayAsync());
            Covers.Set(game.Id, CoverDir, temp);
            File.Delete(temp);
            return Covers.Find(game.Id, CoverDir, steam);
        }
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
