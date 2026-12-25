using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private string? _profileGame;

    private static async Task<string> PowerCfgAsync(params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) throw new InvalidOperationException("powercfg zwrócił błąd");
        return output;
    }

    private async Task<string?> ActivePlanAsync() => PowerPlans.Parse(await PowerCfgAsync("/getactivescheme")).FirstOrDefault()?.Id;

    private async Task ShowPowerPlansAsync()
    {
        try
        {
            var plans = PowerPlans.Parse(await PowerCfgAsync("/list"));
            var active = await ActivePlanAsync();
            if (_page != "booster") return;
            var box = new ComboBox
            {
                Header = "Plan zasilania Windows (zmienia zużycie energii, nie gwarantuje więcej FPS)",
                ItemsSource = plans.Select(p => p.Name).ToList(),
                SelectedIndex = plans.FindIndex(p => p.Id == active)
            };
            box.SelectionChanged += async (_, _) =>
            {
                if (box.SelectedIndex < 0) return;
                try { await PowerCfgAsync("/setactive", plans[box.SelectedIndex].Id); }
                catch (Exception ex) { Log.Error(ex, "Nie zmieniono planu"); Set("powererr", "Błąd", "Nie udało się zmienić planu."); }
            };
            Body.Children.Add(box);

            foreach (var game in _games)
            {
                var choice = new ComboBox
                {
                    Header = $"Plan na czas gry: {game.Name}",
                    ItemsSource = plans.Select(p => p.Name).Prepend("Bez zmian").ToList(),
                    SelectedIndex = plans.FindIndex(p => p.Id == _settings.GamePlans.GetValueOrDefault(game.Id)) + 1
                };
                choice.SelectionChanged += (_, _) =>
                {
                    var map = new Dictionary<string, string>(_settings.GamePlans);
                    if (choice.SelectedIndex <= 0) map.Remove(game.Id); else map[game.Id] = plans[choice.SelectedIndex - 1].Id;
                    Save(_settings with { GamePlans = map });
                };
                Body.Children.Add(choice);
            }
        }
        catch (Exception ex) { Log.Error(ex, "Plany zasilania niedostępne"); }
    }

    private async Task ApplyGameProfileAsync(Session? session)
    {
        if (session?.GameId == _profileGame) return;
        try
        {
            // najpierw wracamy do planu sprzed poprzedniej gry (także po awarii aplikacji)
            if (_settings.PreviousPlan.Length > 0)
            {
                await PowerCfgAsync("/setactive", _settings.PreviousPlan);
                Save(_settings with { PreviousPlan = "" });
            }
            if (session is not null && _settings.GamePlans.TryGetValue(session.GameId, out var plan) && await ActivePlanAsync() is { } before)
            {
                Save(_settings with { PreviousPlan = before });
                await PowerCfgAsync("/setactive", plan);
            }
        }
        catch (Exception ex) { Log.Warning(ex, "Profil gry nie zadziałał"); }
        _profileGame = session?.GameId;
    }
}
