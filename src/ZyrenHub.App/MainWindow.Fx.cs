using System.Diagnostics;
using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Serilog;
using Windows.Graphics.Imaging;
using ZyrenHub.Core;
using ZyrenHub.Games;
using Shapes = Microsoft.UI.Xaml.Shapes;

namespace ZyrenHub.App;

// efekty wizualne: kontynuuj granie, kolory z okładki, najechanie, płynne liczby, szkielety, ekran startowy
public sealed partial class MainWindow
{
    private Grid? _continue;
    private string _continueKey = "";
    private string _tintGame = "";

    private void FillContinue()
    {
        if (_db is null || _continue is null) return;
        var sessions = _db.Sessions();
        var game = sessions.OrderByDescending(s => s.End)
            .Select(s => _games.FirstOrDefault(g => g.Id == s.GameId))
            .FirstOrDefault(g => g is not null && !_settings.HiddenGames.Contains(g.Id));
        if (game is null) { _continue.Visibility = Visibility.Collapsed; return; }
        var total = new TimeSpan(sessions.Where(s => s.GameId == game.Id).Sum(s => (s.End - s.Start).Ticks));
        var key = $"{game.Id}|{Time(total)}";
        if (key == _continueKey) return;
        _continueKey = key;

        var banner = new Grid { Height = 240 };
        var art = new Grid { HorizontalAlignment = HorizontalAlignment.Right };
        banner.Children.Add(art);
        var text = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(32, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        text.Children.Add(Label("KONTYNUUJ GRANIE", 12, 0.6));
        var name = Label(game.Name, 34);
        name.FontFamily = new FontFamily("Bahnschrift");
        name.MaxWidth = 520;
        text.Children.Add(name);
        text.Children.Add(Label($"Czas gry: {Time(total)}", 14, 0.7));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 8, 0, 0) };
        if (Launch.Target(game) is { } target) buttons.Children.Add(PlayButton(game, target));
        var more = new Button { Content = "Szczegóły" };
        more.Click += (_, _) => { Navigate("library"); ShowGame(game); };
        buttons.Children.Add(more);
        text.Children.Add(buttons);
        banner.Children.Add(text);

