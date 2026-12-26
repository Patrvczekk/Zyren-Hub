using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private bool _updating;

    private async Task CheckUpdateAsync(bool manual)
    {
        void Say(string text) { if (manual && _page == "settings") Set("upd", "Aktualizacje", text); }
        if (_updating) return;
        _updating = true;
        try
        {
            var repo = typeof(App).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "UpdateRepo")?.Value ?? "";
            // aktualizuje się tylko wersja zainstalowana instalatorem
            if (!Updates.ValidRepo(repo) || !File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe")))
            {
                Say("Automatyczne aktualizacje działają po instalacji z ZyrenHub-Setup.exe.");
                return;
            }
            var release = await Updates.LatestAsync(repo);
            var current = new Version(typeof(App).Assembly.GetName().Version!.ToString(3));
            if (release is null || !Updates.IsNewer(release.Tag, current)) { Say("Masz najnowszą wersję."); return; }
            if (release.SetupUrl is null || release.Sha256 is null) { Say("Nowe wydanie nie ma instalatora do pobrania."); return; }

            Heading.Text = $"Pobieram aktualizację {release.Tag}…";
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            var bytes = await http.GetByteArrayAsync(release.SetupUrl);
            if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Niezgodna suma kontrolna instalatora");
            // z uprawnieniami zapisujemy w katalogu aplikacji, którego zwykły program nie podmieni
            var folder = IsAdmin() ? Path.Combine(AppContext.BaseDirectory, "update") : Path.GetTempPath();
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "ZyrenHub-Setup.exe");
            await File.WriteAllBytesAsync(file, bytes);
            Process.Start(new ProcessStartInfo(file, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = true });
            _exiting = true;
            Close();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Nie udało się zaktualizować aplikacji");
            Heading.Text = ModuleCatalog.Find(_page).Title;
            Say("Nie udało się zaktualizować. Szczegóły są w logu.");
        }
        finally { _updating = false; }
    }
}
