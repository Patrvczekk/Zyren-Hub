using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Serilog;
using Windows.Graphics.Imaging;
using ZyrenHub.Core;
using ZyrenHub.Games;

namespace ZyrenHub.App;

// tło z rozmytej okładki i karta „ostatnio grane” pod menu
public sealed partial class MainWindow
{
    private Game? _dockGame;
    private string _ambient = "";
    private bool _ambientSecond;

    private void UpdateDock()
    {
        if (_db is null) return;
        var game = _db.Sessions().OrderByDescending(s => s.End)
            .Select(s => _games.FirstOrDefault(g => g.Id == s.GameId))
            .FirstOrDefault(g => g is not null && !_settings.HiddenGames.Contains(g.Id));
        if (game is null) { Dock.Visibility = Visibility.Collapsed; _dockGame = null; return; }
        if (_dockGame?.Id == game.Id) return;
        _dockGame = game;

        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var art = Art(game, 40, 56);
        art.CornerRadius = new CornerRadius(10);
        art.Tapped += (_, _) => { Navigate("library"); ShowGame(game); };
        Place(row, art, 0);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        text.Children.Add(Label("Ostatnio grane", 10, 0.55));
        var name = Label(game.Name, 13);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Children.Add(name);
        Place(row, text, 1);
        if (Launch.Target(game) is { } target)
        {
            var play = new Button { Content = "▶", Width = 38, Height = 38, Padding = new Thickness(0), CornerRadius = new CornerRadius(19), VerticalAlignment = VerticalAlignment.Center };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(play, $"Graj w {game.Name}");
            play.Click += (_, _) =>
            {
                try { OpenAsUser(target); }
                catch (Exception ex) { Log.Error(ex, "Nie uruchomiono {Game}", game.Name); }
            };
            Springy(play);
            Place(row, play, 2);
        }
        Dock.Child = row;
        Dock.Visibility = Visibility.Visible;
        if (_page != "game") SetAmbient(game);
    }

    private async void SetAmbient(Game game)
    {
        if (!_settings.GameBackdrop || _ambient == game.Id) return;
        _ambient = game.Id;
        try
        {
            if (!_covers.TryGetValue(game.Id, out var task)) _covers[game.Id] = task = FindCoverAsync(game);
            if (await task is not { } file) return;
            var picture = await BlurAsync(file);
            if (_ambient != game.Id) return;
            _ambientSecond = !_ambientSecond;
            var next = _ambientSecond ? AmbientB : AmbientA;
            var previous = _ambientSecond ? AmbientA : AmbientB;
            next.Source = picture;
            // płynne przenikanie między grami
            Animate(previous, "Opacity", previous.Opacity, 0, 900);
            Animate(next, "Opacity", 0, 0.6, 900);
        }
        catch (Exception ex) { Log.Warning(ex, "Tło: {Game}", game.Name); }
    }

    // mała kopia okładki rozmyta trzy razy; po rozciągnięciu daje miękką plamę kolorów
    private static async Task<WriteableBitmap> BlurAsync(string file)
    {
        const int width = 96, height = 60, radius = 5;
        using var stream = File.OpenRead(file);
        var decoder = await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream());
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
            new BitmapTransform { ScaledWidth = width, ScaledHeight = height, InterpolationMode = BitmapInterpolationMode.Fant },
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        var pixels = data.DetachPixelData();
        var copy = new byte[pixels.Length];
        for (var pass = 0; pass < 6; pass++)
        {
            Array.Copy(pixels, copy, pixels.Length);
            var horizontal = pass % 2 == 0;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    int b = 0, g = 0, r = 0;
                    for (var k = -radius; k <= radius; k++)
                    {
                        var sx = horizontal ? Math.Clamp(x + k, 0, width - 1) : x;
                        var sy = horizontal ? y : Math.Clamp(y + k, 0, height - 1);
                        var i = (sy * width + sx) * 4;
                        b += copy[i]; g += copy[i + 1]; r += copy[i + 2];
                    }
                    var at = (y * width + x) * 4;
                    const int count = radius * 2 + 1;
                    pixels[at] = (byte)(b / count); pixels[at + 1] = (byte)(g / count); pixels[at + 2] = (byte)(r / count); pixels[at + 3] = 255;
                }
        }
        var bitmap = new WriteableBitmap(width, height);
        using (var target = bitmap.PixelBuffer.AsStream()) await target.WriteAsync(pixels);
        bitmap.Invalidate();
        return bitmap;
    }
}
