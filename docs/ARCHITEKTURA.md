# Zyren Hub – analiza i architektura

## 1. Analiza
To kilka produktów w jednym. Kolejność: szkielet → czujniki → sesje gier → reszta. Największe ryzyka to sterownik czujników, pomiar FPS i nakładka.

## 2. Stos
| Wybór | Dlaczego | Ograniczenie |
|---|---|---|
| .NET 10 LTS, C# | wsparcie długoterminowe, dostęp do Win32 | runtime w paczce zwiększa rozmiar |
| WinUI 3 (Windows App SDK 2.7) | natywny Acrylic/Mica, Composition | słabsze narzędzia niż WPF |
| SQLite (Microsoft.Data.Sqlite + Dapper) | lekkie, lokalne | jeden zapisujący naraz |
| LibreHardwareMonitorLib 0.9.6 | Intel/AMD/NVIDIA | część czujników wymaga sterownika PawnIO i admina |
| PresentMon | FPS z ETW, bez wstrzykiwania | admin lub grupa „Performance Log Users” |
| Serilog, CommunityToolkit.Mvvm, LiveCharts2 | logi, MVVM, wykresy | LiveCharts2 sprawdzić wydajnościowo |

## 3. Architektura i solution
- `App` – WinUI, widoki, zasobnik
- `Core` – modele, interfejsy, logika (bez zależności od Windows)
- `Data` – SQLite, migracje (etap 3)
- `Hardware` – czujniki (etap 2)
- `Games` – biblioteka, wykrywanie, sesje (etap 3)
- `Service` – opcjonalny proces z uprawnieniami admina dla czujników i PresentMon, IPC przez named pipe z ACL (etap 2/4)

Zależności: App → Hardware/Games/Data → Core. Moduły nie znają siebie nawzajem; komunikacja przez interfejsy i zdarzenia z Core.
Silnik w tle działa w procesie aplikacji (tray). UI nigdy nie działa jako admin.

| Moduł | Zależy od |
|---|---|
| Dashboard | Hardware, Games, Data |
| Performance, Overlay | Hardware, PresentMon |
| Library, Statystyki | Games, Data |
| Booster, Narzędzia, Diagnostyka | Windows API, Hardware, Data |
| Benchmark | własne testy, PresentMon, Data |
| Discord | Games (zdarzenia sesji) |

## 4. Baza (czas w UTC)
- `Game(id, name, source, install_path, cover_path, favorite, launch_args)`
- `GameProcess(game_id, exe_path, role)` – role: main / launcher / helper
- `Session(id, game_id, start, end, end_reason, edited)`
- `Sample(session_id, ts, metric, value)` – surowe 1 Hz, po 30 dniach agregowane
- `Benchmark(id, type, started, score, conditions_json, app_version)`
- `OptimizationChange(id, key, old_value, new_value, applied, reverted)`
- `Setting(key, value)`, `SchemaVersion(version)`

## 5. Monitoring i wykrywanie gier
- Czujniki: `ISensorProvider`; każdy odczyt to wartość **lub powód braku**. 1 s przy widocznym oknie, 5 s w tle, stop gdy nikt nie słucha.
- Instalacje: Steam (`libraryfolders.vdf`, `appmanifest`), Epic (manifesty), GOG (rejestr), ręczne.
- Start/stop procesów: zdarzenia WMI + okresowe uzgadnianie.
- Jedna sesja na grę: procesy mapowane na `game_id`; FiveM ma pierwszeństwo przed GTA V uruchomionym pod nim. Koniec po 30 s bez procesów głównych.
- Po awarii sesja zamykana na ostatnim zapisanym „heartbeat”.

## 6. Liquid Glass
WinUI nie odwzorowuje refrakcji Apple. Robimy: DesktopAcrylicBackdrop okna, półprzezroczyste karty, jasna krawędź 1 px, promienie 8/16, animacje Composition. Bez rozmycia na każdej karcie (koszt GPU). Przy wyłączonej przezroczystości lub na baterii system daje kolor pełny.

## 7. Etapy
1. Fundament, nawigacja, design system
2. Czujniki, Dashboard, Hardware Center
3. Baza, biblioteka, sesje, tray
4. Performance Center (PresentMon), statystyki
5. Booster, narzędzia, diagnostyka
6. Benchmark Lab, Discord (OAuth2 z PKCE, bez sekretu w kliencie; Rich Presence przez lokalne IPC)
7. Overlay
8. Instalator, podpis kodu, aktualizacje z rollbackiem, strona

## 8. Ryzyka
- Anti-cheat: żadnych hooków ani wstrzykiwania. Nakładka jako zwykłe okno, więc nie działa w exclusive fullscreen; zgodności nie gwarantujemy.
- PawnIO: instalacja tylko za zgodą użytkownika; bez niego część danych „niedostępna”.
- PresentMon może nie widzieć części gier – pokazujemy brak danych.
- Niepodpisany instalator wywoła SmartScreen.
- Sprawdzić licencje (LHM: MPL 2.0; PawnIO, LiveCharts2) przed wydaniem.
