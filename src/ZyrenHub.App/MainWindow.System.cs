using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string GameBarKey = @"Software\Microsoft\GameBar";
    private readonly DiscordPresence _discord = new();
    private string? _presence;

    private void Save(AppSettings settings)
    {
        _settings = settings;
        try { _store.Save(settings); }
        catch (Exception ex) { Log.Warning(ex, "Nie zapisano ustawień"); }
    }

    private void Toggle(string title, bool value, Action<bool> changed)
    {
        var toggle = new ToggleSwitch { Header = title, IsOn = value, OnContent = "Włączone", OffContent = "Wyłączone" };
        toggle.Toggled += (_, _) =>
        {
            try { changed(toggle.IsOn); }
            catch (Exception ex) { Log.Error(ex, "Nie zmieniono: {Title}", title); Set("err", "Błąd", "Nie udało się zapisać zmiany."); }
        };
        Body.Children.Add(toggle);
    }

    private void ShowSettings()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        Toggle("Uruchamiaj razem z Windows", run?.GetValue("ZyrenHub") is not null, on =>
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) key.SetValue("ZyrenHub", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("ZyrenHub", false);
        });
        Toggle("Zamknięcie okna chowa aplikację do zasobnika", _settings.MinimizeOnClose, on => Save(_settings with { MinimizeOnClose = on }));

        Toggle("Temperatury w °F (Pulpit)", _settings.Fahrenheit, on => Save(_settings with { Fahrenheit = on }));

        Toggle("Jasny motyw (po ponownym uruchomieniu)", _settings.LightTheme, on => Save(_settings with { LightTheme = on }));
        Toggle("Powiadomienia o wysokiej temperaturze", _settings.Notifications, on => Save(_settings with { Notifications = on }));
        Set("hotkey", "Skrót klawiszowy", "Ctrl+Shift+O włącza i wyłącza nakładkę.");

        var refresh = new Slider { Header = "Odświeżanie czujników (sekundy)", Minimum = 1, Maximum = 10, Value = _settings.RefreshSeconds };
        refresh.ValueChanged += (_, e) =>
        {
            Save(_settings with { RefreshSeconds = (int)e.NewValue });
            _timer.Interval = TimeSpan.FromSeconds((int)e.NewValue);
        };
        Body.Children.Add(refresh);

        var accent = new ComboBox
        {
            Header = "Kolor akcentu (zadziała po ponownym uruchomieniu)",
            ItemsSource = Personalization.Accents.Select(a => a.Name).ToList(),
            SelectedItem = Personalization.Find(_settings.Accent).Name
        };
        accent.SelectionChanged += (_, _) =>
        {
            if (accent.SelectedItem is string name) Save(_settings with { Accent = name });
        };
        Body.Children.Add(accent);

        foreach (var (key, title) in new[] { ("cpu", "Procesor"), ("gpu", "Karta graficzna"), ("ram", "RAM"), ("vram", "VRAM") })
            Toggle($"Kafelek na Pulpicie: {title}", !_settings.HiddenTiles.Contains(key), on => Save(_settings with
            {
                HiddenTiles = on ? _settings.HiddenTiles.Where(t => t != key).ToArray() : _settings.HiddenTiles.Append(key).ToArray()
            }));

        var version = typeof(App).Assembly.GetName().Version!;
        var repo = new TextBox { Header = $"Wersja {version.ToString(3)}. Publiczne repozytorium z wydaniami (użytkownik/nazwa)", Text = _settings.UpdateRepo };
        Body.Children.Add(repo);
        AddButton("Sprawdź aktualizacje", async () =>
        {
            var name = repo.Text.Trim();
            if (!Updates.ValidRepo(name)) { Set("upd", "Aktualizacje", "Wpisz repozytorium w formie użytkownik/nazwa."); return; }
            Save(_settings with { UpdateRepo = name });
            var tag = await Updates.LatestAsync(name);
            var newer = tag is not null && Updates.IsNewer(tag, new Version(version.ToString(3)));
            Set("upd", "Aktualizacje", tag is null ? "Brak publicznych wydań."
                : newer ? $"Jest nowsza wersja: {tag}\nhttps://github.com/{name}/releases/latest" : "Masz najnowszą wersję.");
        });

        var confirmed = false;
        Button delete = null!;
        delete = AddButton("Usuń historię gier i benchmarków", () =>
        {
            if (!confirmed) { confirmed = true; delete.Content = "Kliknij ponownie, aby usunąć na stałe"; }
            else if (_db is not null)
            {
                _db.DeleteHistory();
                delete.IsEnabled = false;
                Set("deleted", "Dane", "Historia usunięta. Trwająca sesja gry pozostanie.");
            }
            return Task.CompletedTask;
        });
    }

    private void ShowBooster()
    {
        using var bar = Registry.CurrentUser.OpenSubKey(GameBarKey);
        Toggle("Tryb gry Windows", bar?.GetValue("AutoGameModeEnabled") is not 0, on =>
        {
            using var key = Registry.CurrentUser.CreateSubKey(GameBarKey);
            key.SetValue("AutoGameModeEnabled", on ? 1 : 0, RegistryValueKind.DWord);
        });
        var top = Process.GetProcesses().Select(p => { using (p) return (p.ProcessName, Mb: p.WorkingSet64 >> 20); })
            .OrderByDescending(p => p.Mb).Take(8);
        Set("ramtop", "Najwięcej pamięci używają", string.Join("\n", top.Select(p => $"{p.ProcessName}: {p.Mb} MB")));
        ShowAutostart();
        ShowClosableApps();
    }

    private DateTime _lastCheck, _lastNotice;

    private async Task CheckTemperaturesAsync()
    {
        var now = DateTime.UtcNow;
        if (!_settings.Notifications || now - _lastCheck < TimeSpan.FromSeconds(30) || now - _lastNotice < TimeSpan.FromMinutes(10)) return;
        _lastCheck = now;
        var sensors = await Task.Run(_monitor.Read);
        var hot = Diagnostics.Check(Snapshot.From(sensors)).FirstOrDefault(f => f.Severity == "Ostrzeżenie");
        if (hot is null) return;
        _lastNotice = now;
        _tray?.Notify(hot.Title, hot.Evidence);
    }

    // prosi program o zamknięcie, tak jak krzyżyk w oknie; niczego nie zabija
    private void ShowClosableApps()
    {
        var apps = new List<(int Id, string Name)>();
        foreach (var p in Process.GetProcesses())
            using (p)
                if (p.MainWindowHandle != 0 && p.Id != Environment.ProcessId && p.ProcessName != "explorer")
                    apps.Add((p.Id, p.ProcessName));
        foreach (var (id, name) in apps.OrderBy(a => a.Name))
        {
            var confirmed = false;
            Button button = null!;
            button = AddButton($"Zamknij: {name}", () =>
            {
                if (!confirmed) { confirmed = true; button.Content = $"Potwierdź zamknięcie: {name}"; return Task.CompletedTask; }
                using var process = Process.GetProcessById(id);
                button.IsEnabled = !process.CloseMainWindow();
                return Task.CompletedTask;
            });
        }
    }

    private const string DisabledKey = @"Software\ZyrenHub\DisabledRun";

    // wyłączony wpis trafia do kopii, więc można go przywrócić
    private void ShowAutostart()
    {
        foreach (var (from, to, enabled) in new[] { (RunKey, DisabledKey, true), (DisabledKey, RunKey, false) })
        {
            using var key = Registry.CurrentUser.OpenSubKey(from);
            foreach (var name in key?.GetValueNames() ?? [])
            {
                if (name == "ZyrenHub") continue;
                Toggle($"Autostart: {name}", enabled, _ =>
                {
                    Move(name, from, to);
                    Body.Children.Clear(); _values.Clear(); ShowBooster();
                });
            }
        }
    }

    private static void Move(string name, string from, string to)
    {
        using var source = Registry.CurrentUser.CreateSubKey(from);
        using var target = Registry.CurrentUser.CreateSubKey(to);
        var value = source.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is null) return;
        target.SetValue(name, value, source.GetValueKind(name));
        source.DeleteValue(name);
    }

    private static IEnumerable<string> InstalledPrograms()
    {
        const string path = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64),
                     (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var list = root.OpenSubKey(path);
            foreach (var id in list?.GetSubKeyNames() ?? [])
            {
                using var key = list!.OpenSubKey(id);
                if (key?.GetValue("DisplayName") is string name && key.GetValue("SystemComponent") is not 1) names.Add(name);
            }
        }
        return names;
    }

    private void ShowDiscord()
    {
        var box = new TextBox { Header = "Application ID z Discord Developer Portal", Text = _settings.DiscordAppId };
        var save = new Button { Content = "Zapisz" };
        save.Click += (_, _) =>
        {
            var id = box.Text.Trim();
            if (id.Length > 0 && !id.All(char.IsAsciiDigit)) { Set("dc", "Discord", "ID składa się z samych cyfr."); return; }
            Save(_settings with { DiscordAppId = id });
            _presence = null;
            Set("dc", "Discord", id.Length == 0 ? "Status w Discordzie jest wyłączony." : "Zapisano. Status pojawi się po wykryciu gry.");
        };
        Body.Children.Add(box);
        Body.Children.Add(save);
    }

    private async Task UpdatePresenceAsync(Session? session)
    {
        if (_settings.DiscordAppId.Length == 0 || session?.Id == _presence) return;
        var name = session is null ? null : _games.FirstOrDefault(g => g.Id == session.GameId)?.Name;
        try
        {
            await _discord.SetAsync(_settings.DiscordAppId, name, session?.Start ?? DateTime.UtcNow);
            _presence = session?.Id;
        }
        catch (Exception ex) { Log.Debug(ex, "Discord niedostępny"); }
    }
}
