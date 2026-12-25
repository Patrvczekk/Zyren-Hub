using Microsoft.UI.Xaml.Controls;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private async Task<bool> ShowExtraAsync(string id)
    {
        try
        {
            switch (id)
            {
                case "statistics": ShowStats(); ShowPeriods(); ShowTopGames(); ShowActivityChart(); AddExport("sesje", () => Csv.Sessions(_db!.Sessions(), id => _games.FirstOrDefault(g => g.Id == id)?.Name ?? id)); ShowSessionEditor(); return true;
                case "benchmark": ShowBenchmark(); return true;
                case "tools":
                    Set("os", "System", $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription}\nKomputer: {Environment.MachineName}\nWątki: {Environment.ProcessorCount}");
                    AddDiskAnalyzer();
                    Set("net", "Sieć", "Sprawdzam…");
                    var report = await NetworkTools.ReportAsync();
                    if (_page != id) return true;
                    Set("net", "Sieć", report);
                    var programs = await Task.Run(() => string.Join("\n", InstalledPrograms()));
                    if (_page == id) Set("programs", "Zainstalowane programy", programs);
                    return true;
                case "diagnostics":
                    Set("diag", "Diagnostyka", "Sprawdzam…");
                    var sensors = await Task.Run(_monitor.Read);
                    if (_page != id) return true;
                    var found = Diagnostics.Check(Snapshot.From(sensors));
                    Set("diag", "Diagnostyka", found.Count == 0
                        ? "Dostępne odczyty nie przekraczają progów. To nie wyklucza innych problemów."
                        : $"Do sprawdzenia: {found.Count}");
                    for (var i = 0; i < found.Count; i++)
                        Set($"f{i}", $"{found[i].Severity}: {found[i].Title}", $"{found[i].Evidence}\n{found[i].Advice}");
                    AddButton("Sprawdź throttling (15 s, najlepiej pod obciążeniem)", async () =>
                    {
                        Set("thr", "Throttling", "Zbieram próbki…");
                        var samples = new List<ClockSample>();
                        for (var i = 0; i < 15 && _page == "diagnostics"; i++)
                        {
                            if (Throttling.From(await Task.Run(_monitor.Read)) is { } sample) samples.Add(sample);
                            await Task.Delay(1000);
                        }
                        if (_page != "diagnostics") return;
                        var result = Throttling.Check(samples);
                        Set("thr", "Throttling", samples.Count < 5 ? "Za mało odczytów z czujników."
                            : result is null ? "Nie zauważono objawów w tej próbce." : $"{result.Title}\n{result.Evidence}\n{result.Advice}");
                    });
                    var network = await NetworkCheck.RunAsync();
                    var devices = await Task.Run(ZyrenHub.Hardware.SystemInfo.DeviceProblems);
                    if (_page != id) return true;
                    Set("netcheck", "Sieć", network is null ? "Ping bez zastrzeżeń." : $"{network.Title}\n{network.Evidence}\n{network.Advice}");
                    Set("devices", "Urządzenia zgłaszające problem", devices);
                    return true;
                case "booster": ShowBooster(); await ShowPowerPlansAsync(); return true;
                case "settings": ShowSettings(); return true;
                case "discord": ShowDiscord(); return true;
                case "performance": ShowPerformance(); return true;
                case "overlay": ShowOverlayPage(); return true;
                default: return false;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Błąd modułu {Module}", id);
            if (_page == id) Set("error", "Błąd", "Nie udało się wczytać modułu. Szczegóły są w logu.");
            return true;
        }
    }

    private void AddDiskAnalyzer()
    {
        AddButton("Analizuj miejsce w folderze użytkownika", async () =>
        {
            Set("du", "Największe foldery", "Liczę, to może potrwać…");
            var sizes = await Task.Run(() => Usage.FolderSizes(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
            if (_page == "tools")
                Set("du", "Największe foldery", string.Join("\n", sizes.Take(10).Select(f => $"{f.Name}: {f.Bytes / 1073741824.0:0.0} GB")));
        });
    }

    private void ShowStats()
    {
        if (_db is null) { Set("s", "Statystyki", "Baza nie jest jeszcze gotowa. Otwórz ekran ponownie."); return; }
        var s = Stats.From(_db.Sessions(), DateTime.Now);
        Set("s", "Ogółem", $"Sesje: {s.Count}\nŁącznie: {Time(s.Total)}\nŚrednia: {Time(s.Average)}\nNajdłuższa: {Time(s.Longest)}");
        Set("d", "Ostatnie 7 dni", string.Join("\n", s.Days.Select(d => $"{d.Day:dd.MM}: {Time(d.Time)}")));
    }

    private void ShowBenchmark()
    {
        var run = new Button { Content = "Uruchom test (ok. 10 s)" };
        Body.Children.Add(run);
        AddExport("benchmarki", () => Csv.Benchmarks(_db!.Benchmarks()));
        AddButton("Test karty graficznej (ok. 5 s)", async () =>
        {
            Set("gpub", "Karta graficzna", "Testuję…");
            var (device, score) = await Task.Run(() => ZyrenHub.Hardware.GpuBenchmark.Run(TimeSpan.FromSeconds(5)));
            if (_page == "benchmark") Set("gpub", "Karta graficzna", $"{device}\n{score:0} mln iteracji/s\nWynik nie jest zapisywany w historii.");
        });
        ShowBenchmarkHistory();
        run.Click += async (_, _) =>
        {
            run.IsEnabled = false;
            try
            {
                var three = TimeSpan.FromSeconds(3);
                var result = await Task.Run(() => new BenchmarkResult(DateTime.UtcNow,
                    Benchmarks.CpuMbPerSecond(three), Benchmarks.MemoryGbPerSecond(three),
                    Benchmarks.DiskWriteMbPerSecond(App.DataDir, 256), Environment.ProcessorCount));
                _db?.Save(result);
                if (_page == "benchmark") { Body.Children.Clear(); _values.Clear(); ShowBenchmark(); Set("b", "Wynik", Describe(result)); }
            }
            catch (Exception ex) { Log.Error(ex, "Błąd testu"); if (_page == "benchmark") Set("b", "Wynik", "Test się nie udał."); }
            finally { run.IsEnabled = true; }
        };
    }
}
