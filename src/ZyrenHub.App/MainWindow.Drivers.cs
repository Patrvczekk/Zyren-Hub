using System.Management;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using Serilog;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private int _hwTab;

    private void ShowHardwareTabs()
    {
        var tabs = Segmented(["Podzespoły", "Sterowniki"], _hwTab, async i =>
        {
            _hwTab = i; _hw = null; ClearBelowTabs(); _values.Clear();
            ShowHardwareTabs();
            if (i == 0) await RefreshAsync();
        });
        tabs.HorizontalAlignment = HorizontalAlignment.Left;
        if (!HasTabs) Body.Children.Add(tabs);
        if (_hwTab == 1) ShowDrivers();
    }

    private static Button Action(string text, Func<Button, Task> run)
    {
        var button = new Button { Content = text };
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            try { await run(button); }
            catch (Exception ex) { Log.Error(ex, "Sterowniki: {Action}", text); button.Content = "Błąd, spróbuj ponownie"; }
            button.IsEnabled = true;
        };
        return button;
    }

    private static Task<List<T>> Wmi<T>(string query, Func<ManagementBaseObject, T> map) => Task.Run(() =>
    {
        using var search = new ManagementObjectSearcher(query);
        return search.Get().Cast<ManagementBaseObject>().Select(map).ToList();
    });

    private async void ShowDrivers()
    {
        try
        {
            var graphics = Section("KARTA GRAFICZNA");
            var board = Section("PŁYTA GŁÓWNA I BIOS");
            var broken = Section("URZĄDZENIA WYMAGAJĄCE UWAGI");
            var updates = Section("AKTUALIZACJE Z WINDOWS UPDATE");

            using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
            {
                string V(string n) => key?.GetValue(n) as string ?? "";
                var maker = V("BaseBoardManufacturer");
                var system = V("SystemManufacturer");
                // gotowe komputery i laptopy szukamy po modelu zestawu, składaki po płycie
                var prebuilt = new[] { "Dell", "HP", "Hewlett", "LENOVO", "Acer" }.Any(x => system.Contains(x, StringComparison.OrdinalIgnoreCase));
                var vendor = prebuilt ? system : maker;
                var model = V(prebuilt ? "SystemProductName" : "BaseBoardProduct").Split('(')[0].Trim();
                var query = Uri.EscapeDataString(model);
                bool Is(string x) => vendor.Contains(x, StringComparison.OrdinalIgnoreCase);
                var url = Is("Micro-Star") ? $"https://www.msi.com/Motherboard/{model.Replace(' ', '-')}/support"
                    : Is("ASUS") ? $"https://www.asus.com/searchresult?searchType=support&searchKey={query}"
                    : Is("Gigabyte") ? $"https://www.gigabyte.com/Search?kw={query}"
                    : Is("Dell") ? "https://www.dell.com/support/home"
                    : Is("HP") || Is("Hewlett") ? "https://support.hp.com/drivers"
                    : Is("LENOVO") ? "https://pcsupport.lenovo.com"
                    : $"https://www.google.com/search?q={Uri.EscapeDataString($"{vendor} {model} support BIOS drivers")}";
                Row(board, $"{vendor} {model}  ·  BIOS {V("BIOSVersion")} z {V("BIOSReleaseDate")}", Action("BIOS i sterowniki", _ => { OpenAsUser(url); return Task.CompletedTask; }));
            }
            foreach (var cpu in await Wmi("SELECT Name, Manufacturer FROM Win32_Processor", o => (Name: $"{o["Name"]}", Maker: $"{o["Manufacturer"]}")))
            {
                var url = cpu.Maker.Contains("AMD") ? "https://www.amd.com/en/support/download/drivers.html" : "https://www.intel.com/content/www/us/en/support/detect.html";
                Row(board, $"Chipset dla {cpu.Name.Trim()}", Action("Strona producenta", _ => { OpenAsUser(url); return Task.CompletedTask; }));
            }

            var others = Section("SIEĆ, DŹWIĘK I BLUETOOTH");
            var installed = await Wmi("SELECT DeviceName, DriverVersion, HardWareID, DriverProviderName FROM Win32_PnPSignedDriver WHERE DeviceClass='NET' OR DeviceClass='MEDIA' OR DeviceClass='BLUETOOTH'",
                o => (Name: $"{o["DeviceName"]}", Version: $"{o["DriverVersion"]}", Id: $"{o["HardWareID"]}", Provider: $"{o["DriverProviderName"]}"));
            // sterowniki wbudowane w Windows pomijamy, aktualizują się z systemem
            foreach (var device in installed.Where(d => d.Provider != "Microsoft" && d.Name != "" && (d.Id.StartsWith("PCI\\") || d.Id.StartsWith("USB\\") || d.Id.StartsWith("HDAUDIO\\"))).DistinctBy(d => d.Name))
                Row(others, $"{device.Name}  ·  {device.Version}", Action("Nowsze wersje", _ =>
                {
                    OpenAsUser($"https://www.catalog.update.microsoft.com/Search.aspx?q={Uri.EscapeDataString(device.Id.Split("&SUBSYS")[0].Split("&REV")[0])}");
                    return Task.CompletedTask;
                }));

            foreach (var (name, version) in await Wmi("SELECT Name, DriverVersion FROM Win32_VideoController", o => ($"{o["Name"]}", $"{o["DriverVersion"]}")))
                await AddGpuAsync(graphics, name, version);

            var bad = await Wmi("SELECT Name, ConfigManagerErrorCode, PNPDeviceID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0",
                o => (Name: $"{o["Name"]}", Code: Convert.ToInt32(o["ConfigManagerErrorCode"]), Id: $"{o["PNPDeviceID"]}"));
            if (bad.Count == 0) Row(broken, "Wszystkie urządzenia działają poprawnie", Label("✓", 16));
            foreach (var device in bad)
            {
                var problem = device.Code switch { 22 => "wyłączone", 28 => "brak sterownika", _ => "sterownik nie działa" };
                Row(broken, $"{device.Name}  ·  {problem}", Action("Znajdź sterownik", _ =>
                {
                    // katalog Microsoftu od razu z identyfikatorem tego urządzenia
                    var hardware = string.Join("\\", device.Id.Split('\\').Take(2));
                    OpenAsUser($"https://www.catalog.update.microsoft.com/Search.aspx?q={Uri.EscapeDataString(hardware.Split("&SUBSYS")[0])}");
                    return Task.CompletedTask;
                }));
            }

            var status = Label("Szukam… to może potrwać kilka minut.", 13, 0.7);
            updates.Children.Add(status);
            var loading = Skeleton(3);
            updates.Children.Add(loading);
            var found = await Task.Run(() =>
            {
                dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
                dynamic result = session.CreateUpdateSearcher().Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
                var list = new List<(string Title, object Update)>();
                for (var i = 0; i < (int)result.Updates.Count; i++)
                {
                    dynamic update = result.Updates.Item(i);
                    list.Add(((string)update.Title, (object)update));
                }
                return list;
            });
            updates.Children.Remove(loading);
            status.Text = found.Count == 0 ? "Windows Update nie ma nowych sterowników." : "Instalując, akceptujesz licencję sterownika.";
            foreach (var (title, update) in found)
                Row(updates, title, Action("Zainstaluj", async button =>
                {
                    button.Content = "Instaluję…";
                    button.Content = await Task.Run(() => Install(update));
                }));
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Sprawdzanie sterowników");
            Body.Children.Add(Label("Nie udało się sprawdzić wszystkich sterowników. Szczegóły są w logu."));
        }
    }

    private async Task AddGpuAsync(StackPanel section, string name, string windowsVersion)
    {
        if (!name.Contains("NVIDIA"))
        {
            var site = name.Contains("AMD") || name.Contains("Radeon") ? "https://www.amd.com/en/support/download/drivers.html"
                : "https://www.intel.com/content/www/us/en/support/detect.html";
            Row(section, $"{name}  ·  {windowsVersion}", Action("Strona producenta", _ => { OpenAsUser(site); return Task.CompletedTask; }));
            return;
        }
        // 32.0.15.6109 oznacza wersję NVIDIA 561.09
        var digits = windowsVersion.Replace(".", "");
        var installed = digits.Length >= 5 ? digits[^5..].Insert(3, ".") : windowsVersion;
        try
        {
            var list = XDocument.Parse(await CoverHttp.GetStringAsync("https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3"));
            var model = name.Replace("NVIDIA ", "");
            var card = list.Descendants("LookupValue").First(x => string.Equals((string?)x.Element("Name"), model, StringComparison.OrdinalIgnoreCase));
            var query = $"https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup&psid={(string?)card.Attribute("ParentID")}&pfid={(string?)card.Element("Value")}&osID={(Environment.OSVersion.Version.Build >= 22000 ? 135 : 57)}&languageCode=1045&isWHQL=1&dch=1&upCRD=0&sort1=0&numberOfResults=1";
            using var doc = JsonDocument.Parse(await CoverHttp.GetStringAsync(query));
            var info = doc.RootElement.GetProperty("IDS")[0].GetProperty("downloadInfo");
            var latest = info.GetProperty("Version").GetString()!;
            var link = new Uri(Uri.UnescapeDataString(info.GetProperty("DownloadURL").GetString()!));
            var newer = Version.Parse(latest) > Version.Parse(installed);
            Row(section, $"{name}  ·  masz {installed}, najnowszy {latest}", newer
                ? Action("Pobierz i zainstaluj", button => DownloadGpuAsync(link, button))
                : Label("Aktualny ✓"));
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Wersja sterownika NVIDIA");
            Row(section, $"{name}  ·  sterownik {installed}", Action("Strona NVIDIA", _ => { OpenAsUser("https://www.nvidia.com/drivers"); return Task.CompletedTask; }));
        }
    }

    private static async Task DownloadGpuAsync(Uri link, Button button)
    {
        if (link.Scheme != "https" || !link.Host.EndsWith(".nvidia.com")) throw new InvalidOperationException("Nieznany adres sterownika");
        button.Content = "Pobieram (ok. 900 MB)…";
        // katalog aplikacji jest chroniony, więc nikt nie podmieni pliku przed uruchomieniem
        var folder = Path.Combine(AppContext.BaseDirectory, "update");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "nvidia.exe");
        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
        await using (var source = await http.GetStreamAsync(link))
        await using (var target = File.Create(file))
            await source.CopyToAsync(target);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true });
        button.Content = "Instalator uruchomiony";
    }

    private static string Install(object item)
    {
        dynamic update = item;
        dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
        dynamic batch = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
        if (!(bool)update.EulaAccepted) update.AcceptEula();
        batch.Add(update);
        dynamic downloader = session.CreateUpdateDownloader();
        downloader.Updates = batch;
        downloader.Download();
        dynamic installer = session.CreateUpdateInstaller();
        installer.Updates = batch;
        dynamic result = installer.Install();
        if ((int)result.ResultCode != 2) return "Nie udało się";
        return (bool)result.RebootRequired ? "Uruchom komputer ponownie" : "Zainstalowano";
    }
}
