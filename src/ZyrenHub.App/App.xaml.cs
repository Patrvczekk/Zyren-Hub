using Microsoft.UI.Xaml;
using Serilog;

namespace ZyrenHub.App;

public partial class App : Application
{
    private Window? _window;
    private Mutex? _single;
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern nint FindWindow(string? className, string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZyrenHub");

    public App()
    {
        Log.Logger = new LoggerConfiguration()
            .WriteTo.File(Path.Combine(DataDir, "logs", "hub-.log"),
                rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
            .CreateLogger();
        UnhandledException += (_, e) => { Log.Fatal(e.Exception, "Nieobsłużony błąd"); Log.CloseAndFlush(); };
        InitializeComponent();
        var light = false;
        try { light = new ZyrenHub.Core.SettingsStore(Path.Combine(DataDir, "settings.json")).Load().LightTheme; }
        catch (Exception ex) { Log.Warning(ex, "Nie wczytano motywu"); }
        RequestedTheme = light ? ApplicationTheme.Light : ApplicationTheme.Dark;
    }

    private void ApplyAccent()
    {
        try
        {
            var settings = new ZyrenHub.Core.SettingsStore(Path.Combine(DataDir, "settings.json")).Load();
            var accent = ZyrenHub.Core.Personalization.Find(settings.Accent);
            static Windows.UI.Color Parse(string hex) => Windows.UI.Color.FromArgb(255,
                Convert.ToByte(hex[1..3], 16), Convert.ToByte(hex[3..5], 16), Convert.ToByte(hex[5..7], 16));
            Resources["SystemAccentColor"] = Parse(accent.Main);
            Resources["SystemAccentColorLight2"] = Parse(accent.Light);
            Resources["SystemAccentColorDark1"] = Parse(accent.Dark);
        }
        catch (Exception ex) { Log.Warning(ex, "Nie ustawiono koloru akcentu"); }
    }

    // zwalnia blokadę jednej kopii przed ponownym uruchomieniem
    public void ReleaseSingle() => _single?.Dispose();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _single = new Mutex(true, @"Local\ZyrenHub.Single", out var first);
        if (!first)
        {
            // pokaż już działającą kopię zamiast uruchamiać drugą
            var existing = FindWindow(null, "Zyren Hub");
            if (existing != 0) { ShowWindow(existing, 5); ShowWindow(existing, 9); SetForegroundWindow(existing); }
            Exit();
            return;
        }
        ApplyAccent();
        _window = new MainWindow();
        _window.Closed += (_, _) => Log.CloseAndFlush();
        _window.Activate();
    }
}
