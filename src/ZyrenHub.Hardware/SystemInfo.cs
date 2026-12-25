using System.Management;

namespace ZyrenHub.Hardware;

public static class SystemInfo
{
    public static string Memory() => Query(@"root\cimv2", "SELECT BankLabel,Manufacturer,Capacity,Speed FROM Win32_PhysicalMemory",
        o => $"{o["BankLabel"]}: {Convert.ToUInt64(o["Capacity"]) >> 30} GB, {o["Speed"]} MT/s, {o["Manufacturer"]}");

    public static string Disks() => Query(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName,HealthStatus FROM MSFT_PhysicalDisk",
        o => $"{o["FriendlyName"]}: " + Convert.ToInt32(o["HealthStatus"]) switch { 0 => "sprawny", 1 => "ostrzeżenie", 2 => "uszkodzony", _ => "stan nieznany" });

    public static string DeviceProblems() => Query(@"root\cimv2", "SELECT Name,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0",
        o => $"{o["Name"]} (kod {o["ConfigManagerErrorCode"]})");

    public static string Drivers() => Query(@"root\cimv2",
        "SELECT DeviceName,DriverVersion,DriverProviderName FROM Win32_PnPSignedDriver WHERE DeviceName IS NOT NULL",
        o => o["DriverProviderName"] as string == "Microsoft" ? null : $"{o["DeviceName"]}: {o["DriverVersion"]}");

    private static string Query(string scope, string query, Func<ManagementBaseObject, string?> map)
    {
        try
        {
            using var search = new ManagementObjectSearcher(scope, query);
            using var results = search.Get();
            var lines = results.Cast<ManagementBaseObject>().Select(map).OfType<string>().Distinct().ToList();
            return lines.Count == 0 ? "Brak pozycji." : string.Join("\n", lines);
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return "Brak dostępu. Spróbuj uruchomić jako administrator.";
        }
    }
}
