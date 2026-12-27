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
        _friendStage = null;
        _chatLines = null;
        _chatWith = null;
        _listDrawn = "";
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

        var layout = new Grid { ColumnSpacing = 14, Height = Math.Max(460, Root.ActualHeight - 200) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
        layout.ColumnDefinitions.Add(new ColumnDefinition());

        // lewa kolumna: szukanie, lista w grupach, dodawanie
        var side = new Grid { RowSpacing = 10 };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition());
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _friendFilter = new TextBox { PlaceholderText = "Szukaj znajomych", MinWidth = 0, MaxWidth = 400, HorizontalAlignment = HorizontalAlignment.Stretch };
        _friendFilter.TextChanged += (_, _) => DrawFriends();
        Place(side, _friendFilter, 0);
        _friendList = new StackPanel { Spacing = 2 };
        Place(side, new ScrollViewer { Content = _friendList }, 0, 1);
        Place(side, AddFriendButton(), 0, 2);
        Place(layout, new Border { Style = (Style)Application.Current.Resources["GlassCard"], Padding = new Thickness(14), Child = side }, 0);

        _friendStage = new Grid();
        Place(layout, new Border { Style = (Style)Application.Current.Resources["GlassCard"], Padding = new Thickness(20), Child = _friendStage }, 1);
        Body.Children.Add(layout);
        ShowActivity();
        _ = SocialAsync(LoadFriendsAsync);
    }

    private Button AddFriendButton()
    {
        var panel = new StackPanel { Spacing = 10, Width = 280 };
        panel.Children.Add(Label("Twój kod", 12, 0.55));
        var copy = new Button { Content = "Kopiuj kod", HorizontalAlignment = HorizontalAlignment.Stretch };
        copy.Click += (_, _) => { CopyCode(); copy.Content = $"Skopiowano: {_myCode}"; };
        panel.Children.Add(copy);
        var code = new TextBox { PlaceholderText = "Kod znajomego", MinWidth = 0, MaxLength = 8, HorizontalAlignment = HorizontalAlignment.Stretch };
        panel.Children.Add(code);
        var send = new Button { Content = "Wyślij zaproszenie", Style = (Style)Application.Current.Resources["AccentButtonStyle"], HorizontalAlignment = HorizontalAlignment.Stretch };
        var note = Label("", 12, 0.7);
        send.Click += async (_, _) =>
        {
            _socialNote = note;
            if (await SocialAsync(async () => { await _social.AddFriendAsync(code.Text); await LoadFriendsAsync(); }))
            {
                code.Text = "";
                note.Text = "Zaproszenie wysłane";
            }
        };
        panel.Children.Add(send);
        panel.Children.Add(note);
        var logout = new Button { Content = "Wyloguj", HorizontalAlignment = HorizontalAlignment.Stretch };
        logout.Click += async (_, _) =>
        {
            await SocialAsync(() => _social.HeartbeatAsync(null));
            _social.SignOut();
            _lastIncoming = -1;
            RebuildFriends();
        };
        panel.Children.Add(logout);
        return new Button { Content = "+  Dodaj znajomego", Height = 44, HorizontalAlignment = HorizontalAlignment.Stretch, Flyout = new Flyout { Content = panel } };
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

    private void DrawFriends()
    {
        if (_friendList is null || _page != "friends") return;
        var filter = _friendFilter?.Text.Trim() ?? "";
        var key = $"{filter}|{_chatWith?.Id}|{string.Join("|", _friends.Select(f => $"{f.Id}{f.Name}{f.Online}{f.Playing}{f.Accepted}"))}";
        if (key == _listDrawn) return;
        var first = _listDrawn == "";
        _listDrawn = key;
        _friendList.Children.Clear();
        var shown = _friends.Where(f => f.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
        var index = 0;
        foreach (var (title, members) in new[]
        {
            ("ZAPROSZENIA", shown.Where(f => !f.Accepted).ToList()),
            ("W GRZE", shown.Where(f => f.Accepted && f.Online && f.Playing is { Length: > 0 }).ToList()),
            ("ONLINE", shown.Where(f => f.Accepted && f.Online && f.Playing is not { Length: > 0 }).ToList()),
            ("OFFLINE", shown.Where(f => f.Accepted && !f.Online).ToList()),
        })
        {
            if (members.Count == 0) continue;
            var header = Label($"{title}  {members.Count}", 11, 0.45);
            header.Margin = new Thickness(8, 10, 0, 4);
            _friendList.Children.Add(header);
            foreach (var friend in members)
            {
                var row = FriendRow(friend);
                _friendList.Children.Add(row);
                if (first) Animate(row, "Opacity", 0, 1, 250 + 60 * index++);
            }
        }
        if (_friends.Count == 0) _friendList.Children.Add(Label("Nie masz jeszcze znajomych.", 13, 0.55));
        if (_chatWith is null) ShowActivity();
        else if (_friends.FirstOrDefault(f => f.Id == _chatWith.Id) is { } current && _chatStatus is not null) _chatStatus.Text = Status(current);
    }

    private FrameworkElement FriendRow(Friend friend)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Place(row, (FrameworkElement)Face(friend, 38), 0);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Label(friend.Name, 14, friend.Online || !friend.Accepted ? 1 : 0.55));
        var line = Label(Status(friend), 12, 0.55);
        line.TextWrapping = TextWrapping.NoWrap;
        line.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Children.Add(line);
        Place(row, text, 1);
        if (!friend.Accepted && friend.Incoming)
        {
            var accept = new Button { Content = "✓", Width = 36, Height = 36, Padding = new Thickness(0) };
            accept.Click += async (_, _) => await SocialAsync(async () => { await _social.AcceptAsync(friend.Id); await LoadFriendsAsync(); });
            Place(row, accept, 2);
        }

        var menu = new MenuFlyout();
        var remove = new MenuFlyoutItem { Text = friend.Accepted ? "Usuń ze znajomych" : "Odrzuć zaproszenie" };
        remove.Click += async (_, _) => await SocialAsync(async () =>
        {
            await _social.RemoveAsync(friend.Id);
            if (_chatWith?.Id == friend.Id) _chatWith = null;
            await LoadFriendsAsync();
        });
        menu.Items.Add(remove);
        var button = new Button
        {
            Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 6, 8, 6), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(0), ContextFlyout = menu,
            Background = _chatWith?.Id == friend.Id ? Brush(70, AccentColor.R, AccentColor.G, AccentColor.B) : Brush(0, 0, 0, 0)
        };
        button.Click += async (_, _) => { if (friend.Accepted) await OpenChatAsync(friend); };
        Springy(button);
        return button;
    }

    // prawa strona bez otwartego czatu: kto w co gra
    private void ShowActivity()
    {
        if (_friendStage is null) return;
        _chatLines = null;
        _friendStage.Children.Clear();
        _friendStage.RowDefinitions.Clear();
        var panel = new StackPanel { Spacing = 16 };
        panel.Children.Add(Label("Aktywność znajomych", 22));
        var playing = _friends.Where(f => f.Accepted && f.Online && f.Playing is { Length: > 0 }).ToList();
        if (playing.Count == 0)
        {
            var empty = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 70, 0, 0) };
            var title = Label("Nikt teraz nie gra", 18);
            var hint = Label(_myCode == "" ? "" : $"Zaproś kogoś swoim kodem {_myCode}", 13, 0.55);
            title.HorizontalAlignment = hint.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(title);
            empty.Children.Add(hint);
            var copy = new Button { Content = "Kopiuj kod", HorizontalAlignment = HorizontalAlignment.Center };
            copy.Click += (_, _) => { CopyCode(); copy.Content = "Skopiowano"; };
            empty.Children.Add(copy);
            panel.Children.Add(empty);
        }
        else
        {
            var wall = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, ItemWidth = 196, ItemHeight = 340 };
            foreach (var friend in playing)
            {
                var card = new StackPanel { Width = 180, Spacing = 8 };
                card.Children.Add(Art(new Game("friend:" + friend.Playing!.ToLowerInvariant(), friend.Playing!, "", ""), 180, 260));
                var who = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                who.Children.Add(Face(friend, 28));
                var name = Label(friend.Name, 14);
                name.VerticalAlignment = VerticalAlignment.Center;
                who.Children.Add(name);
                card.Children.Add(who);
                card.Tapped += async (_, _) => await OpenChatAsync(friend);
                Lift(card, 0, -6);
                wall.Children.Add(card);
            }
            panel.Children.Add(wall);
        }
        _friendStage.Children.Add(new ScrollViewer { Content = panel });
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
