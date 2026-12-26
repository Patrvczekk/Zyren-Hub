using System.Diagnostics;
using System.Security.Principal;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private static bool IsAdmin()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private Task RestartAsAdminAsync()
    {
        // anulowanie okna UAC rzuca wyjątek, więc aplikacja zostaje otwarta
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
        ((App)Application.Current).ReleaseSingle();
        _exiting = true;
        Close();
        return Task.CompletedTask;
    }


    // rozwijana karta urządzenia; przy odświeżaniu podmienia tylko tekst

    private Grid? _hw;
    private readonly Dictionary<string, StackPanel> _hwRows = new();

    private void ShowHardware(IReadOnlyList<RawSensor> sensors)
    {
        if (_hwTab != 0) return;
        if (_hw is null || !Body.Children.Contains(_hw))
        {
            _hwRows.Clear();
            _hw = new Grid { ColumnSpacing = 16, RowSpacing = 16 };
            _hw.ColumnDefinitions.Add(new ColumnDefinition());
            _hw.ColumnDefinitions.Add(new ColumnDefinition());
            Body.Children.Add(_hw);
            var board = BoardInfo().Split('\n').Select(l => l.Split(": ", 2)).Select(l => (l[0], l[^1]));
            HwCard("board", "PŁYTA GŁÓWNA", board);
        }

        double? Get(DeviceKind kind, SensorKind type, string name) =>
            sensors.FirstOrDefault(s => s.Kind == kind && s.Type == type && s.Name == name && !s.Device.Contains("Virtual"))?.Value;
        static string F(double? v, string unit) => v is double d ? $"{d:0.#} {unit}" : "brak";
        string Name(DeviceKind kind) => sensors.FirstOrDefault(s => s.Kind == kind)?.Device ?? "brak";

        HwCard("cpu", "PROCESOR", [("Model", Name(DeviceKind.Cpu)),
            ("Obciążenie", F(Get(DeviceKind.Cpu, SensorKind.Load, "CPU Total"), "%")),
            ("Temperatura", F(Get(DeviceKind.Cpu, SensorKind.Temperature, "CPU Package"), "°C")),
            ("Taktowanie", F(Get(DeviceKind.Cpu, SensorKind.Clock, "CPU Core #1"), "MHz"))]);
        HwCard("gpu", "KARTA GRAFICZNA", [("Model", Name(DeviceKind.Gpu)),
            ("Obciążenie", F(Get(DeviceKind.Gpu, SensorKind.Load, "GPU Core"), "%")),
            ("Temperatura", F(Get(DeviceKind.Gpu, SensorKind.Temperature, "GPU Core"), "°C")),
            ("Pamięć", F(Get(DeviceKind.Gpu, SensorKind.SmallData, "GPU Memory Total"), "MB"))]);
        HwCard("ram", "PAMIĘĆ RAM", [("W użyciu", F(Get(DeviceKind.Memory, SensorKind.Data, "Memory Used"), "GB")),
            ("Wolne", F(Get(DeviceKind.Memory, SensorKind.Data, "Memory Available"), "GB"))]);
        foreach (var disk in sensors.Where(s => s.Type == SensorKind.Load && s.Name == "Used Space"))
            HwCard(disk.DeviceId, "DYSK", [("Model", disk.Device), ("Zajęte", F(disk.Value, "%")),
                ("Temperatura", F(sensors.FirstOrDefault(s => s.DeviceId == disk.DeviceId && s.Type == SensorKind.Temperature)?.Value, "°C"))]);
    }

    // karta w dwóch kolumnach; przy odświeżaniu wymienia tylko wiersze
    private void HwCard(string key, string title, IEnumerable<(string Name, string Value)> values)
    {
        if (!_hwRows.TryGetValue(key, out var rows))
        {
            rows = new StackPanel();
            var box = new StackPanel { Spacing = 8 };
            box.Children.Add(Label(title, 12, 0.5));
            box.Children.Add(rows);
            var index = _hwRows.Count;
            if (index % 2 == 0) _hw!.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Place(_hw!, Card(box), index % 2, index / 2);
            _hwRows[key] = rows;
        }
        rows.Children.Clear();
        foreach (var (name, value) in values)
        {
            var text = Label(value, 14);
            text.MaxWidth = 420;
            Row(rows, name, text);
        }
    }
}
