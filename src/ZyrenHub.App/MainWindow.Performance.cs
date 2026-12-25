using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Serilog;
using ZyrenHub.Games;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private readonly PresentMonRunner _presentMon = new();
    private DispatcherTimer? _fpsTimer;
    private DispatcherTimer _fps => _fpsTimer ??= CreateFpsTimer();

    private DispatcherTimer CreateFpsTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => ShowFps();
        return timer;
    }

    private Button AddButton(string text, Func<Task> run)
    {
        var button = new Button { Content = text };
        button.Click += async (_, _) =>
        {
            try { await run(); }
            catch (Exception ex) { Log.Error(ex, "Akcja: {Text}", text); Set("fpserr", "Błąd", ex.Message); }
        };
        // kolejne przyciski układamy w jednym rzędzie (do czterech)
        if (Body.Children.LastOrDefault() is not StackPanel { Tag: "row" } row || row.Children.Count == 4)
        {
            row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Tag = "row" };
            Body.Children.Add(row);
        }
        row.Children.Add(button);
        return button;
    }

    private void ShowPerformance()
    {
        AddButton("Wskaż PresentMon (.exe)", async () =>
        {
            var picker = new FileOpenPicker(AppWindow.Id);
            picker.FileTypeFilter.Add(".exe");
            var file = await picker.PickSingleFileAsync();
            if (file is not null) Save(_settings with { PresentMonPath = file.Path });
        });
        var name = new TextBox { Header = "Proces gry z Menedżera zadań, np. gra.exe" };
        Body.Children.Add(name);
        AddButton("Start pomiaru", () =>
        {
            if (!File.Exists(_settings.PresentMonPath) || name.Text.Trim().Length == 0)
                Set("fps", "Pomiar", "Najpierw wskaż PresentMon i wpisz nazwę procesu.");
            else { _presentMon.Start(_settings.PresentMonPath, name.Text.Trim()); _fps.Start(); ShowFps(); }
            return Task.CompletedTask;
        });
        AddButton("Stop", () => { _presentMon.Dispose(); _fps.Stop(); return Task.CompletedTask; });
        AddButton("Eksportuj CSV", async () =>
        {
            var frames = _presentMon.Buffer.Frames();
            if (frames.Length == 0) { Set("fpsfile", "Eksport", "Brak danych do zapisania."); return; }
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"ZyrenHub-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            await File.WriteAllLinesAsync(path, frames.Select(f => f.ToString(CultureInfo.InvariantCulture)).Prepend("frametime_ms"));
            Set("fpsfile", "Eksport", path);
        });
        if (_presentMon.Running) _fps.Start();
        ShowFps();
    }

    private void ShowFps()
    {
        ShowFrameChart();
        var s = _presentMon.Buffer.Stats();
        Set("fps", "Pomiar", s is null
            ? (_presentMon.LastError.Length > 0 ? _presentMon.LastError : "Brak danych. PresentMon zwykle wymaga uruchomienia jako administrator.")
            : $"FPS (średnio): {s.Fps:0}\n1% low: {s.Low1Fps:0}\nFrametime: {s.FrameTimeMs:0.0} ms\nKlatki: {s.Frames}");
    }
}
