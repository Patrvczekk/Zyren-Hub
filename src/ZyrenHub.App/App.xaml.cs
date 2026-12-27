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
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint flags);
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
            var accent = ZyrenHub.Core.Personalization.Find("Fiolet");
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

    // zainstalowana wersja przekazuje start do zadania z uprawnieniami (czujniki bez pytania UAC)
    private static bool HandOffToTask()
    {
        if (Environment.GetCommandLineArgs().Contains("--zadanie")
            || !File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"))) return false;
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        if (new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator)) return false;
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), "/run /tn \"Zyren Hub\"")
            { UseShellExecute = false, CreateNoWindow = true };
            using var process = System.Diagnostics.Process.Start(start)!;
            return process.WaitForExit(5000) && process.ExitCode == 0;
        }
        catch (Exception ex) { Log.Warning(ex, "Nie uruchomiono zadania"); return false; }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (HandOffToTask()) { Exit(); return; }
        _single = new Mutex(true, @"Local\ZyrenHub.Single", out var first);
        if (!first)
        {
            // pokaż już działającą kopię zamiast uruchamiać drugą
            var existing = FindWindow(null, "Zyren Hub");
            if (existing != 0) { ShowWindow(existing, 5); ShowWindow(existing, 9);
                SetWindowPos(existing, -1, 0, 0, 0, 0, 0x43); SetWindowPos(existing, -2, 0, 0, 0, 0, 0x43);
                SetForegroundWindow(existing); }
            Exit();
            return;
        }
        ApplyAccent();
        _window = new MainWindow();
        _window.Closed += (_, _) => Log.CloseAndFlush();
        _window.Activate();
    }
}
