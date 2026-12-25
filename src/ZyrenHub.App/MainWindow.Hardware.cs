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

    private void ShowHardware(IReadOnlyList<RawSensor> sensors)
    {
        Set("status", "Stan", $"Wykryte urządzenia: {sensors.Select(s => s.DeviceId).Distinct().Count()}");
        foreach (var device in sensors.GroupBy(s => s.DeviceId))
        {
            var readings = device.Where(s => s.Value is not null && s.Name != ""
                && !s.Name.Contains("Thread #") && !s.Name.Contains("Distance to")).ToList();
            if (readings.Count == 0) continue;

            var blocks = new List<string>();
            void Block(SensorKind kind, string title, string unit)
            {
                var lines = readings.Where(s => s.Type == kind).Select(s => $"    {s.Name}: {s.Value:0.#} {unit}").ToList();
                if (lines.Count > 0) blocks.Add($"{title}\n{string.Join("\n", lines)}");
            }
            Block(SensorKind.Temperature, "Temperatury", "°C");
            Block(SensorKind.Load, "Obciążenie", "%");
            Block(SensorKind.Clock, "Taktowanie", "MHz");
            Block(SensorKind.Data, "Dane", "GB");
            Block(SensorKind.SmallData, "Pamięć", "MB");
            if (blocks.Count > 0) SetDevice(device.Key, device.First(), string.Join("\n\n", blocks));
        }
    }

    // rozwijana karta urządzenia; przy odświeżaniu podmienia tylko tekst
    private void SetDevice(string key, RawSensor device, string value)
    {
        if (!_values.TryGetValue(key, out var text))
        {
            text = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            Body.Children.Add(new Expander
            {
                Header = device.Device, Content = text,
                IsExpanded = device.Kind is DeviceKind.Cpu or DeviceKind.Gpu,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(16)
            });
            _values[key] = text;
        }
        text.Text = value;
    }
}
