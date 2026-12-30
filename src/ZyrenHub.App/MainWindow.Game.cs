using System.Net;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Serilog;
using ZyrenHub.Core;
using ZyrenHub.Games;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    // profil gry: duża grafika, statystyki i opis ze Steama
    private async void ShowGame(Game game)
    {
        if (_db is null) return;
        _page = "game";
        Heading.Text = game.Name;
        Subtitle.Text = game.Source;
        Body.Children.Clear();
        _values.Clear();
        Scroller.ChangeView(null, 0, null, true);
        PageIn.Begin();
        TintFromCover(game);
        SetAmbient(game);

        var back = new Button { Content = "← Wszystkie gry" };
        back.Click += (_, _) => Navigate("library");
        Body.Children.Add(back);

        // grafika po lewej, przycisk i liczby w kolumnie obok
        var top = new Grid { ColumnSpacing = 16 };
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        var hero = new Grid { MinHeight = 300, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(24), Background = Brush(70, 109, 63, 217) };
        var side = new StackPanel { Spacing = 12 };
        Place(top, hero, 0);
        Place(top, side, 1);
        Body.Children.Add(top);

        var sessions = _db.Sessions().Where(s => s.GameId == game.Id).ToList();
        if (Launch.Target(game) is { } target)
        {
            var play = new Button { Content = "▶  Graj", Style = (Style)Application.Current.Resources["AccentButtonStyle"], HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0, 18, 0, 18), CornerRadius = new CornerRadius(24), FontSize = 20 };
            play.Click += (_, _) => { try { OpenAsUser(target); } catch (Exception ex) { Log.Error(ex, "Nie uruchomiono {Game}", game.Name); play.Content = "Nie udało się uruchomić"; } };
            side.Children.Add(play);
        }
        var values = new[]
        {
            ("CZAS GRY", Time(new TimeSpan(sessions.Sum(s => (s.End - s.Start).Ticks)))),
            ("SESJE", sessions.Count.ToString()),
            ("OSTATNIO", sessions.Count == 0 ? "–" : sessions.Max(s => s.End).ToLocalTime().ToString("dd.MM.yyyy")),
            ("NAJDŁUŻSZA", sessions.Count == 0 ? "–" : Time(sessions.Max(s => s.End - s.Start))),
        };
        foreach (var (title, value) in values)
        {
            var box = new StackPanel { Spacing = 2 };
            box.Children.Add(Label(title, 11, 0.55));
            box.Children.Add(Label(value, 20));
            side.Children.Add(new Border { Style = (Style)Application.Current.Resources["GlassCard"], Padding = new Thickness(20, 12, 20, 12), Child = box });
        }
        var about = new StackPanel { Spacing = 8 };
        about.Children.Add(Label("O GRZE", 12, 0.55));
        var text = Label("", 15, 0.85);
        about.Children.Add(text);
        var loading = Skeleton(3);
        about.Children.Add(loading);
        about.Children.Add(Label($"Lokalizacja: {game.Path}", 12, 0.5));
        Body.Children.Add(new Border { Style = (Style)Application.Current.Resources["GlassCard"], Child = about });

        try
        {
            var appId = game.Id.StartsWith("steam:") ? game.Id["steam:".Length..] : game.Name == "FiveM" ? "271590" : await SteamIdAsync(game.Name);
            if (appId is null) { await ShowWikiAsync(game, hero, text); return; }
            if (await SteamArtAsync(appId, "library_hero_2x", "library_hero", "header") is { } art)
                {
                // wysokość liczona z proporcji grafiki, więc nic nie jest przycinane
                var source = new BitmapImage();
                var image = new Image { Stretch = Stretch.Uniform, Source = source };
                void Fit()
                {
                    if (source.PixelWidth > 0 && hero.ActualWidth > 0)
                        hero.Height = Math.Min(520, hero.ActualWidth * source.PixelHeight / source.PixelWidth);
                }
                image.ImageOpened += (_, _) => Fit();
                // przyciemniona kopia w tle wypełnia boki, gdy grafika ma inne proporcje
                hero.Children.Add(new Image { Stretch = Stretch.UniformToFill, Opacity = 0.3, Source = new BitmapImage(new Uri(art)) });
                hero.SizeChanged += (_, e) => { if (e.NewSize.Width != e.PreviousSize.Width) Fit(); };
                source.UriSource = new Uri(art);
                hero.Children.Add(image);
            }
            using var doc = JsonDocument.Parse(await CoverHttp.GetStringAsync($"https://store.steampowered.com/api/appdetails?appids={appId}&l=polish&cc=PL"));
            var entry = doc.RootElement.GetProperty(appId);
            if (!entry.GetProperty("success").GetBoolean()) { await ShowWikiAsync(game, hero, text); return; }
            var data = entry.GetProperty("data");
            var lines = new List<string> { WebUtility.HtmlDecode(data.GetProperty("short_description").GetString() ?? "") };
            if (data.TryGetProperty("genres", out var genres))
                lines.Add("\nGatunek: " + string.Join(", ", genres.EnumerateArray().Select(g => g.GetProperty("description").GetString())));
            if (data.TryGetProperty("developers", out var developers))
                lines.Add("Twórca: " + string.Join(", ", developers.EnumerateArray().Select(d => d.GetString())));
            if (data.TryGetProperty("release_date", out var release)) lines.Add("Premiera: " + release.GetProperty("date").GetString());
            text.Text = string.Join("\n", lines);
        }
        catch (Exception ex) { Log.Warning(ex, "Profil gry: {Game}", game.Name); text.Text = "Nie udało się pobrać opisu."; }
        finally { about.Children.Remove(loading); }
    }

    private async Task ShowWikiAsync(Game game, Grid hero, TextBlock text)
    {
        var english = await WikiAsync(game.Name, "en");
        var polish = await WikiAsync(game.Name, "pl");
        var description = string.IsNullOrWhiteSpace(polish?.Text) ? english?.Text : polish?.Text;
        text.Text = string.IsNullOrWhiteSpace(description) ? "Brak opisu dla tej gry." : description + "\n\nŹródło: Wikipedia";
        if (english?.Image is { } url && hero.Children.Count == 0)
            hero.Children.Add(new Image { Stretch = Stretch.Uniform, Margin = new Thickness(32), MaxHeight = 360, Source = new BitmapImage(new Uri(url)) });
    }

}
