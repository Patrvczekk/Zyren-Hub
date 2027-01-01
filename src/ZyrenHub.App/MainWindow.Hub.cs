using System.Diagnostics;
using System.Net.NetworkInformation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

// działy jak w optymalizatorach: Naprawy, Kopie, Zasoby, Ogólne, Aplikacje, Sieć, Sprzątanie, Tryb gry
public sealed partial class MainWindow
{
    private sealed record Job(string Glyph, string Title, string About, string Button, Func<Task<string>> Run);

    private bool ShowExtraPage(string id)
    {
        switch (id)
        {
            case "general": ShowCards(AllTweaks()); break;
            case "apps": ShowCards(AppTweaks()); break;
            case "repairs": ShowJobs(Repairs()); break;
            case "backups": ShowJobs(Backups()); break;
            case "resources": ShowResources(); break;
            case "network": ShowJobs(Network()); break;
            case "cleanup": ShowJobs(Cleanup()); break;
            case "gamemode": ShowGameModePage(); break;
            default: return false;
        }
        return true;
    }

    private void ShowJobs(List<Job> jobs)
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 12, Width = Math.Max(660, Root.ActualWidth - 330) };
        for (var i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            if (i % 3 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            head.Children.Add(IconTile(job.Glyph, job.Title));
            var title = Label(job.Title, 14);
            title.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(title);
            var about = Label(job.About, 12, 0.6);
            about.MinHeight = 36;
            var run = Chip(job.Button, true);
            run.HorizontalAlignment = HorizontalAlignment.Right;
            run.Click += async (_, _) =>
            {
                run.IsEnabled = false;
                run.Content = "Pracuję…";
                try { about.Text = await job.Run(); }
                catch (Exception ex) { Log.Warning(ex, "{Job}", job.Title); about.Text = $"Nie udało się: {ex.Message}"; }
                run.Content = job.Button;
                run.IsEnabled = true;
            };
            var body = new StackPanel { Spacing = 10 };
            body.Children.Add(head);
            body.Children.Add(about);
            body.Children.Add(run);
            var card = Card(body);
            Place(grid, card, i % 3, i / 3);
            Appear(card, i);
        }
        Body.Children.Add(grid);
    }

    private static async Task<string> Exec(string file, string arguments, string done)
    {
        using var process = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false, CreateNoWindow = true })!;
        await process.WaitForExitAsync();
        return process.ExitCode == 0 ? done : $"Nie udało się (kod {process.ExitCode}).";
    }

    private static string Local(string path) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), path);

    // usuwa zawartość folderu; zajęte pliki zostają
    private static long Empty(string folder)
    {
        if (!Directory.Exists(folder)) return 0;
        long freed = 0;
        foreach (var file in Files(folder))
            try { var size = file.Length; file.Delete(); freed += size; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return freed;
    }

    // bez wchodzenia w dowiązania, żeby nie skasować niczego spoza folderu
    private static IEnumerable<FileInfo> Files(string folder) => !Directory.Exists(folder) ? [] :
        new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint });

    private static long Size(string folder) => Files(folder).Sum(file =>
    {
        try { return file.Length; }
        catch (IOException) { return 0L; }
    });

    private static Job Open(string glyph, string title, string about, string target) =>
        new(glyph, title, about, "Otwórz", () => { OpenAsUser(target); return Task.FromResult(about); });

    private List<Job> Repairs() =>
    [
        new("\uE7FC", "Napraw FiveM", "Czyści pamięć serwerów i DNS. Zamknij najpierw FiveM.", "Napraw", async () =>
        {
            await Task.Run(() => { Empty(Local(@"FiveM\FiveM.app\data\server-cache")); Empty(Local(@"FiveM\FiveM.app\data\server-cache-priv")); });
            return await Exec("ipconfig.exe", "/flushdns", "Wyczyszczone. Uruchom FiveM.");
        }),
        new("\uE768", "Napraw Rockstar Games", "Uruchamia usługę Rockstar.", "Napraw", () => Exec("sc.exe", "start \"Rockstar Service\"", "Usługa uruchomiona.")),
        new("\uE74D", "Napraw Epic Games", "Czyści pamięć launchera. Zamknij najpierw Epic.", "Napraw", async () =>
        {
            await Task.Run(() => { foreach (var name in new[] { "webcache", "webcache_4147", "webcache_4430" }) Empty(Local($@"EpicGamesLauncher\Saved\{name}")); });
            return "Wyczyszczone. Uruchom launcher.";
        }),
        new("\uE950", "Napraw usługi NVIDIA", "Restartuje usługę panelu NVIDIA.", "Napraw",
            () => Exec("powershell.exe", "-NoProfile -Command \"Restart-Service NVDisplay.ContainerLocalSystem -Force -ErrorAction Stop\"", "Usługa zrestartowana.")),
        new("\uE774", "Napraw internet", "Czyści pamięć DNS.", "Napraw", () => Exec("ipconfig.exe", "/flushdns", "DNS wyczyszczony.")),
        new("\uE90F", "Napraw pliki Windows", "Uruchamia sfc /scannow w oknie konsoli. Trwa kilkanaście minut.", "Skanuj", () =>
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/k sfc /scannow") { UseShellExecute = true });
            return Task.FromResult("Skanowanie działa w osobnym oknie.");
        })
    ];

    private List<Job> Backups() =>
    [
        new("\uE81C", "Punkt przywracania", "Zapisuje stan Windows. System pozwala zwykle na jeden na dobę.", "Utwórz",
            () => Exec("powershell.exe", "-NoProfile -Command \"Checkpoint-Computer -Description 'Zyren Hub' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop\"", "Gotowe. Sprawdź listę w „Przywróć system”.")),
        Open("\uE777", "Przywróć system", "Otwiera kreator przywracania Windows.", "rstrui.exe"),
        new("\uE8C8", "Kopia rejestru użytkownika", "Zapisuje HKCU do pliku w danych aplikacji.", "Zapisz", () =>
        {
            var file = Path.Combine(App.DataDir, $"rejestr-{DateTime.Now:yyyyMMdd-HHmm}.reg");
            return Exec("reg.exe", $"export HKCU \"{file}\" /y", file);
        })
    ];

    private List<Job> Resources() =>
    [
        Open("\uE950", "Sterownik NVIDIA", "Oficjalna strona sterowników.", "https://www.nvidia.com/Download/index.aspx"),
        Open("\uE950", "Sterowniki AMD", "Karty graficzne i chipsety.", "https://www.amd.com/en/support"),
        Open("\uE88E", "Rufus", "Pendrive startowy, np. z Windowsem.", "https://rufus.ie"),
        Open("\uE74D", "Display Driver Uninstaller", "Usuwa stary sterownik grafiki.", "https://www.wagnardsoft.com"),
        Open("\uE7BA", "WhoCrashed", "Pomaga znaleźć przyczynę niebieskich ekranów.", "https://www.resplendence.com/whocrashed"),
        Open("\uE772", "Menedżer urządzeń", "Skrót Windows.", "devmgmt.msc")
    ];

    private List<Job> Network() =>
    [
        new("\uE701", "Test pingu", "10 próbek do 1.1.1.1: średnia, wahania i zgubione pakiety.", "Zrób test", async () =>
        {
            using var ping = new Ping();
            var times = new List<long>();
            for (var i = 0; i < 10; i++)
            {
                var reply = await ping.SendPingAsync("1.1.1.1", 1500);
                if (reply.Status == IPStatus.Success) times.Add(reply.RoundtripTime);
                await Task.Delay(200);
            }
            return times.Count == 0 ? "Brak odpowiedzi." : $"Średnio {times.Average():0} ms, wahania {times.Max() - times.Min()} ms, zgubione {10 - times.Count}/10.";
        }),
        new("\uE774", "Wyczyść DNS", "Pomaga, gdy strona lub serwer się nie łączy.", "Wyczyść", () => Exec("ipconfig.exe", "/flushdns", "DNS wyczyszczony.")),
        Open("\uE839", "Karta sieciowa", "Ustawienia sieci Windows.", "ms-settings:network")
    ];

    private List<Job> Cleanup()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Job Clean(string glyph, string title, string folder) => new(glyph, title, $"Do odzyskania: {Size(folder) >> 20} MB", "Wyczyść",
            async () => $"Zwolniono {await Task.Run(() => Empty(folder)) >> 20} MB. Zajęte pliki zostały.");
        return
        [
            Clean("\uE8B7", "Pliki tymczasowe", Path.GetTempPath()),
            Clean("\uE8B7", "Temp systemu", Path.Combine(windows, "Temp")),
            Clean("\uE896", "Pobrane aktualizacje", Path.Combine(windows, @"SoftwareDistribution\Download")),
            Clean("\uE7BA", "Raporty błędów", Local(@"Microsoft\Windows\WER"))
        ];
    }

    private static List<Tweak> AppTweaks()
    {
        var machine = Registry.LocalMachine;
        const string chrome = @"SOFTWARE\Policies\Google\Chrome";
        const string edge = @"SOFTWARE\Policies\Microsoft\Edge";
        return
        [
            Reg("Aplikacje", "\uE774", "Chrome", "Nie działa po zamknięciu", "Zamknięty Chrome nie zostaje w tle. Przeglądarka pokaże, że zarządza nią zasada.", true, new Value(machine, chrome, "BackgroundModeEnabled", 0)),
            Reg("Aplikacje", "\uE774", "Microsoft Edge", "Bez startu i pracy w tle", "Wyłącza przyspieszony start i działanie po zamknięciu.", true,
                new Value(machine, edge, "BackgroundModeEnabled", 0), new Value(machine, edge, "StartupBoostEnabled", 0)),
            Reg("Aplikacje", "\uE774", "Brave", "Nie działa po zamknięciu", "Zamknięty Brave nie zostaje w tle.", false, new Value(machine, @"SOFTWARE\Policies\BraveSoftware\Brave", "BackgroundModeEnabled", 0)),
            Reg("Aplikacje", "\uE774", "Firefox", "Bez telemetrii", "Firefox nie wysyła danych o użyciu.", false, new Value(machine, @"SOFTWARE\Policies\Mozilla\Firefox", "DisableTelemetry", 1))
        ];
    }

    private int _resourceTab;

    private void ShowResources()
    {
        if (!HasTabs)
        {
            var tabs = Segmented(["Sterowniki tego komputera", "Narzędzia"], _resourceTab, i => { _resourceTab = i; ClearBelowTabs(); ShowResources(); });
            tabs.HorizontalAlignment = HorizontalAlignment.Left;
            Body.Children.Add(tabs);
        }
        if (_resourceTab == 0) ShowDrivers();
        else ShowJobs(Resources());
    }

    private void ShowGameModePage()
    {
        var width = Math.Max(760, Root.ActualWidth - 330);
        var info = new Grid { ColumnSpacing = 24, Width = width, HorizontalAlignment = HorizontalAlignment.Left };
        (string Glyph, string Title, string Text)[] features =
        [
            ("\uE945", "Priorytet", "Gra jest pierwsza w kolejce do procesora."), ("\uE769", "Ciche tło", "Wybrane programy schodzą na dalszy plan."),
            ("\uE81E", "Sam pilnuje", "Włącza się z grą i wyłącza po jej zamknięciu."), ("\uE777", "Wszystko wraca", "Po grze priorytety są jak wcześniej.")
        ];
        for (var i = 0; i < features.Length; i++)
        {
            info.ColumnDefinitions.Add(new ColumnDefinition());
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            head.Children.Add(new FontIcon { Glyph = features[i].Glyph, FontSize = 14 });
            head.Children.Add(Label(features[i].Title, 14));
            var block = new StackPanel { Spacing = 6 };
            block.Children.Add(head);
            block.Children.Add(Label(features[i].Text, 12, 0.6));
            Place(info, block, i);
        }
        Body.Children.Add(info);

        var orb = new Button { Width = 180, Height = 180, CornerRadius = new CornerRadius(90), BorderThickness = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Center };
        var toggle = Chip("", true);
        toggle.HorizontalAlignment = HorizontalAlignment.Center;
        var session = Label("", 13);
        void Paint()
        {
            var on = _settings.GameMode;
            orb.Background = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 1), GradientStops = {
                new GradientStop { Color = Windows.UI.Color.FromArgb(255, 40, 70, 210), Offset = 0 },
                new GradientStop { Color = Windows.UI.Color.FromArgb(255, (byte)(on ? 190 : 80), 30, (byte)(on ? 200 : 110)), Offset = 0.6 },
                new GradientStop { Color = Windows.UI.Color.FromArgb(255, 10, 8, 40), Offset = 1 } } };
            orb.BorderBrush = Brush((byte)(on ? 255 : 120), 106, 77, 245);
            orb.Content = new FontIcon { Glyph = on ? "\uE73E" : "\uE7E8", FontSize = 34 };
            toggle.Content = on ? "Wyłącz tryb gry" : "Włącz tryb gry";
            session.Text = on ? "Czuwa" : "Wyłączona";
        }
        void Flip() { Save(_settings with { GameMode = !_settings.GameMode }); Paint(); }
        orb.Click += (_, _) => Flip();
        toggle.Click += (_, _) => Flip();
        Springy(orb);
        Paint();
        var left = new StackPanel { Spacing = 18, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(orb);
        left.Children.Add(toggle);

        var right = new StackPanel { Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
        Grid Line(string name, FrameworkElement value)
        {
            var line = new Grid { MinHeight = 30 };
            line.Children.Add(Label(name, 13, 0.7));
            value.HorizontalAlignment = HorizontalAlignment.Right;
            line.Children.Add(value);
            right.Children.Add(line);
            return line;
        }
        Line("Sesja", session);
        var cpu = new ProgressBar { Width = 140, Maximum = 100 };
        var gpu = new ProgressBar { Width = 140, Maximum = 100 };
        Line("Użycie CPU", cpu);
        Line("Użycie GPU", gpu);
        right.Children.Add(Label("Twoje gry", 12, 0.5));
        foreach (var game in _games.Where(g => !_settings.HiddenGames.Contains(g.Id) && Launch.Target(g) is not null).Take(3))
        {
            var play = Chip("Graj", false);
            play.Click += (_, _) => { try { OpenAsUser(Launch.Target(game)!); } catch (Exception ex) { Log.Warning(ex, "Start gry"); } };
            Line(game.Name, play);
        }

        var split = new Grid { ColumnSpacing = 40, Padding = new Thickness(20) };
        split.ColumnDefinitions.Add(new ColumnDefinition());
        split.ColumnDefinitions.Add(new ColumnDefinition());
        Place(split, left, 0);
        Place(split, right, 1);
        var card = Card(split);
        card.Width = width;
        card.HorizontalAlignment = HorizontalAlignment.Left;
        var live = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        live.Tick += (_, _) =>
        {
            if (_tiles.TryGetValue("cpu", out var c)) cpu.Value = c.Bar.Value;
            if (_tiles.TryGetValue("gpu", out var g)) gpu.Value = g.Bar.Value;
        };
        card.Loaded += (_, _) => live.Start();
        card.Unloaded += (_, _) => live.Stop();
        Body.Children.Add(card);
        Appear(card, 1);

        var apps = Section("NA DALSZY PLAN PODCZAS GRY (nic nie jest zamykane)");
        foreach (var (process, name) in Calmable)
            Row(apps, name, Switch(name, _settings.BoostCalm.Contains(process), on => Save(_settings with
            {
                BoostCalm = on ? [.. _settings.BoostCalm, process] : _settings.BoostCalm.Where(p => p != process).ToArray()
            })));
    }

    private void Passthrough()
    {
        if (Root.XamlRoot is null || SearchButton.ActualWidth == 0) return;
        var scale = Root.XamlRoot.RasterizationScale;
        var at = SearchButton.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(0, 0));
        var area = new Windows.Graphics.RectInt32((int)(at.X * scale), (int)(at.Y * scale), (int)(SearchButton.ActualWidth * scale), (int)(SearchButton.ActualHeight * scale));
        Microsoft.UI.Input.InputNonClientPointerSource.GetForWindowId(AppWindow.Id).SetRegionRects(Microsoft.UI.Input.NonClientRegionKind.Passthrough, [area]);
    }

}
