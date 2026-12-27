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
    private TextBlock? _chatTitle, _socialNote, _myCode;
    private int _socialTick;
    private bool _socialBusy;
    private long _lastIncoming = -1;
    private string _chatDrawn = "";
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

    private void ShowFriends()
    {
        _friendList = null;
        _chatWith = null;
        if (!_social.SignedIn)
        {
            var box = new StackPanel { Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(40) };
            box.Children.Add(Label("Graj razem ze znajomymi", 26));
            box.Children.Add(Label("Zobacz, w co grają, i napisz do nich.", 14, 0.65));
            var login = new Button { Content = "Zaloguj przez Discorda", Style = (Style)Application.Current.Resources["AccentButtonStyle"], CornerRadius = new CornerRadius(22), Padding = new Thickness(28, 12, 28, 12), HorizontalAlignment = HorizontalAlignment.Center };
            login.Click += async (_, _) => await SignInAsync(login);
            box.Children.Add(login);
            Body.Children.Add(Card(box));
            return;
        }

        var layout = new Grid { ColumnSpacing = 16 };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(380) });
        layout.ColumnDefinitions.Add(new ColumnDefinition());

        var left = new StackPanel { Spacing = 12 };
        _myCode = Label("Twój kod: …", 16);
        var copy = new Button { Content = "Kopiuj" };
        copy.Click += (_, _) =>
        {
            var data = new DataPackage();
            data.SetText(_myCode.Tag as string ?? "");
            Clipboard.SetContent(data);
            copy.Content = "Skopiowano";
        };
        var mine = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        _myCode.VerticalAlignment = VerticalAlignment.Center;
        mine.Children.Add(_myCode);
        mine.Children.Add(copy);
        left.Children.Add(mine);
        var add = new TextBox { PlaceholderText = "Kod znajomego", MinWidth = 250, MaxWidth = 250, MaxLength = 8 };
        var addButton = new Button { Content = "Dodaj" };
        addButton.Click += async (_, _) => await SocialAsync(async () =>
        {
            await _social.AddFriendAsync(add.Text);
            add.Text = "";
            await LoadFriendsAsync();
        });
        var addRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        addRow.Children.Add(add);
        addRow.Children.Add(addButton);
        left.Children.Add(addRow);
        _socialNote = Label("", 12, 0.7);
        left.Children.Add(_socialNote);
        _friendList = new StackPanel { Spacing = 4 };
        left.Children.Add(_friendList);
        Row(Section("PRYWATNOŚĆ"), "Pokazuj, w co gram", Switch("Pokazuj, w co gram", _settings.ShareActivity, on => Save(_settings with { ShareActivity = on })));
        var logout = new Button { Content = "Wyloguj" };
        logout.Click += async (_, _) =>
        {
            await SocialAsync(() => _social.HeartbeatAsync(null));
            _social.SignOut();
            _lastIncoming = -1;
            RebuildFriends();
        };
        left.Children.Add(logout);
        Place(layout, new Border { Style = (Style)Application.Current.Resources["GlassCard"], Child = left, VerticalAlignment = VerticalAlignment.Top }, 0);

        var chat = new StackPanel { Spacing = 12 };
        _chatTitle = Label("Wybierz znajomego, aby napisać", 18);
        chat.Children.Add(_chatTitle);
        _chatLines = new StackPanel { Spacing = 8 };
        _chatScroll = new ScrollViewer { Height = 440, Content = _chatLines };
        chat.Children.Add(_chatScroll);
        var message = new TextBox { PlaceholderText = "Napisz wiadomość i wciśnij Enter", MaxWidth = 4000, MaxLength = 2000, HorizontalAlignment = HorizontalAlignment.Stretch };
        message.KeyDown += async (_, e) =>
        {
            if (e.Key != Windows.System.VirtualKey.Enter || _chatWith is not { } friend || string.IsNullOrWhiteSpace(message.Text)) return;
            var text = message.Text.Trim();
            message.Text = "";
            var sent = await SocialAsync(async () => { await _social.SendMessageAsync(friend.Id, text); await LoadChatAsync(); });
            if (!sent) message.Text = text;
        };
        chat.Children.Add(message);
        Place(layout, new Border { Style = (Style)Application.Current.Resources["GlassCard"], Child = chat, VerticalAlignment = VerticalAlignment.Top }, 1);

        // sekcja prywatności idzie pod dwie kolumny
        Body.Children.Insert(0, layout);
        _ = SocialAsync(LoadFriendsAsync);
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

    private async Task LoadFriendsAsync()
    {
        var (_, code, friends) = await _social.OverviewAsync();
        _friends = friends;
        if (_friendList is null || _page != "friends") return;
        _myCode!.Text = $"Twój kod: {code}";
        _myCode.Tag = code;
        _friendList.Children.Clear();
        if (friends.Count == 0) _friendList.Children.Add(Label("Wyślij komuś swój kod albo wpisz jego.", 13, 0.6));
        foreach (var friend in friends) _friendList.Children.Add(FriendRow(friend));
    }

    private UIElement FriendRow(Friend friend)
    {
        var row = new Grid { ColumnSpacing = 10 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var face = new PersonPicture { Width = 36, Height = 36, DisplayName = friend.Name };
        if (Uri.TryCreate(friend.Avatar, UriKind.Absolute, out var avatar)) face.ProfilePicture = new BitmapImage(avatar);
        Place(row, face, 0);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Label(friend.Name, 14));
        var status = !friend.Accepted ? (friend.Incoming ? "chce Cię dodać" : "czeka na akceptację")
            : !friend.Online ? "offline" : friend.Playing is { Length: > 0 } game ? $"gra w {game}" : "online";
        var line = Label(status, 12, 0.65);
        if (friend.Accepted && friend.Online) { line.Foreground = Brush(255, 94, 230, 160); line.Opacity = 1; }
        text.Children.Add(line);
        Place(row, text, 1);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        if (!friend.Accepted && friend.Incoming)
        {
            var accept = new Button { Content = "Przyjmij" };
            accept.Click += async (_, _) => await SocialAsync(async () => { await _social.AcceptAsync(friend.Id); await LoadFriendsAsync(); });
            actions.Children.Add(accept);
        }
        var menu = new MenuFlyout();
        var remove = new MenuFlyoutItem { Text = friend.Accepted ? "Usuń ze znajomych" : "Odrzuć" };
        remove.Click += async (_, _) => await SocialAsync(async () => { await _social.RemoveAsync(friend.Id); if (_chatWith?.Id == friend.Id) _chatWith = null; await LoadFriendsAsync(); });
        menu.Items.Add(remove);
        actions.Children.Add(new Button { Content = "⋯", Flyout = menu });
        Place(row, actions, 2);

        var button = new Button
        {
            Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8), CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(0),
            Background = _chatWith?.Id == friend.Id ? Brush(80, AccentColor.R, AccentColor.G, AccentColor.B) : Brush(0, 0, 0, 0)
        };
        button.Click += async (_, _) =>
        {
            if (!friend.Accepted) return;
            _chatWith = friend;
            _chatDrawn = "";
            _chatTitle!.Text = friend.Name;
            _chatLines!.Children.Clear();
            await SocialAsync(async () => { await LoadChatAsync(); await LoadFriendsAsync(); });
        };
        return button;
    }

    private async Task LoadChatAsync()
    {
        if (_chatWith is not { } friend || _chatLines is null) return;
        var messages = await _social.ChatAsync(friend.Id);
        var key = $"{friend.Id}|{messages.LastOrDefault()?.Id}";
        if (_chatWith?.Id != friend.Id || key == _chatDrawn) return;
        _chatDrawn = key;
        _chatLines.Children.Clear();
        foreach (var message in messages)
        {
            var own = message.Sender == _social.UserId;
            var bubble = new StackPanel { Spacing = 2 };
            var body = Label(message.Body, 14);
            body.IsTextSelectionEnabled = true;
            bubble.Children.Add(body);
            bubble.Children.Add(Label(message.Created.ToLocalTime().ToString("HH:mm"), 10, 0.5));
            _chatLines.Children.Add(new Border
            {
                Child = bubble, MaxWidth = 520, Padding = new Thickness(14, 8, 14, 8), CornerRadius = new CornerRadius(18),
                Background = own ? Brush(140, AccentColor.R, AccentColor.G, AccentColor.B) : Brush(40, 185, 175, 210),
                HorizontalAlignment = own ? HorizontalAlignment.Right : HorizontalAlignment.Left
            });
        }
        _chatScroll!.UpdateLayout();
        _chatScroll.ChangeView(null, _chatScroll.ScrollableHeight, null, true);
    }

    // co 4 s czat, co 12 s lista, co 24 s nasz status i powiadomienia o nowych wiadomościach
    private async Task PollSocialAsync()
    {
        if (_socialBusy || !_social.SignedIn) return;
        _socialBusy = true;
        try
        {
            var tick = _socialTick++;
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
