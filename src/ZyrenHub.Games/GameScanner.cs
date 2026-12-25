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

        var steam = (Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string)?.Replace('/', '\\');
        var list = steam is null ? "" : Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(list)) return games;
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
        return games;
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
