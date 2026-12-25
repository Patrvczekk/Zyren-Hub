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
        var add = new Button { Content = "Dodaj grę (.exe)" };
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
                if (_page == "library") { Body.Children.Clear(); _values.Clear(); ShowLibrary(); }
            }
            catch (Exception ex) { Log.Error(ex, "Nie dodano gry"); }
        };
        Body.Children.Add(add);
        var totals = _db.Totals();
        foreach (var g in _games.OrderByDescending(g => _settings.Favorites.Contains(g.Id)))
        {
            Set(g.Id, g.Name, $"{g.Source} · {(totals.TryGetValue(g.Id, out var t) ? Time(t.Total) : "jeszcze nie grano")}");
            AddCover(g);
            AddGameButtons(g);
        }
    }

    private static string CoverDir => Path.Combine(App.DataDir, "covers");

    private void AddCover(Game game)
    {
        var card = (StackPanel)_values[game.Id].Parent;
        try
        {
            var steam = (Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string)?.Replace('/', '\\');
            if (Covers.Find(game.Id, CoverDir, steam) is { } file)
                card.Children.Add(new Image
                {
                    Width = 120, Height = 180, HorizontalAlignment = HorizontalAlignment.Left,
                    Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill,
                    Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(file))
                    { CreateOptions = Microsoft.UI.Xaml.Media.Imaging.BitmapCreateOptions.IgnoreImageCache, DecodePixelWidth = 240 }
                });
        }
        catch (Exception ex) { Log.Warning(ex, "Okładka: {Game}", game.Name); }

        var pick = new Button { Content = "Ustaw okładkę" };
        pick.Click += async (_, _) =>
        {
            try
            {
                var picker = new FileOpenPicker(AppWindow.Id);
                foreach (var type in new[] { ".jpg", ".jpeg", ".png" }) picker.FileTypeFilter.Add(type);
                var chosen = await picker.PickSingleFileAsync();
                if (chosen is null) return;
                Covers.Set(game.Id, CoverDir, chosen.Path);
                if (_page == "library") { Body.Children.Clear(); _values.Clear(); ShowLibrary(); }
            }
            catch (Exception ex) { Log.Error(ex, "Nie ustawiono okładki"); Set("covererr", "Błąd", "Nie udało się ustawić okładki."); }
        };
        card.Children.Add(pick);
    }

    private void AddGameButtons(Game game)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (Launch.Target(game) is { } target)
        {
            var play = new Button { Content = "Uruchom" };
            play.Click += (_, _) =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target)
                    { UseShellExecute = true, Arguments = File.Exists(target) ? _settings.LaunchArgs.GetValueOrDefault(game.Id, "") : "", WorkingDirectory = File.Exists(target) ? Path.GetDirectoryName(target)! : "" });
                }
                catch (Exception ex) { Log.Error(ex, "Nie uruchomiono {Game}", game.Name); Set("launcherr", "Błąd", $"Nie udało się uruchomić: {game.Name}"); }
            };
            row.Children.Add(play);
        }
        var favorite = new Button { Content = _settings.Favorites.Contains(game.Id) ? "Usuń z ulubionych" : "Dodaj do ulubionych" };
        favorite.Click += (_, _) =>
        {
            var list = _settings.Favorites.Contains(game.Id)
                ? _settings.Favorites.Where(f => f != game.Id)
                : _settings.Favorites.Append(game.Id);
            Save(_settings with { Favorites = list.ToArray() });
            Body.Children.Clear(); _values.Clear(); ShowLibrary();
        };
        row.Children.Add(favorite);
        var card = (StackPanel)_values[game.Id].Parent;
        card.Children.Add(row);

        var folder = File.Exists(game.Path) ? Path.GetDirectoryName(game.Path)! : game.Path;
        var open = new Button { Content = "Otwórz folder" };
        open.Click += (_, _) =>
        {
            if (Directory.Exists(folder))
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true });
        };
        row.Children.Add(open);

        if (game.Source is "Ręcznie" or "FiveM")
        {
            var args = new TextBox { Header = "Argumenty uruchamiania", Text = _settings.LaunchArgs.GetValueOrDefault(game.Id, "") };
            args.LostFocus += (_, _) => Save(_settings with
            {
                LaunchArgs = new Dictionary<string, string>(_settings.LaunchArgs) { [game.Id] = args.Text }
            });
            card.Children.Add(args);
        }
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
