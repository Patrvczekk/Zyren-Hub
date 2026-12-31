using System.Diagnostics;
using Microsoft.UI.Xaml.Controls;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private string? _profileGame;

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetOEMCP();

    private static async Task<string> PowerCfgAsync(params string[] args)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        // powercfg pisze w stronie kodowej konsoli, stąd polskie znaki
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        info.StandardOutputEncoding = System.Text.Encoding.GetEncoding((int)GetOEMCP());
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
            if (_page != "booster" || _boostTab != 3 || plans.Count == 0) return;
            // plany o tej samej nazwie pokazujemy raz, z pierwszeństwem dla aktywnego
            plans = plans.GroupBy(p => p.Name).Select(g => g.FirstOrDefault(p => p.Id == active) ?? g.First()).ToList();
            Row(Section("ZASILANIE"), "Plan", Segmented(plans.Select(p => p.Name).ToList(), plans.FindIndex(p => p.Id == active), async i =>
            {
                try { await PowerCfgAsync("/setactive", plans[i].Id); }
                catch (Exception ex) { Log.Error(ex, "Nie zmieniono planu"); Set("powererr", "Błąd", "Nie udało się zmienić planu."); }
            }));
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
            // plan z profilu gry, a w trybie gry domyślnie „Wysoka wydajność”
            var plan = session is null ? null : _settings.GamePlans.GetValueOrDefault(session.GameId)
                ?? (_settings.GameMode ? "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c" : null);
            if (plan is not null && await ActivePlanAsync() is { } before)
            {
                Save(_settings with { PreviousPlan = before });
                await PowerCfgAsync("/setactive", plan);
            }
        }
        catch (Exception ex) { Log.Warning(ex, "Profil gry nie zadziałał"); }
        _profileGame = session?.GameId;
    }
}
