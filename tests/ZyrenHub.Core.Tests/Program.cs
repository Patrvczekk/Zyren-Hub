using ZyrenHub.Core;

var failed = 0;
void Check(bool ok, string name) { Console.WriteLine($"{(ok ? "OK  " : "FAIL")} {name}"); if (!ok) failed++; }

var dir = Directory.CreateTempSubdirectory().FullName;
var path = Path.Combine(dir, "sub", "settings.json");
var store = new SettingsStore(path);

Check(store.Load().LastModule == "dashboard", "brak pliku daje domyślne");
store.Save(new AppSettings { LastModule = "hardware" });
store.Save(new AppSettings { LastModule = "library" });
Check(store.Load().LastModule == "library", "zapis i nadpisanie");
File.WriteAllText(path, "{zepsute");
Check(store.Load().LastModule == "dashboard" && File.Exists(path + ".bad"), "uszkodzony plik odłożony");
Check(ModuleCatalog.All.Select(m => m.Id).Distinct().Count() == ModuleCatalog.All.Count, "unikalne id modułów");
Check(ModuleCatalog.Find("nie-ma").Id == "dashboard", "nieznany moduł -> pulpit");

RawSensor S(string id, DeviceKind k, string n, SensorKind t, double? v) => new(id, id, k, n, t, v);
var snap = Snapshot.From([
    S("cpu", DeviceKind.Cpu, "CPU Total", SensorKind.Load, 0),
    S("cpu", DeviceKind.Cpu, "Core (Tctl/Tdie)", SensorKind.Temperature, 0),
    S("igpu", DeviceKind.Gpu, "GPU Memory Total", SensorKind.SmallData, 512),
    S("dgpu", DeviceKind.Gpu, "GPU Memory Total", SensorKind.SmallData, 8192),
]);
Check(snap.CpuLoad.Value == 0, "obciążenie 0% to poprawny odczyt");
Check(snap.CpuTemp.Value is null, "temperatura 0 to brak odczytu");
Check(snap.GpuName == "dgpu", "wybór karty dedykowanej");
Check(Snapshot.From([]).RamLoad.ToString() == "Brak odczytu", "brak czujników");

var five = new Game("fivem", "FiveM", "FiveM", @"C:\FiveM");
var gta = new Game("steam:271590", "Grand Theft Auto V", "Steam", @"C:\GTAV");
var t = new SessionTracker(); var t0 = DateTime.UnixEpoch;
var first = t.Update([five, five, gta], t0);
Check(first.Count == 1 && first[0].GameId == "fivem", "FiveM i GTA V liczone raz");
var later = t.Update([five], t0.AddSeconds(20));
Check(later[0].Id == first[0].Id && (later[0].End - later[0].Start).TotalSeconds == 20, "czas sesji");
Check(t.Update([], t0.AddSeconds(60)).Count == 0, "koniec po 30 s przerwy");
Check(five.Owns(@"C:\FiveM\a\FiveM.exe") && !five.Owns(@"C:\FiveM2\x.exe"), "dopasowanie ścieżki");
Check(Vdf.Values("\"path\"  \"D:\\\\Gry\"", "path").Single() == @"D:\Gry", "odczyt VDF");

