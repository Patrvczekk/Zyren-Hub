using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private int _settingsTab;

    private void ShowSettings()
    {
        if (!HasTabs) Body.Children.Add(Segmented(["Ogólne", "Skróty klawiszowe", "Czujniki i alerty", "Aplikacja"], _settingsTab, i => { _settingsTab = i; ClearBelowTabs(); ShowSettings(); }));
        ((FrameworkElement)Body.Children[0]).HorizontalAlignment = HorizontalAlignment.Left;
        void Add(StackPanel s, string title, bool value, Action<bool> changed) => Row(s, title, Switch(title, value, changed));

        if (_settingsTab == 0)
        {
            var start = Section("URUCHAMIANIE");
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            Add(start, "Uruchamiaj razem z Windows", run?.GetValue("ZyrenHub") is not null, on =>
            {
                using var key = Registry.CurrentUser.CreateSubKey(RunKey);
                if (on) key.SetValue("ZyrenHub", $"\"{Environment.ProcessPath}\"");
                else key.DeleteValue("ZyrenHub", false);
            });
            Add(start, "Otwieraj na ostatniej stronie", _settings.RememberPage, on => Save(_settings with { RememberPage = on }));
            Add(start, "Startuj schowana w zasobniku", _settings.StartHidden, on => Save(_settings with { StartHidden = on }));
            Add(start, "Zamknięcie okna chowa do zasobnika", _settings.MinimizeOnClose, on => Save(_settings with { MinimizeOnClose = on }));
            Add(Section("PRYWATNOŚĆ"), "Pokazuj, w co gram", _settings.ShareActivity, on => Save(_settings with { ShareActivity = on }));
            var backdrop = Section("TŁO");
            Add(backdrop, "Tło z grafiki gry", _settings.GameBackdrop, on =>
            {
                Save(_settings with { GameBackdrop = on });
                _ambient = "";
                if (on && _dockGame is not null) SetAmbient(_dockGame);
                else { AmbientA.Opacity = 0; AmbientB.Opacity = 0; }
            });
            Add(Section("WYGLĄD"), "Ruchome tło", _settings.Animations, on =>
            {
                Save(_settings with { Animations = on });
                if (on) Drift.Begin(); else Drift.Stop();
            });
        }
        else if (_settingsTab == 1) ShowHotkeys();
        else if (_settingsTab == 2)
        {
            var sensors = Section("CZUJNIKI");
            int[] seconds = [1, 2, 5];
            Row(sensors, "Częstotliwość odczytu", Segmented(["1 s", "2 s", "5 s"], Array.IndexOf(seconds, _settings.RefreshSeconds), i =>
            {
                Save(_settings with { RefreshSeconds = seconds[i] });
                _timer.Interval = TimeSpan.FromSeconds(seconds[i]);
            }));
            Add(sensors, "Temperatury w °F", _settings.Fahrenheit, on => Save(_settings with { Fahrenheit = on }));
            Add(Section("BATERIE URZĄDZEŃ"), "Widżet baterii", _settings.BatteryWidget, on => { Save(_settings with { BatteryWidget = on }); _ = UpdateBatteriesAsync(); });
            var found = Section("WYKRYTE URZĄDZENIA");
            if (_batteries.Count == 0) Row(found, "Brak urządzeń (myszy Logitech wymagają włączonego G HUB)", Label(""));
            foreach (var device in _batteries) Row(found, device.Name, Label($"{device.Percent} %"));
            Add(Section("ALERTY"), "Powiadomienia o wysokiej temperaturze", _settings.Notifications, on => Save(_settings with { Notifications = on }));
        }
        else
        {
            var version = typeof(App).Assembly.GetName().Version!;
            var app = Section("AKTUALIZACJE");
            Add(app, "Aktualizuj automatycznie przy starcie", _settings.AutoUpdate, on => Save(_settings with { AutoUpdate = on }));
            var check = new Button { Content = "Sprawdź" };
            check.Click += async (_, _) => await CheckUpdateAsync(true);
            Row(app, $"Wersja {version.ToString(3)}", check);
            var confirmed = false;
            var delete = new Button { Content = "Usuń" };
            delete.Click += (_, _) =>
            {
                if (!confirmed) { confirmed = true; delete.Content = "Na pewno? Kliknij ponownie"; }
                else if (_db is not null) { _db.DeleteHistory(); delete.IsEnabled = false; delete.Content = "Usunięto"; }
            };
            var data = Section("DANE");
            Row(data, "Historia gier i benchmarków", delete);
            if (_settings.HiddenGames.Length > 0)
            {
                var restore = new Button { Content = "Przywróć" };
                restore.Click += (_, _) => { Save(_settings with { HiddenGames = [] }); restore.IsEnabled = false; };
                Row(data, $"Gry usunięte z biblioteki ({_settings.HiddenGames.Length})", restore);
            }
        }
    }

    private int _boostTab;

    private void ShowBooster()
    {
        var tabs = Segmented(["Optymalizacja", "Autostart", "Procesy", "Zasilanie", "Tryb gry"], _boostTab, async i =>
        {
            _boostTab = i; ClearBelowTabs(); _values.Clear(); ShowBooster(); await ShowPowerPlansAsync();
        });
        tabs.HorizontalAlignment = HorizontalAlignment.Left;
        if (!HasTabs) Body.Children.Add(tabs);
        if (_boostTab == 0) ShowFpsTweaks();
        else if (_boostTab == 1) ShowStartup();
        else if (_boostTab == 2) ShowProcesses();
        else if (_boostTab == 4) ShowGameMode();
    }

    private void ShowProcesses()
    {
        // procesy o tej samej nazwie liczone razem
        var all = Process.GetProcesses();
        var top = all.GroupBy(p => p.ProcessName)
            .Select(g => (Name: g.Key, Mb: g.Sum(p => p.WorkingSet64) >> 20, Ids: g.Where(p => p.MainWindowHandle != 0).Select(p => p.Id).ToList()))
            .OrderByDescending(p => p.Mb).Take(6).ToList();
        foreach (var p in all) p.Dispose();
        var memory = Section("NAJWIĘCEJ PAMIĘCI");
        foreach (var app in top)
        {
            var side = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
            var size = Label($"{app.Mb} MB", 13, 0.6);
            size.VerticalAlignment = VerticalAlignment.Center;
            side.Children.Add(size);
            var close = new Button { Content = "Zamknij", Width = 96, Opacity = app.Ids.Count > 0 && app.Name is not ("explorer" or "ZyrenHub.App") ? 1 : 0 };
            close.IsEnabled = close.Opacity > 0;
            close.Click += (_, _) =>
            {
                foreach (var id in app.Ids)
                    try { using var process = Process.GetProcessById(id); process.CloseMainWindow(); }
                    catch (Exception ex) { Log.Warning(ex, "Nie zamknięto {Name}", app.Name); }
                close.Content = "Wysłano";
                close.IsEnabled = false;
            };
            side.Children.Add(close);
            Row(memory, app.Name, side);
        }

    }

    private void ShowStartup()
    {
        var startup = Section("PROGRAMY URUCHAMIANE Z WINDOWS");
        foreach (var (from, enabled) in new[] { (RunKey, true), (DisabledKey, false) })
        {
            using var key = Registry.CurrentUser.OpenSubKey(from);
            foreach (var name in key?.GetValueNames() ?? [])
                if (name != "ZyrenHub")
                    Row(startup, name, Switch(name, enabled, on => Move(name, on ? DisabledKey : RunKey, on ? RunKey : DisabledKey)));
        }
    }

}
