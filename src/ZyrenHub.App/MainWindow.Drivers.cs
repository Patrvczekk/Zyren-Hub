using System.Management;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Serilog;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private int _hwTab;

    private void ShowHardwareTabs()
    {
        var tabs = Segmented(["Podzespoły", "Sterowniki"], _hwTab, async i =>
        {
            _hwTab = i; _hw = null; Body.Children.Clear(); _values.Clear();
            ShowHardwareTabs();
            if (i == 0) await RefreshAsync();
        });
        tabs.HorizontalAlignment = HorizontalAlignment.Left;
        Body.Children.Add(tabs);
        if (_hwTab == 1) ShowDrivers();
    }

    private async void ShowDrivers()
    {
        try
        {
            var cards = Section("KARTA GRAFICZNA");
            var broken = Section("URZĄDZENIA Z PROBLEMEM");
            var updates = Section("AKTUALIZACJE Z WINDOWS UPDATE");
            var status = Label("Szukam… to może potrwać kilka minut.", 13, 0.7);
            updates.Children.Add(status);

            var info = await Task.Run(() =>
            {
                List<(string, string)> Query(string query, Func<ManagementBaseObject, (string, string)> map)
                {
                    using var search = new ManagementObjectSearcher(query);
                    return search.Get().Cast<ManagementBaseObject>().Select(map).ToList();
                }
                return (Gpu: Query("SELECT Name, DriverVersion FROM Win32_VideoController", o => ($"{o["Name"]}", $"{o["DriverVersion"]}")),
                    Bad: Query("SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0", o => ($"{o["Name"]}", $"kod {o["ConfigManagerErrorCode"]}")));
            });

            foreach (var (name, version) in info.Gpu)
            {
                var url = name.Contains("NVIDIA") ? "https://www.nvidia.com/drivers" : name.Contains("AMD") || name.Contains("Radeon")
                    ? "https://www.amd.com/en/support" : "https://www.intel.com/content/www/us/en/download-center/home.html";
                var open = new Button { Content = "Strona producenta" };
                open.Click += (_, _) => OpenAsUser(url);
                Row(cards, $"{name}  ·  sterownik {version}", open);
            }
            if (info.Bad.Count == 0) Row(broken, "Windows nie zgłasza problemów z urządzeniami", Label("✓", 16));
            foreach (var (name, code) in info.Bad) Row(broken, name, Label(code, 13, 0.6));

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

            status.Text = found.Count == 0 ? "Windows Update nie ma nowych sterowników." : "Instalując, akceptujesz licencję sterownika.";
            foreach (var (title, update) in found)
            {
                var install = new Button { Content = "Zainstaluj" };
                install.Click += async (_, _) =>
                {
                    install.IsEnabled = false;
                    install.Content = "Instaluję…";
                    try { install.Content = await Task.Run(() => Install(update)); }
                    catch (Exception ex) { Log.Error(ex, "Sterownik: {Title}", title); install.Content = "Błąd"; install.IsEnabled = true; }
                };
                Row(updates, title, install);
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Sprawdzanie sterowników");
            Body.Children.Add(Label("Nie udało się sprawdzić sterowników. Szczegóły są w logu."));
        }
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
