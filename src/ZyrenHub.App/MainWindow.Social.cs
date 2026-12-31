using System.Net;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Serilog;
using Windows.ApplicationModel.DataTransfer;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.DataProtection;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private readonly SocialClient _social = new();
    private readonly DispatcherTimer _socialTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private string? _playing;
    private Friend? _chatWith;
    private List<Friend> _friends = new();
    private StackPanel? _friendList, _chatLines;
    private ScrollViewer? _chatScroll;
    private TextBlock? _socialNote, _chatStatus;
    private Grid? _friendStage;
    private TextBox? _friendFilter;
    private string _myName = "", _myCode = "", _listDrawn = "";
    private long _shownMessage;
    private int _socialTick;
    private bool _socialBusy;
    private long _lastIncoming = -1;
    private HttpListener? _login;

    private static string SessionFile => Path.Combine(App.DataDir, "social.dat");

    private async void StartSocial()
    {
        // token odświeżania zapisujemy zaszyfrowany dla konta Windows
        _social.TokenChanged += () => _ = SaveSessionAsync(_social.RefreshToken);
        _socialTimer.Tick += async (_, _) => await PollSocialAsync();
        try
        {
            if (File.Exists(SessionFile))
            {
                var clear = await new DataProtectionProvider().UnprotectAsync(CryptographicBuffer.CreateFromByteArray(await File.ReadAllBytesAsync(SessionFile)));
                await _social.ResumeAsync(CryptographicBuffer.ConvertBinaryToString(BinaryStringEncoding.Utf8, clear));
            }
        }
        catch (Exception ex) { Log.Warning(ex, "Nie przywrócono logowania"); }
        _socialTimer.Start();
        UpdateAccount();
        if (_social.SignedIn) await SocialAsync(LoadFriendsAsync);
        if (_social.SignedIn && _page == "friends") RebuildFriends();
    }

    private async Task SaveSessionAsync(string token)
    {
        try
        {
            if (token == "") { File.Delete(SessionFile); return; }
            var secret = await new DataProtectionProvider("LOCAL=user").ProtectAsync(CryptographicBuffer.ConvertStringToBinary(token, BinaryStringEncoding.Utf8));
            CryptographicBuffer.CopyToByteArray(secret, out var bytes);
            await File.WriteAllBytesAsync(SessionFile, bytes);
        }
        catch (Exception ex) { Log.Warning(ex, "Nie zapisano logowania"); }
    }

    private async Task SignInAsync(Button button)
    {
        button.Content = "Dokończ logowanie w przeglądarce…";
        try
        {
            _login?.Close();
            var listener = _login = new HttpListener();
            listener.Prefixes.Add("http://127.0.0.1:53682/");
            listener.Start();
            var verifier = SocialClient.NewVerifier();
            OpenAsUser(SocialClient.LoginUrl(verifier));
            var deadline = Task.Delay(TimeSpan.FromMinutes(3));
            while (true)
            {
                var waiting = listener.GetContextAsync();
                if (await Task.WhenAny(waiting, deadline) == deadline) throw new TimeoutException("Minął czas na logowanie");
                var context = await waiting;
                if (context.Request.Url?.AbsolutePath != "/callback") { context.Response.StatusCode = 404; context.Response.Close(); continue; }
                var code = context.Request.QueryString["code"];
                var page = System.Text.Encoding.UTF8.GetBytes("<meta charset=utf-8><body style='background:#0d0b14;color:#eee;font-family:sans-serif;text-align:center;padding-top:20vh'><h2>"
                    + (code is null ? "Logowanie nieudane" : "Zalogowano. Wróć do Zyren Hub.") + "</h2>");
                context.Response.ContentType = "text/html";
                await context.Response.OutputStream.WriteAsync(page);
                context.Response.Close();
                if (code is null) throw new InvalidOperationException(context.Request.QueryString["error_description"] ?? "Discord odrzucił logowanie");
                await _social.SignInAsync(code, verifier);
                break;
            }
            listener.Close();
            BringToFront();
            await SocialAsync(LoadFriendsAsync);
            if (_page == "friends") RebuildFriends();
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Logowanie");
            _login?.Close();
            button.Content = "Nie udało się, spróbuj ponownie";
        }
    }

    private void RebuildFriends()
    {
        Body.Children.Clear();
        _values.Clear();
        ShowFriends();
    }

    private void CopyCode()
    {
        var data = new DataPackage();
        data.SetText(_myCode);
        Clipboard.SetContent(data);
    }

    private async Task LoadFriendsAsync()
    {
        var (name, code, friends) = await _social.OverviewAsync();
        (_myName, _myCode, _friends) = (name, code, friends);
        DrawFriends();
        UpdateAccount();
    }

    private static string Status(Friend f) => !f.Accepted ? (f.Incoming ? "chce Cię dodać" : "czeka na akceptację")
        : !f.Online ? "offline" : f.Playing is { Length: > 0 } game ? $"gra w {game}" : "online";

    private UIElement Face(Friend friend, double size)
    {
        var box = new Grid { Width = size, Height = size };
        var face = new PersonPicture { Width = size, Height = size, DisplayName = friend.Name };
        if (Uri.TryCreate(friend.Avatar, UriKind.Absolute, out var avatar)) face.ProfilePicture = new BitmapImage(avatar);
        box.Children.Add(face);
        // kropka stanu w rogu awatara
        box.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
        {
            Width = size * 0.3, Height = size * 0.3, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Stroke = Brush(255, 20, 17, 30), StrokeThickness = 2,
            Fill = !friend.Online ? Brush(255, 110, 108, 120) : friend.Playing is { Length: > 0 } ? Brush(255, 155, 123, 247) : Brush(255, 70, 210, 130)
        });
        return box;
    }

    private async Task OpenChatAsync(Friend friend)
    {
        if (_friendStage is null) return;
        _chatWith = friend;
        _shownMessage = 0;
        _friendStage.Children.Clear();
        _friendStage.RowDefinitions.Clear();
        _friendStage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _friendStage.RowDefinitions.Add(new RowDefinition());
        _friendStage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _friendStage.RowSpacing = 12;

        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        var back = new Button { Content = "‹", Width = 38, Height = 38, Padding = new Thickness(0), FontSize = 20 };
        back.Click += (_, _) => { _chatWith = null; _listDrawn = "-"; DrawFriends(); };
        head.Children.Add(back);
        head.Children.Add(Face(friend, 40));
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        who.Children.Add(Label(friend.Name, 17));
        _chatStatus = Label(Status(friend), 12, 0.55);
        who.Children.Add(_chatStatus);
        head.Children.Add(who);
        Place(_friendStage, head, 0);

        _chatLines = new StackPanel { Spacing = 6 };
        _chatScroll = new ScrollViewer { Content = _chatLines };
        Place(_friendStage, _chatScroll, 0, 1);

        var input = new Grid { ColumnSpacing = 8 };
        input.ColumnDefinitions.Add(new ColumnDefinition());
        input.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var message = new TextBox { PlaceholderText = $"Napisz do {friend.Name}", MaxWidth = 4000, MaxLength = 2000, CornerRadius = new CornerRadius(20), Padding = new Thickness(16, 10, 16, 8), HorizontalAlignment = HorizontalAlignment.Stretch };
        var send = new Button { Content = "↑", Width = 40, Height = 40, Padding = new Thickness(0), FontSize = 18, Style = (Style)Application.Current.Resources["AccentButtonStyle"], CornerRadius = new CornerRadius(20) };
        async Task SendAsync()
        {
            var text = message.Text.Trim();
            if (text == "") return;
            message.Text = "";
            if (!await SocialAsync(async () => { await _social.SendMessageAsync(friend.Id, text); await LoadChatAsync(); }))
            {
                message.Text = text;
                message.PlaceholderText = "Nie wysłano, spróbuj ponownie";
            }
        }
        send.Click += async (_, _) => await SendAsync();
        message.KeyDown += async (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) await SendAsync(); };
        Place(input, message, 0);
        Place(input, send, 1);
        Place(_friendStage, input, 0, 2);
        Animate(_friendStage, "Opacity", 0, 1, 250);
        _listDrawn = "-";
        DrawFriends();
        await SocialAsync(LoadChatAsync);
        message.Focus(FocusState.Programmatic);
    }

    private async Task LoadChatAsync()
    {
        if (_chatWith is not { } friend || _chatLines is not { } lines) return;
        var messages = await _social.ChatAsync(friend.Id);
        if (_chatWith?.Id != friend.Id || _chatLines != lines) return;
        // dokładamy tylko nowe dymki, każdy wjeżdża od dołu
        var fresh = messages.Where(m => m.Id > _shownMessage).ToList();
        if (fresh.Count == 0) return;
        _shownMessage = fresh[^1].Id;
        foreach (var message in fresh)
        {
            var own = message.Sender == _social.UserId;
            var bubble = new StackPanel { Spacing = 2 };
            var body = Label(message.Body, 14);
            body.IsTextSelectionEnabled = true;
            bubble.Children.Add(body);
            bubble.Children.Add(Label(message.Created.ToLocalTime().ToString("HH:mm"), 10, 0.5));
            var shift = new TranslateTransform();
            var border = new Border
            {
                Child = bubble, MaxWidth = 480, Padding = new Thickness(14, 8, 14, 8), CornerRadius = new CornerRadius(20), RenderTransform = shift,
                Background = own ? Brush(170, AccentColor.R, AccentColor.G, AccentColor.B) : Brush(34, 255, 255, 255),
                HorizontalAlignment = own ? HorizontalAlignment.Right : HorizontalAlignment.Left
            };
            border.Loaded += (_, _) => { Animate(shift, "Y", 16, 0, 280); Animate(border, "Opacity", 0, 1, 220); };
            lines.Children.Add(border);
        }
        _chatScroll!.UpdateLayout();
        _chatScroll.ChangeView(null, _chatScroll.ScrollableHeight, null);
    }

    private async Task<bool> SocialAsync(Func<Task> run)
    {
        try
        {
            if (_socialNote is not null) _socialNote.Text = "";
            await run();
            return true;
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Znajomi");
            if (_socialNote is not null) _socialNote.Text = ex.Message;
            return false;
        }
    }

    // co 4 s czat, co 12 s lista, co 24 s nasz status i powiadomienia o nowych wiadomościach
    private async Task PollSocialAsync()
    {
        if (_socialBusy || !_social.SignedIn) return;
        _socialBusy = true;
        try
        {
            var tick = _socialTick++;
            UpdateAccount();
            var open = _page == "friends" && AppWindow.IsVisible;
            if (open) await LoadChatAsync();
            if (open && tick % 3 == 0) await LoadFriendsAsync();
            if (tick % 6 == 0)
            {
                await _social.HeartbeatAsync(_settings.ShareActivity ? _playing : null);
                var incoming = await _social.IncomingAsync(Math.Max(0, _lastIncoming));
                if (incoming.Count > 0)
                {
                    // przy pierwszym odczycie tylko zapamiętujemy, żeby nie powiadamiać o starych
                    if (_lastIncoming >= 0 && !open) _tray?.Notify("Zyren Hub", "Masz nową wiadomość od znajomego");
                    _lastIncoming = incoming[^1].Id;
                }
                else if (_lastIncoming < 0) _lastIncoming = 0;
            }
        }
        catch (Exception ex) { Log.Debug(ex, "Odświeżanie znajomych"); }
        finally { _socialBusy = false; }
    }
}