        _continue.Children.Clear();
        _continue.Children.Add(new Border { CornerRadius = new CornerRadius(24), Background = Brush(255, 28, 23, 48), BorderBrush = Brush(50, 185, 164, 255), BorderThickness = new Thickness(1), Child = banner });
        _continue.Visibility = Visibility.Visible;
        LoadBanner(game, art);
    }

    // grafika po prawej w całości (bez przycinania), z miękkim przejściem od lewej
    private async void LoadBanner(Game game, Grid art)
    {
        try
        {
            var appId = game.Id.StartsWith("steam:") ? game.Id["steam:".Length..] : game.Name == "FiveM" ? "271590" : await SteamIdAsync(game.Name);
            if (appId is null || await SteamArtAsync(appId, "library_hero", "header") is not { } url) return;
            var image = new Image { Height = 238, Stretch = Stretch.Uniform, Source = new BitmapImage(new Uri(url)) };
            art.Children.Add(image);
            var shade = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(0.75, 0) };
            shade.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, 28, 23, 48), Offset = 0 });
            shade.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(150, 28, 23, 48), Offset = 0.45 });
            shade.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, 28, 23, 48), Offset = 1 });
            art.Children.Add(new Shapes.Rectangle { Fill = shade });
            image.ImageOpened += (_, _) => Animate(art, "Opacity", 0, 1, 500);
        }
        catch (Exception ex) { Log.Warning(ex, "Baner: {Game}", game.Name); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowPos")]
    private static extern bool Raise(nint window, nint after, int x, int y, int cx, int cy, uint flags);

    // chwilowe „zawsze na wierzchu” wyciąga okno przed inne, także przy starcie z zadania
    private void BringToFront()
    {
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Raise(handle, -1, 0, 0, 0, 0, 0x43);
        Raise(handle, -2, 0, 0, 0, 0, 0x43);
        Activate();
    }

    private Button PlayButton(Game game, string target)
    {
        var play = new Button { Content = "▶  Graj", Style = (Style)Application.Current.Resources["AccentButtonStyle"], CornerRadius = new CornerRadius(20), Padding = new Thickness(26, 9, 26, 9) };
        play.Tapped += (_, e) => e.Handled = true;
        play.Click += (_, _) =>
        {
            try { OpenAsUser(target); }
            catch (Exception ex) { Log.Error(ex, "Nie uruchomiono {Game}", game.Name); play.Content = "Nie udało się"; }
        };
        return play;
    }

    private Grid Hover(Game game, Grid cover)
    {
        var frame = new Grid { ScaleTransition = new Vector3Transition(), CenterPoint = new Vector3(90, 135, 0) };
        frame.Children.Add(cover);
        if (Launch.Target(game) is not { } target) return frame;
        var play = PlayButton(game, target);
        play.HorizontalAlignment = HorizontalAlignment.Center;
        play.VerticalAlignment = VerticalAlignment.Bottom;
        play.Margin = new Thickness(0, 0, 0, 16);
        play.Opacity = 0;
        play.OpacityTransition = new ScalarTransition();
        frame.Children.Add(play);
        frame.PointerEntered += (_, _) => { play.Opacity = 1; frame.Scale = new Vector3(1.05f, 1.05f, 1); };
        frame.PointerExited += (_, _) => { play.Opacity = 0; frame.Scale = Vector3.One; };
        return frame;
    }

    private async void TintFromCover(Game game)
    {
        _tintGame = game.Id;
        try
        {
            if (!_covers.TryGetValue(game.Id, out var task)) _covers[game.Id] = task = FindCoverAsync(game);
            if (await task is not { } file) return;
            using var stream = File.OpenRead(file);
            var decoder = await BitmapDecoder.CreateAsync(stream.AsRandomAccessStream());
            var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                new BitmapTransform { ScaledWidth = 16, ScaledHeight = 16 }, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            var pixels = data.DetachPixelData();
            // żywe kolory liczą się mocniej niż szarości
            double r = 0, g = 0, b = 0, sum = 0;
            for (var i = 0; i + 3 < pixels.Length; i += 4)
            {
                var weight = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2])) - Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2])) + 1.0;
                b += pixels[i] * weight; g += pixels[i + 1] * weight; r += pixels[i + 2] * weight; sum += weight;
            }
            if (_page == "game" && _tintGame == game.Id && sum > 0)
                TintGlow(Windows.UI.Color.FromArgb(190, (byte)(r / sum), (byte)(g / sum), (byte)(b / sum)));
        }
        catch (Exception ex) { Log.Warning(ex, "Kolor okładki: {Game}", game.Name); }
    }

    private void TintGlow(Windows.UI.Color? color)
    {
        static RadialGradientBrush Glow(Windows.UI.Color c)
        {
            var brush = new RadialGradientBrush();
            brush.GradientStops.Add(new GradientStop { Color = c, Offset = 0 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, c.R, c.G, c.B), Offset = 1 });
            return brush;
        }
        GlowTop.Fill = Glow(color ?? Windows.UI.Color.FromArgb(0x55, 0x6D, 0x3F, 0xD9));
        GlowBottom.Fill = Glow(color ?? Windows.UI.Color.FromArgb(0x44, 0x40, 0x2A, 0x9E));
        if (color is null) return;
        Animate(GlowTop, "Opacity", 0, 1, 700);
        Animate(GlowBottom, "Opacity", 0, 1, 700);
    }

    // procenty dochodzą do nowej wartości płynnie zamiast przeskakiwać
    private readonly Dictionary<TextBlock, (double From, double To, Stopwatch Clock)> _counts = new();
    private readonly Dictionary<TextBlock, double> _shownValues = new();
    private DispatcherTimer? _counter;

    private void CountTo(TextBlock block, double? value, string fallback)
    {
        if (value is not double to || !block.IsLoaded)
        {
            _counts.Remove(block);
            block.Text = fallback;
            if (value is double v) _shownValues[block] = v; else _shownValues.Remove(block);
            return;
        }
        _counts[block] = (_shownValues.GetValueOrDefault(block, to), to, Stopwatch.StartNew());
        if (_counter is null)
        {
            _counter = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            _counter.Tick += (_, _) =>
            {
                foreach (var (text, count) in _counts.ToList())
                {
                    var step = Math.Min(1, count.Clock.Elapsed.TotalMilliseconds / 600);
                    var now = count.From + (count.To - count.From) * (1 - Math.Pow(1 - step, 3));
                    _shownValues[text] = now;
                    text.Text = step < 1 ? $"{now:0.0} %" : $"{count.To:0.#} %";
                    if (step >= 1) _counts.Remove(text);
                }
                if (_counts.Count == 0) _counter.Stop();
            };
        }
        _counter.Start();
    }

    private static StackPanel Skeleton(int lines)
    {
        var panel = new StackPanel { Spacing = 10, Margin = new Thickness(0, 6, 0, 6) };
        for (var i = 0; i < lines; i++)
        {
            var bar = new Border { Height = 14, Width = i == lines - 1 ? 260 : 520 - i * 60, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(7), Background = Brush(60, 185, 164, 255) };
            bar.Loaded += (_, _) => Animate(bar, "Opacity", 1, 0.3, 800, true);
            panel.Children.Add(bar);
        }
        return panel;
    }

    // trzy wstęgi logo składają się, po czym ekran płynnie znika
    private bool _splash;

    private async void ShowSplash()
    {
        if (_splash) return;
        _splash = true;
        var overlay = new Grid { Background = Brush(255, 9, 7, 14) };
        Grid.SetRowSpan(overlay, 2);
        Grid.SetColumnSpan(overlay, 2);
        var canvas = new Canvas { Width = 1024, Height = 1024 };
        var parts = new (string Data, Windows.UI.Color Color, double From)[]
        {
            ("M318,236 H806 L690,372 H206 L232,304 L268,258 Z", Windows.UI.Color.FromArgb(255, 221, 208, 255), -400),
            ("M628,402 H806 L396,622 H218 Z", Windows.UI.Color.FromArgb(255, 160, 120, 245), 400),
            ("M334,652 H818 L792,720 L756,766 L706,788 H218 Z", Windows.UI.Color.FromArgb(255, 132, 90, 235), -400),
        };
        var story = new Storyboard();
        void Move(DependencyObject target, string property, double from, double to, int delay, int length)
        {
            var animation = new DoubleAnimation
            {
                From = from, To = to, BeginTime = TimeSpan.FromMilliseconds(delay), Duration = new Duration(TimeSpan.FromMilliseconds(length)),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(animation, target);
            Storyboard.SetTargetProperty(animation, property);
            story.Children.Add(animation);
        }
        for (var i = 0; i < parts.Length; i++)
        {
            var shift = new TranslateTransform { X = parts[i].From };
            var path = new Shapes.Path
            {
                Fill = new SolidColorBrush(parts[i].Color), RenderTransform = shift, Opacity = 0,
                Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), parts[i].Data)
            };
            canvas.Children.Add(path);
            Move(shift, "X", parts[i].From, 0, i * 100, 450);
            Move(path, "Opacity", 0, 1, i * 100, 350);
        }
        overlay.Children.Add(new Viewbox { Width = 220, Height = 220, Child = canvas });
        Root.Children.Add(overlay);
        Move(overlay, "Opacity", 1, 0, 1300, 350);
        story.Completed += (_, _) => { Root.Children.Remove(overlay); _splash = false; };
        await Task.Delay(350);
        story.Begin();
    }
}
