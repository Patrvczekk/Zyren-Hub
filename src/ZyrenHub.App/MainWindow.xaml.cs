using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using Serilog;
using ZyrenHub.Core;
using ZyrenHub.Hardware;

namespace ZyrenHub.App;

public sealed partial class MainWindow : Window
{
    private readonly SettingsStore _store = new(Path.Combine(App.DataDir, "settings.json"));
    private readonly HardwareMonitor _monitor = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<string, TextBlock> _values = new();
    private string _page = "";
    private AppSettings _settings = new();
    private bool _busy;
    private TrayIcon? _tray;
    private bool _exiting;

    public MainWindow()
    {
        InitializeComponent();
        Title = "Zyren Hub";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 800));
        _timer.Tick += async (_, _) => await RefreshAsync();
        Closed += (_, _) => { _overlay?.Close(); _presentMon.Dispose(); _fps.Stop(); _timer.Stop(); Task.Run(_monitor.Dispose).Wait(2000); };

        var tray = _tray = new TrayIcon(WinRT.Interop.WindowNative.GetWindowHandle(this),
            () => { AppWindow.Show(); if (AppWindow.Presenter is OverlappedPresenter w) w.Restore(); Activate(); },
            () => { _exiting = true; Close(); }, ToggleOverlay);
        AppWindow.Closing += (_, e) =>
        {
            if (_exiting || !_settings.MinimizeOnClose) return;
            e.Cancel = true;
            if (tray.Added) AppWindow.Hide();
            else if (AppWindow.Presenter is OverlappedPresenter window) window.Minimize();
        };
        Closed += (_, _) => tray.Dispose();
        StartTracking();

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"));
        BuildMenu();
        // szerokość strony liczona z okna, żeby karty nie wychodziły poza ekran
        Root.SizeChanged += (_, e) => PagePanel.Width = Math.Max(e.NewSize.Width, 320);
        Root.Loaded += async (_, _) => { Drift.Begin(); await CheckUpdateAsync(false); };

        var last = "dashboard";
        try { _settings = _store.Load(); last = _settings.LastModule; _timer.Interval = TimeSpan.FromSeconds(Math.Clamp(_settings.RefreshSeconds, 1, 30)); }
        catch (Exception ex) { Log.Warning(ex, "Nie wczytano ustawień"); }
        var id = ModuleCatalog.Find(last).Id;
        Navigate(id);
    }

    private async void Navigate(string id)
    {
        if (!_menu.ContainsKey(id)) id = "dashboard";
        if (id == _page) return;
        var module = ModuleCatalog.Find(id);
        Highlight(id);
        Subtitle.Text = Subtitles.GetValueOrDefault(id, "");
        Scroller.ChangeView(null, 0, null, true);
        PageIn.Begin();
        _page = id;
        _fps.Stop();
        Heading.Text = module.Title;
        Body.Children.Clear();
        _values.Clear();
        Save(_settings with { LastModule = id });

        if (id == "statistics")
        {
            _timer.Stop();
            ShowStatsPage();
        }
        else if (id == "library")
        {
            _timer.Stop();
            ShowLibrary();
        }
        else if (id is "dashboard" or "hardware")
        {
            Set("status", "Stan", "Odczytuję czujniki…");
            if (id == "hardware")
            {
                Set("board", "Płyta główna i BIOS", BoardInfo());
                if (!IsAdmin()) AddButton("Uruchom jako administrator (temperatury)", RestartAsAdminAsync);
                AddButton("Pokaż RAM, stan dysków i sterowniki", async () =>
                {
                    var info = await Task.Run(() => (Ram: SystemInfo.Memory(), Disks: SystemInfo.Disks(), Drivers: SystemInfo.Drivers()));
                    if (_page != "hardware") return;
                    Set("modules", "Moduły RAM", info.Ram);
                    Set("health", "Stan dysków według Windows", info.Disks);
                    Set("drivers", "Sterowniki (bez Microsoft)", info.Drivers);
                });
            }
            _timer.Start();
            await RefreshAsync();
        }
        else
        {
            _timer.Stop();
            if (!await ShowExtraAsync(id)) Set("todo", "Jeszcze niezaimplementowane", $"Ten moduł powstanie w etapie {module.Stage}.");
        }
    }

    private async Task RefreshAsync()
    {
        if (_busy || !AppWindow.IsVisible || AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized }) return;
        _busy = true;
        try
        {
            var sensors = await Task.Run(_monitor.Read);
            double? Ram(string n) => sensors.FirstOrDefault(x => x.Kind == DeviceKind.Memory && !x.Device.Contains("Virtual") && x.Name == n)?.Value;
            (_ramUsed, _ramFree) = (Ram("Memory Used"), Ram("Memory Available"));
            _cpuName = sensors.FirstOrDefault(x => x.Kind == DeviceKind.Cpu)?.Device;
            if (_page == "dashboard") ShowDashboard(Snapshot.From(sensors));
            else if (_page == "hardware") ShowHardware(sensors);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Błąd odczytu czujników");
            _timer.Stop();
            if (_values.TryGetValue("status", out var t)) t.Text = "Nie udało się odczytać czujników. Szczegóły są w logu.";
        }
        finally { _busy = false; }
    }

    private static string BoardInfo()
    {
        using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        string V(string n) => key?.GetValue(n) as string ?? "brak danych";
        return $"Płyta: {V("BaseBoardManufacturer")} {V("BaseBoardProduct")}\nBIOS: {V("BIOSVersion")} ({V("BIOSReleaseDate")})";
    }

    // tworzy kartę przy pierwszym użyciu, potem tylko podmienia tekst
    private void Set(string key, string title, string value)
    {
        if (!_values.TryGetValue(key, out var text))
        {
            text = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock { Text = title, FontSize = 18, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(text);
            Body.Children.Add(new Border { Style = (Style)Application.Current.Resources["GlassCard"], Child = panel });
            _values[key] = text;
        }
        text.Text = value;
    }
}