var hot = snap with { CpuTemp = new(95, "C") };
Check(Diagnostics.Check(hot).Count == 1 && Diagnostics.Check(snap).Count == 0, "diagnostyka tylko ponad progiem");
var st = Stats.From([new("a", "g", t0, t0.AddHours(1)), new("b", "g", t0, t0.AddHours(3))], t0);
Check(st.Average.TotalHours == 2 && st.Longest.TotalHours == 3, "statystyki sesji");
Check(Stats.From([], t0).Total == TimeSpan.Zero, "statystyki bez danych");
var ms = TimeSpan.FromMilliseconds(100);
Check(SocialClient.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk") == "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", "wyzwanie PKCE");
Check(Benchmarks.CpuMbPerSecond(ms) > 0, "benchmark procesora");
Check(Benchmarks.MemoryGbPerSecond(ms) > 0, "benchmark pamięci");
Check(Benchmarks.DiskWriteMbPerSecond(dir, 4) > 0, "benchmark dysku");

var frame = DiscordPresence.Frame(1, new { a = 1 });
Check(frame[0] == 1 && frame[4] == frame.Length - 8, "ramka Discorda");
Directory.CreateDirectory(Path.GetDirectoryName(path)!);
store.Save(new AppSettings { MinimizeOnClose = true, DiscordAppId = "1" });
Check(store.Load() is { MinimizeOnClose: true, DiscordAppId: "1" }, "zapis nowych ustawień");

var fb = new FrameBuffer();
Check(fb.Stats() is null, "brak klatek = brak FPS");
fb.Add("Application,msBetweenPresents");
for (var i = 0; i < 99; i++) fb.Add("g.exe,10");
fb.Add("g.exe,50"); fb.Add("g.exe,NA");
Check(fb.Stats() is { Frames: 100, Low1Fps: 20 } x && Math.Abs(x.FrameTimeMs - 10.4) < 0.001, "FPS i 1% low");

var epic = Epic.Parse("""{"AppName":"abc","DisplayName":"Gra","InstallLocation":"D:/Gry/Gra"}""");
Check(epic is { Id: "epic:abc", Path: @"D:\Gry\Gra" }, "manifest Epic");
Check(Epic.Parse("{zepsute") is null && Epic.Parse("{}") is null && Epic.Parse("[]") is null, "błędny manifest pomijany");

Check(Launch.Target(new("steam:730", "CS", "Steam", @"C:\x")) == "steam://rungameid/730", "uruchamianie Steam");
Check(Launch.Target(five) == @"C:\FiveM\FiveM.exe" && Launch.Target(new("gog:1", "g", "GOG", @"C:\g")) is null, "FiveM i brak sposobu");

var old = new Session("s", "g", t0, t0.AddHours(1));
var now = t0.AddDays(1);
Check(SessionEdit.WithMinutes(old, 30, now)!.End == t0.AddMinutes(30), "korekta czasu sesji");
Check(SessionEdit.WithMinutes(old, -1, now) is null && !SessionEdit.Allowed(old, old.End), "zła wartość i sesja w toku");

Check(Csv.Line("=1+1", "a,b", 1.5) == "'=1+1,\"a,b\",1.5", "bezpieczny CSV");
Check(Csv.Sessions([old], _ => "Gra").Count() == 2, "eksport sesji");

var pts = Chart.Points([0, 150], 3, 100, 50);
Check(pts[0] == (50, 50) && pts[1] == (100, 0), "punkty wykresu");

var cache = Path.Combine(dir, "steam", "appcache", "librarycache", "730", "abc");
Directory.CreateDirectory(cache);
File.WriteAllText(Path.Combine(cache, "library_600x900.jpg"), "x");
var covers = Path.Combine(dir, "covers");
Check(Covers.Find("steam:730", covers, Path.Combine(dir, "steam"))!.EndsWith("library_600x900.jpg"), "okładka Steam");
var png = Path.Combine(dir, "moja.png"); File.WriteAllText(png, "x");
Covers.Set("steam:730", covers, png);
Check(Covers.Find("steam:730", covers, Path.Combine(dir, "steam"))!.StartsWith(covers), "własna okładka ma pierwszeństwo");

var sizes = Usage.FolderSizes(Path.Combine(dir, "steam"));
Check(sizes.Single() == ("appcache", 1L), "rozmiary folderów");
Check(Usage.Periods([old], t0.AddDays(40)).Month == TimeSpan.Zero, "stare sesje poza miesiącem");

Check(Personalization.Temperature(new(100, "°C"), true) == "212 °F", "stopnie Fahrenheita");
Check(Personalization.Temperature(new(null, "°C"), true) == "Brak odczytu" && Personalization.Find("x").Name == "Fiolet", "brak odczytu i domyślny kolor");

var b1 = new BenchmarkResult(t0, 100, 10, 500, 8);
Check(Compare.Text(b1 with { Cpu = 110 }, b1).Contains("CPU +10%") && Compare.Text(b1, b1 with { Threads = 4 }).StartsWith("Inne"), "porównanie wyników");
Check(Compare.Normalize([0, 0]).Max() == 0 && Compare.Normalize([5, 10])[0] == 50, "skala wykresu");

Check(NetworkCheck.Evaluate([10, 20]) is null && NetworkCheck.Evaluate([10, null]) is not null, "utrata ping");
Check(NetworkCheck.Evaluate([150, 150])!.Title.Contains("opóźnienie"), "wysoki ping");

var plans = PowerPlans.Parse("GUID schematu zasilania: 381b4222-f694-41f0-9685-ff5bb260df2e  (Zrównoważony) *");
Check(plans.Single() is { Name: "Zrównoważony" } && PowerPlans.Parse("błąd").Count == 0, "odczyt planów zasilania");

var cool = new ClockSample(90, 70, 4000);
var throttled = new ClockSample(90, 95, 2000);
Check(Throttling.Check([cool, cool, throttled, throttled, throttled]) is not null && Throttling.Check([cool, cool, cool, cool, cool]) is null, "throttling");

Check(Updates.IsNewer("v0.2.0", new(0, 1, 0)) && !Updates.IsNewer("v0.1.0", new(0, 1, 0)) && !Updates.IsNewer("abc", new(0, 1, 0)), "porównanie wersji");
Check(Updates.ValidRepo("a/b") && !Updates.ValidRepo("a/b/../c"), "nazwa repozytorium");

Directory.Delete(dir, true);
return failed;
