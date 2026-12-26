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
