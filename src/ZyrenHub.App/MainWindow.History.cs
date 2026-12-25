using Microsoft.UI.Xaml.Controls;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private static string Describe(BenchmarkResult b) =>
        $"CPU (SHA-256): {b.Cpu:0} MB/s, wątki: {b.Threads}\nRAM (kopiowanie): {b.Ram:0.0} GB/s\nZapis na dysku: {b.Disk:0} MB/s";

    private void ShowBenchmarkHistory()
    {
        if (_db is null) return;
        var list = _db.Benchmarks();
        for (var i = 0; i < list.Count; i++)
        {
            var b = list[i];
            var change = i + 1 < list.Count ? "\n" + Compare.Text(b, list[i + 1]) : "";
            Set($"h{b.Time.Ticks}", b.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm"), Describe(b) + change);
        }
    }

    private void ShowPeriods()
    {
        if (_db is null) return;
        var (week, month) = Usage.Periods(_db.Sessions(), DateTime.Now);
        Set("periods", "Okresy", $"Ten tydzień: {Time(week)}\nTen miesiąc: {Time(month)}");
    }

    private void ShowTopGames()
    {
        if (_db is null) return;
        var top = _db.Sessions().GroupBy(s => s.GameId).OrderByDescending(g => g.Count()).Take(5)
            .Select(g => $"{_games.FirstOrDefault(x => x.Id == g.Key)?.Name ?? g.Key}: {g.Count()} sesji");
        Set("top", "Najczęściej uruchamiane", string.Join("\n", top));
    }

    private void AddExport(string name, Func<IEnumerable<string>> lines)
    {
        if (_db is null) return;
        AddButton($"Eksportuj {name} (CSV)", async () =>
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"ZyrenHub-{name}-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            await File.WriteAllLinesAsync(path, lines(), System.Text.Encoding.UTF8);
            Set("export", "Zapisano", path);
        });
    }

    private void ShowSessionEditor()
    {
        if (_db is null) return;
        foreach (var session in _db.Sessions().Where(s => SessionEdit.Allowed(s, DateTime.UtcNow)).OrderByDescending(s => s.Start).Take(10))
        {
            var name = _games.FirstOrDefault(g => g.Id == session.GameId)?.Name ?? session.GameId;
            Set(session.Id, name, $"{session.Start.ToLocalTime():dd.MM HH:mm}, {Time(session.End - session.Start)}");
            var minutes = new NumberBox { Header = "Minuty", Minimum = 1, Maximum = 1440, Value = Math.Round((session.End - session.Start).TotalMinutes) };
            var save = new Button { Content = "Zapisz czas" };
            var delete = new Button { Content = "Usuń sesję" };
            save.Click += (_, _) => Change(() =>
            {
                if (SessionEdit.WithMinutes(session, minutes.Value, DateTime.UtcNow) is { } fixedSession) _db.Save(fixedSession);
            });
            // usunięcie wymaga drugiego kliknięcia
            var confirmed = false;
            delete.Click += (_, _) =>
            {
                if (!confirmed) { confirmed = true; delete.Content = "Kliknij ponownie, aby usunąć"; return; }
                Change(() => _db.Delete(session));
            };
            var card = (StackPanel)_values[session.Id].Parent;
            card.Children.Add(minutes);
            card.Children.Add(save);
            card.Children.Add(delete);
        }
    }

    private void Change(Action change)
    {
        try
        {
            change();
            Body.Children.Clear(); _values.Clear();
            ShowStats();
            ShowPeriods();
            ShowTopGames();
            ShowActivityChart();
            AddExport("sesje", () => Csv.Sessions(_db!.Sessions(), id => _games.FirstOrDefault(g => g.Id == id)?.Name ?? id));
            ShowSessionEditor();
        }
        catch (Exception ex) { Log.Error(ex, "Nie zmieniono sesji"); Set("editerr", "Błąd", "Nie udało się zapisać zmiany."); }
    }
}
