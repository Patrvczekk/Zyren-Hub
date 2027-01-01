using System.Diagnostics;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

// tryb gry: nic nie zamyka; gra dostaje pierwszeństwo, a wybrane programy schodzą na dalszy plan
public sealed partial class MainWindow
{
    // Medal i Voicemod celowo pominięte: nagrywanie i głos muszą działać bez przycięć
    private static readonly (string Process, string Name)[] Calmable =
    [
        ("chrome", "Google Chrome"), ("msedge", "Microsoft Edge"), ("spotify", "Spotify"), ("steamwebhelper", "Okno Steama"), ("Discord", "Discord")
    ];
    private readonly Dictionary<int, ProcessPriorityClass> _before = new();
    private string? _boosted;

    private void ShowGameMode()
    {
        var main = Section("TRYB GRY");
        Row(main, "Włączaj przy starcie gry", Switch("Włączaj przy starcie gry", _settings.GameMode, on => Save(_settings with { GameMode = on })));
        var apps = Section("NA DALSZY PLAN PODCZAS GRY (nic nie jest zamykane)");
        foreach (var (process, name) in Calmable)
            Row(apps, name, Switch(name, _settings.BoostCalm.Contains(process), on => Save(_settings with
            {
                BoostCalm = on ? [.. _settings.BoostCalm, process] : _settings.BoostCalm.Where(p => p != process).ToArray()
            })));
    }

    private async Task ApplyGameModeAsync(Session? session, List<Game> games)
    {
        if (session?.GameId == _boosted) return;
        _boosted = session?.GameId;
        try
        {
            await Task.Run(Restore);
            if (_settings.GameMode && session is not null && games.FirstOrDefault(g => g.Id == session.GameId) is { } game)
                await Task.Run(() => Prioritize(game, _settings.BoostCalm));
        }
        catch (Exception ex) { Log.Warning(ex, "Tryb gry"); }
    }

    private void Prioritize(Game game, string[] calm)
    {
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                try
                {
                    ProcessPriorityClass target;
                    if (calm.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase)) target = ProcessPriorityClass.BelowNormal;
                    else if (process.MainModule?.FileName is { } path && game.Owns(path)) target = ProcessPriorityClass.High;
                    else continue;
                    var old = process.PriorityClass;
                    process.PriorityClass = target;
                    _before[process.Id] = old;
                }
                // procesy chronione (np. przez anti-cheat) zostawiamy w spokoju
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            }
    }

    private void Restore()
    {
        foreach (var (id, priority) in _before)
            try { using var process = Process.GetProcessById(id); process.PriorityClass = priority; }
            catch (Exception ex) when (ex is ArgumentException or System.ComponentModel.Win32Exception or InvalidOperationException) { }
        _before.Clear();
    }
}
