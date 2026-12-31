using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using ZyrenHub.Core;

namespace ZyrenHub.Games;

public static class GameScanner
{
    public static List<Game> Installed()
    {
        var games = new List<Game>();
        var fivem = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM");
        if (Directory.Exists(fivem)) games.Add(new("fivem", "FiveM", "FiveM", fivem));

        AddEpic(games);
        AddGog(games);
        AddRoblox(games);

        var steam = (Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string)?.Replace('/', '\\');
        var list = steam is null ? "" : Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(list)) return WithOthers(games);
        foreach (var lib in Vdf.Values(File.ReadAllText(list), "path"))
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var file in Directory.GetFiles(apps, "appmanifest_*.acf"))
            {
                var text = File.ReadAllText(file);
                var id = Vdf.Values(text, "appid").FirstOrDefault();
                var name = Vdf.Values(text, "name").FirstOrDefault();
                var dir = Vdf.Values(text, "installdir").FirstOrDefault();
                if (id is null or "228980" || name is null || dir is null) continue;
                games.Add(new($"steam:{id}", name, "Steam", Path.Combine(apps, "common", dir)));
            }
        }
        return WithOthers(games);
    }

    private static void AddRoblox(List<Game> games)
    {
        foreach (var root in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var versions = Path.Combine(Environment.GetFolderPath(root), "Roblox", "Versions");
            if (!Directory.Exists(versions)) continue;
            games.Add(new("roblox", "Roblox", "Roblox", versions));
            return;
        }
    }

    // gry spoza Steam, Epic i GOG: z listy zainstalowanych programów i folderów Xbox
    private static List<Game> WithOthers(List<Game> games)
    {
        string[] publishers = ["Riot Games", "Ubisoft", "Electronic Arts", "Blizzard", "Rockstar Games", "Mojang", "Wargaming", "miHoYo", "Cognosphere"];
        string[] skip = ["launcher", "client", "connect", "social club", "battle.net", "ea app", "origin", "studio", "redistributable", "anti-cheat", "vanguard", "sdk"];
        void Add(string name, string path)
        {
            path = path.Trim('"').TrimEnd('\\');
            if (path.Length < 4 || !Directory.Exists(path)) return;
            if (games.Any(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || g.Path.TrimEnd('\\').Equals(path, StringComparison.OrdinalIgnoreCase))) return;
            games.Add(new($"pc:{name.ToLowerInvariant()}", name, "Komputer", path));
        }
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Registry64) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var id in uninstall?.GetSubKeyNames() ?? [])
            {
                using var key = uninstall!.OpenSubKey(id);
                var name = key?.GetValue("DisplayName") as string;
                var path = key?.GetValue("InstallLocation") as string;
                var publisher = key?.GetValue("Publisher") as string ?? "";
                if (name is null || path is null) continue;
                // Minecraft Launcher jest wyjątkiem, bo to przez niego się gra
                if (name.StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase)) { Add("Minecraft", path); continue; }
                if (skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase))) continue;
                if (id.StartsWith("Uplay Install") || publishers.Any(p => publisher.Contains(p, StringComparison.OrdinalIgnoreCase))) Add(name, path);
            }
        }
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            var xbox = Path.Combine(drive.Name, "XboxGames");
            if (!Directory.Exists(xbox)) continue;
            foreach (var folder in Directory.GetDirectories(xbox))
                if (Path.GetFileName(folder) != "GameSave") Add(Path.GetFileName(folder), folder);
        }
        // foldery „Games” i „Gry” na dyskach
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            foreach (var root in new[] { "Games", "Gry" }.Select(n => Path.Combine(drive.Name, n)).Where(Directory.Exists))
                foreach (var folder in Directory.GetDirectories(root))
                    if (HasExe(folder) && !games.Any(g => g.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
                        Add(Path.GetFileName(folder), folder);
        // pliki, które sam Windows (Game Bar) rozpoznał jako gry
        using var store = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
        foreach (var id in store?.GetSubKeyNames() ?? [])
        {
            using var key = store!.OpenSubKey(id);
            if (key?.GetValue("MatchedExeFullPath") is not string exe || !File.Exists(exe) || games.Any(g => g.Owns(exe))) continue;
            if (exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) continue;
            var file = Path.GetFileNameWithoutExtension(exe);
            if (file.Equals("javaw", StringComparison.OrdinalIgnoreCase) || file.Equals("java", StringComparison.OrdinalIgnoreCase)) continue;
            if (new[] { "chrome", "msedge", "firefox", "opera", "brave", "discord", "spotify", "obs64", "steam", "code" }.Contains(file.ToLowerInvariant())
                || file.Contains("launcher", StringComparison.OrdinalIgnoreCase) || exe.Contains(@"\FiveM\") || exe.Contains(@"\Roblox\")) continue;
            var product = FileVersionInfo.GetVersionInfo(exe).ProductName?.Trim();
            var name = file.StartsWith("FortniteClient", StringComparison.OrdinalIgnoreCase) ? "Fortnite" : string.IsNullOrEmpty(product) || product.Length > 60 ? file : product;
            if (!games.Any(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                games.Add(new($"pc:{name.ToLowerInvariant()}", name, "Komputer", exe));
        }
        AddDesktop(games);
        return games;
    }

    // skróty z pulpitu: nazwa gry bierze się z nazwy skrótu
    private static void AddDesktop(List<Game> games)
    {
        if (Type.GetTypeFromProgID("WScript.Shell") is not { } type) return;
        dynamic shell = Activator.CreateInstance(type)!;
        string[] known = ["dawn", "minecraft", "lunar client", "badlion", "tlauncher", "fortnite", "valorant", "league of legends", "ragemp", "metin2", "osu!", "genshin"];
        foreach (var desktop in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
            foreach (var link in Directory.GetFiles(Environment.GetFolderPath(desktop), "*.lnk"))
            {
                try
                {
                    string exe = shell.CreateShortcut(link).TargetPath;
                    var name = Path.GetFileNameWithoutExtension(link);
                    if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)) continue;
                    var looksLikeGame = known.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase))
                        || exe.Contains(@"\Games\", StringComparison.OrdinalIgnoreCase) || exe.Contains(@"\Gry\", StringComparison.OrdinalIgnoreCase);
                    if (looksLikeGame && !games.Any(x => x.Owns(exe) || x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                        games.Add(new($"pc:{name.ToLowerInvariant()}", name, "Komputer", exe));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException) { }
            }
    }

    private static bool HasExe(string folder)
    {
        try { return Directory.EnumerateFiles(folder, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true }).Any(); }
        catch (IOException) { return false; }
    }

    private static void AddEpic(List<Game> games)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Epic\EpicGamesLauncher\Data\Manifests");
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.GetFiles(folder, "*.item"))
        {
            var game = Epic.Parse(File.ReadAllText(file));
            if (game is not null && Directory.Exists(game.Path)) games.Add(game);
        }
    }

    private static void AddGog(List<Game> games)
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
        foreach (var id in root?.GetSubKeyNames() ?? [])
        {
            using var key = root!.OpenSubKey(id);
            if (key?.GetValue("gameName") is string name && key.GetValue("path") is string path && Directory.Exists(path))
                games.Add(new($"gog:{id}", name, "GOG", path));
        }
    }

    public static List<Game> Running(IReadOnlyList<Game> known)
    {
        var found = new List<Game>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                var path = PathOf(p.Id);
                if (path is null) continue;
                var game = known.FirstOrDefault(g => g.Owns(path));
                if (game is not null) found.Add(game);
            }
        }
        return found;
    }

    // ograniczony dostęp: nie czyta pamięci procesu i nie wymaga admina
    private static string? PathOf(int pid)
    {
        var handle = OpenProcess(0x1000, false, pid);
        if (handle == 0) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally { CloseHandle(handle); }
    }

    [DllImport("kernel32.dll")] private static extern nint OpenProcess(int access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(nint h, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint h);
}
