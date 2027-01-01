using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

// tryb gry: zamyka wybrane programy, podnosi priorytet gry i po wyjściu przywraca programy
public sealed partial class MainWindow
{
    private static readonly (string Process, string Name)[] Closable =
    [
        ("chrome", "Google Chrome"), ("msedge", "Microsoft Edge"), ("firefox", "Firefox"), ("opera", "Opera"), ("brave", "Brave"),
        ("Discord", "Discord"), ("Spotify", "Spotify"), ("ms-teams", "Teams"), ("OneDrive", "OneDrive")
    ];
    private readonly List<string> _closed = new();
    private string? _boosted;

    private void ShowGameMode()
    {
        var main = Section("TRYB GRY");
        Row(main, "Włączaj sam przy starcie gry", Switch("Włączaj sam przy starcie gry", _settings.GameMode, on => Save(_settings with { GameMode = on })));
        var apps = Section("ZAMYKAJ NA CZAS GRY (niezapisane rzeczy przepadną)");
        foreach (var (process, name) in Closable)
            Row(apps, name, Switch(name, _settings.BoostClose.Contains(process), on => Save(_settings with
            {
                BoostClose = on ? [.. _settings.BoostClose, process] : _settings.BoostClose.Where(p => p != process).ToArray()
            })));
    }

    private async Task ApplyGameModeAsync(Session? session, List<Game> games)
    {
        if (session?.GameId == _boosted) return;
        try
        {
            if (session is null)
            {
                // przez Eksploratora, więc programy wracają bez uprawnień administratora
                foreach (var path in _closed) OpenAsUser(path);
                _closed.Clear();
            }
            else if (_settings.GameMode && games.FirstOrDefault(g => g.Id == session.GameId) is { } game)
            {
                var freed = await Task.Run(() => BoostGame(game, _settings.BoostClose));
                if (freed > 0) _tray?.Notify("Tryb gry", $"Zamknięte programy zajmowały około {freed >> 20} MB RAM");
            }
        }
        catch (Exception ex) { Log.Warning(ex, "Tryb gry"); }
        _boosted = session?.GameId;
    }

    private long BoostGame(Game game, string[] close)
    {
        long freed = 0;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    var wanted = close.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase);
                    var path = process.MainModule?.FileName;
                    if (path is null) continue;
                    if (game.Owns(path)) process.PriorityClass = ProcessPriorityClass.AboveNormal;
                    else if (wanted)
                    {
                        var size = process.WorkingSet64;
                        process.Kill();
                        freed += size;
                        if (!_closed.Contains(path)) _closed.Add(path);
                    }
                }
                // procesy chronione (np. przez anti-cheat) zostawiamy w spokoju
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            }
        }
        return freed;
    }
}
