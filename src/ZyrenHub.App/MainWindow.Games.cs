using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Serilog;
using ZyrenHub.Core;
using ZyrenHub.Data;
using ZyrenHub.Games;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private readonly SessionTracker _tracker = new();
    private readonly DispatcherTimer _tracking = new() { Interval = TimeSpan.FromSeconds(5) };
    private GameDb? _db;
    private List<Game> _games = [];
    private bool _scanning;

    private async void StartTracking()
    {
        try
        {
            _db = await Task.Run(() =>
            {
                var db = new GameDb(Path.Combine(App.DataDir, "hub.db"));
                foreach (var g in GameScanner.Installed()) db.Save(g);
                return db;
            });
            _games = _db.Games();
        }
        catch (Exception ex) { Log.Error(ex, "Nie uruchomiono biblioteki gier"); return; }

        _tracking.Tick += async (_, _) =>
        {
            if (_scanning) return;
            _scanning = true;
            try
            {
                var games = _games.ToList();
                var open = await Task.Run(() =>
                {
                    var list = _tracker.Update(GameScanner.Running(games), DateTime.UtcNow);
                    foreach (var s in list) _db.Save(s);
                    return list;
                });
                await CheckTemperaturesAsync();
                await ApplyGameProfileAsync(open.OrderByDescending(s => s.Start).FirstOrDefault());
                await UpdatePresenceAsync(open.OrderByDescending(s => s.Start).FirstOrDefault());
            }
            catch (Exception ex) { Log.Error(ex, "Błąd śledzenia sesji"); }
            finally { _scanning = false; }
        };
        _tracking.Start();
        if (_page == "library") { Body.Children.Clear(); _values.Clear(); ShowLibrary(); }
    }

    private void ShowLibrary()
    {
        if (_db is null) { Set("lib", "Biblioteka", "Biblioteka nie jest jeszcze gotowa. Jeśli tak zostanie, sprawdź log."); return; }
        var add = new Button { Content = "+ Dodaj grę" };
        add.Click += async (_, _) =>
        {
            try
            {
                var picker = new FileOpenPicker(AppWindow.Id);
                picker.FileTypeFilter.Add(".exe");
                var file = await picker.PickSingleFileAsync();
                if (file is null) return;
                _db.Save(new Game("manual:" + file.Path.ToLowerInvariant(), Path.GetFileNameWithoutExtension(file.Path), "Ręcznie", file.Path));
                _games = _db.Games();
                ReloadLibrary();
            }
            catch (Exception ex) { Log.Error(ex, "Nie dodano gry"); }
        };
        Body.Children.Add(add);
        var totals = _db.Totals();
        var wall = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, ItemWidth = 204, ItemHeight = 372 };
        foreach (var g in _games.Where(g => !_settings.HiddenGames.Contains(g.Id)).OrderByDescending(g => _settings.Favorites.Contains(g.Id)).ThenBy(g => g.Name))
            wall.Children.Add(GameTile(g, totals.TryGetValue(g.Id, out var t) ? Time(t.Total) : "jeszcze nie grano"));
        Body.Children.Add(wall);
        if (_settings.HiddenGames.Length > 0)
        {
            var restore = new Button { Content = $"Przywróć usunięte ({_settings.HiddenGames.Length})" };
            restore.Click += (_, _) => { Save(_settings with { HiddenGames = [] }); ReloadLibrary(); };
            Body.Children.Add(restore);
        }
    }

    // przez Eksploratora, żeby gra nie dostała uprawnień administratora
    private static void OpenAsUser(string target)
    {
        if (!File.Exists(target) && target.Contains("://"))
        {
            var link = Path.Combine(App.DataDir, "launch.url");
            File.WriteAllText(link, $"[InternetShortcut]\r\nURL={target}\r\n");
            target = link;
        }
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        System.Diagnostics.Process.Start(explorer, $"\"{target}\"");
    }

    private void ReloadLibrary()
    {
        if (_page != "library") return;
        Body.Children.Clear(); _values.Clear(); ShowLibrary();
    }

    private static string CoverDir => Path.Combine(App.DataDir, "covers");

    private StackPanel GameTile(Game game, string time)
    {
        var tile = new StackPanel { Width = 180, Spacing = 6 };
        var cover = Art(game, 180, 270);
        cover.Tapped += (_, _) => ShowGame(game);
        tile.Children.Add(Hover(game, cover));
        tile.Children.Add(new TextBlock { Text = game.Name, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 15 });
        tile.Children.Add(new TextBlock { Text = time, FontSize = 12, Opacity = 0.55 });

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (Launch.Target(game) is { } target)
        {
            var play = new Button { Content = "▶ Graj", Style = (Style)Application.Current.Resources["AccentButtonStyle"], CornerRadius = new CornerRadius(16) };
            play.Click += (_, _) =>
            {
                try
                {
                    OpenAsUser(target);
                }
                catch (Exception ex) { Log.Error(ex, "Nie uruchomiono {Game}", game.Name); Set("launcherr", "Błąd", $"Nie udało się uruchomić: {game.Name}"); }
            };
            row.Children.Add(play);
        }

        var menu = new MenuFlyout();
        void Item(string text, Action run)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
        }
        Item(_settings.Favorites.Contains(game.Id) ? "Usuń z ulubionych" : "Dodaj do ulubionych", () =>
        {
            Save(_settings with { Favorites = (_settings.Favorites.Contains(game.Id)
                ? _settings.Favorites.Where(f => f != game.Id) : _settings.Favorites.Append(game.Id)).ToArray() });
            ReloadLibrary();
        });
        var folder = File.Exists(game.Path) ? Path.GetDirectoryName(game.Path)! : game.Path;
        Item("Otwórz folder", () =>
        {
            if (Directory.Exists(folder))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
        });
        // plik gry zostaje na dysku; wpis znika z biblioteki także po ponownym skanowaniu
        Item("Usuń z biblioteki", () =>
        {
            Save(_settings with { HiddenGames = _settings.HiddenGames.Append(game.Id).ToArray() });
            ReloadLibrary();
        });
        row.Children.Add(new Button { Content = "⋯", Flyout = menu });
        tile.Children.Add(row);
        Lift(tile, 0, -6);
        return tile;
    }

    private string GameSummary()
    {
        if (_db is null) return "Wczytuję…";
        var totals = _db.Totals();
        if (totals.Count == 0) return "Brak zapisanych sesji.";
        var recent = totals.OrderByDescending(t => t.Value.Last).Take(3)
            .Select(t => _games.FirstOrDefault(g => g.Id == t.Key)?.Name ?? t.Key);
        return $"Łącznie: {Time(new TimeSpan(totals.Values.Sum(v => v.Total.Ticks)))}\nOstatnio: {string.Join(", ", recent)}";
    }

    private static string Time(TimeSpan t) => $"{(int)t.TotalHours} h {t.Minutes} min";
}
