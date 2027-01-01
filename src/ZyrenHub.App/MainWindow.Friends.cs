using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ZyrenHub.Core;

namespace ZyrenHub.App;

// ekran znajomych (lista na całą szerokość) i karta konta pod menu
public sealed partial class MainWindow
{
    private int _friendTab;

    private void ShowFriends()
    {
        _friendList = null;
        _friendStage = null;
        _chatLines = null;
        _chatWith = null;
        _listDrawn = "";
        if (!_social.SignedIn)
        {
            var box = new StackPanel { Spacing = 14, Padding = new Thickness(40) };
            box.Children.Add(Label("Graj razem ze znajomymi", 26));
            var login = Chip("Zaloguj przez Discorda", true);
            login.Click += async (_, _) => { await SignInAsync(login); if (_social.SignedIn && _page == "friends") RebuildFriends(); };
            box.Children.Add(login);
            Body.Children.Add(Card(box));
            return;
        }

        var layout = new Grid { ColumnSpacing = 14, Height = Math.Max(460, Root.ActualHeight - 245) };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        layout.ColumnDefinitions.Add(new ColumnDefinition());

        var side = new Grid { RowSpacing = 12 };
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition());

        var head = new Grid { ColumnSpacing = 8 };
        head.ColumnDefinitions.Add(new ColumnDefinition());
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Label("Znajomi", 20);
        title.VerticalAlignment = VerticalAlignment.Center;
        Place(head, title, 0);

        var code = new TextBox { PlaceholderText = "Kod znajomego", MaxLength = 8, MinWidth = 220 };
        var send = Chip("Wyślij zaproszenie", true);
        var note = Label("", 12, 0.7);
        send.Click += async (_, _) =>
        {
            _socialNote = note;
            if (await SocialAsync(async () => { await _social.AddFriendAsync(code.Text.Trim()); await LoadFriendsAsync(); }))
            {
                code.Text = "";
                note.Text = "Zaproszenie wysłane";
            }
        };
        var form = new StackPanel { Spacing = 10 };
        form.Children.Add(code);
        form.Children.Add(send);
        form.Children.Add(note);
        var add = Round("\uE8FA", "Dodaj znajomego");
        add.Flyout = new Flyout { Content = form };
        Place(head, add, 1);

        _friendFilter = new TextBox { PlaceholderText = "Szukaj", MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch, Visibility = Visibility.Collapsed };
        _friendFilter.TextChanged += (_, _) => DrawFriends();
        var search = Round("\uE721", "Szukaj");
        search.Click += (_, _) =>
        {
            var open = _friendFilter.Visibility == Visibility.Collapsed;
            _friendFilter.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (open) _friendFilter.Focus(FocusState.Programmatic); else _friendFilter.Text = "";
        };
        Place(head, search, 2);

        var top = new StackPanel { Spacing = 10 };
        top.Children.Add(head);
        top.Children.Add(_friendFilter);
        Place(side, top, 0);
        _friendList = new StackPanel { Spacing = 2 };
        Place(side, new ScrollViewer { Content = _friendList }, 0, 1);
        Place(layout, new Border { Style = (Style)Application.Current.Resources["GlassCard"], Padding = new Thickness(16), Child = side }, 0);

        _friendStage = new Grid();
        Place(layout, new Border { Style = (Style)Application.Current.Resources["GlassCard"], Padding = new Thickness(20), Child = _friendStage }, 1);
        Body.Children.Add(layout);
        DrawFriends();
        _ = SocialAsync(LoadFriendsAsync);
    }

    private static Button Round(string glyph, string name)
    {
        var button = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 16 }, Width = 40, Height = 40, Padding = new Thickness(0) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
        return button;
    }

    private static Button Chip(string text, bool accent)
    {
        var button = new Button { Content = text, CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 8, 18, 8) };
        if (accent) button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
        button.CornerRadius = new CornerRadius(18);
        return button;
    }

    private void DrawFriends()
    {
        if (_friendList is null || _friendStage is null || _page != "friends") return;
        if (_chatWith is { } open)
        {
            if (_friends.FirstOrDefault(f => f.Id == open.Id) is { } current && _chatStatus is not null) _chatStatus.Text = Status(current);
        }
        else if (_friendStage.Children.FirstOrDefault() is not TextBlock)
        {
            _chatLines = null;
            _friendStage.Children.Clear();
            _friendStage.RowDefinitions.Clear();
            var hint = Label("Wybierz znajomego, żeby napisać", 15, 0.45);
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            hint.VerticalAlignment = VerticalAlignment.Center;
            _friendStage.Children.Add(hint);
        }
        var filter = _friendFilter?.Text.Trim() ?? "";
        var key = $"{filter}|{_friendTab}|{_chatWith?.Id}|{string.Join("|", _friends.Select(f => $"{f.Id}{f.Name}{f.Online}{f.Playing}{f.Accepted}"))}";
        if (key == _listDrawn) return;
        _listDrawn = key;
        _friendList.Children.Clear();
        var shown = _friends.Where(f => f.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
        var invites = shown.Where(f => !f.Accepted).ToList();
        if (invites.Count > 0)
        {
            var toggle = Chip($"Zaproszenia do znajomych  ({invites.Count})  {(_friendTab == 1 ? "⌄" : "›")}", false);
            toggle.HorizontalAlignment = HorizontalAlignment.Stretch;
            toggle.Click += (_, _) => { _friendTab = _friendTab == 1 ? 0 : 1; DrawFriends(); };
            _friendList.Children.Add(toggle);
            if (_friendTab == 1) foreach (var invite in invites) _friendList.Children.Add(FriendRow(invite));
        }
        foreach (var friend in shown.Where(f => f.Accepted).OrderByDescending(f => f.Online).ThenBy(f => f.Name)) _friendList.Children.Add(FriendRow(friend));
        if (_friends.Count == 0) _friendList.Children.Add(Label("Dodaj znajomego ikoną u góry.", 13, 0.55));
    }

    private FrameworkElement FriendRow(Friend friend)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Place(row, (FrameworkElement)Face(friend, 40), 0);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Label(friend.Name, 14, friend.Online || !friend.Accepted ? 1 : 0.45));
        text.Children.Add(Label(Status(friend), 12, friend.Online ? 0.6 : 0.4));
        Place(row, text, 1);
        if (!friend.Accepted && friend.Incoming)
        {
            var accept = Round("\uE73E", "Akceptuj");
            accept.Click += async (_, _) => await SocialAsync(async () => { await _social.AcceptAsync(friend.Id); await LoadFriendsAsync(); });
            Place(row, accept, 2);
        }
        var remove = new MenuFlyoutItem { Text = friend.Accepted ? "Usuń ze znajomych" : "Odrzuć zaproszenie" };
        remove.Click += async (_, _) => await SocialAsync(async () =>
        {
            await _social.RemoveAsync(friend.Id);
            if (_chatWith?.Id == friend.Id) _chatWith = null;
            await LoadFriendsAsync();
        });
        var menu = new MenuFlyout();
        menu.Items.Add(remove);
        var button = new Button
        {
            Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(8, 6, 8, 6), BorderThickness = new Thickness(0), ContextFlyout = menu,
            Background = Brush((byte)(_chatWith?.Id == friend.Id ? 30 : 0), 255, 255, 255)
        };
        button.Click += async (_, _) => { if (friend.Accepted) await OpenChatAsync(friend); };
        return button;
    }

    private string _accountDrawn = "-";

    private void UpdateAccount()
    {
        var state = !_social.SignedIn ? "" : $"{_myName}|{_myCode}|{_social.Avatar}|{_playing}|{_settings.ShareActivity}";
        if (state == _accountDrawn) return;
        _accountDrawn = state;
        var name = !_social.SignedIn ? "Zaloguj się" : _myName == "" ? "Twoje konto" : _myName;
        var me = new Friend(_social.UserId, name, _social.Avatar, _playing, DateTimeOffset.UtcNow, true, false);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.Add(Face(me, 38));
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Label(name, 13));
        text.Children.Add(Label(!_social.SignedIn ? "przez Discorda" : _playing is { Length: > 0 } game ? $"gra w {game}" : "online", 11, 0.55));
        row.Children.Add(text);
        var button = new Button { Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(8), BorderThickness = new Thickness(0), Background = Brush(0, 0, 0, 0), CornerRadius = new CornerRadius(18) };
        if (!_social.SignedIn) button.Click += (_, _) => Navigate("friends");
        else
        {
            var panel = new StackPanel { Spacing = 4, Width = 230 };
            var flyout = new Flyout { Content = panel, Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Top };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(6, 0, 0, 8) };
            head.Children.Add(Face(me, 38));
            var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            who.Children.Add(Label(name, 14));
            who.Children.Add(Label($"Kod {_myCode}", 11, 0.55));
            head.Children.Add(who);
            panel.Children.Add(head);
            Button Item(string glyph, string text, Action run)
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
                line.Children.Add(new FontIcon { Glyph = glyph, FontSize = 14 });
                line.Children.Add(Label(text, 13));
                var item = new Button { Content = line, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Background = Brush(0, 0, 0, 0), BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(8) };
                item.Click += (_, _) => run();
                panel.Children.Add(item);
                return item;
            }
            void Go(string page) { flyout.Hide(); Navigate(page); }
            Item("\uE713", "Ustawienia", () => Go("settings"));
            Item("\uE716", "Znajomi", () => Go("friends"));
            Item("\uE9D2", "Twoje statystyki", () => Go("statistics"));
            Item("\uE81C", "Punkt przywracania", () => Go("backups"));
            Item("\uE8C8", "Kopiuj kod znajomego", CopyCode);
            var share = new ToggleSwitch { Header = "Pokazuj, w co gram", OnContent = "", OffContent = "", IsOn = _settings.ShareActivity, Margin = new Thickness(10, 6, 0, 0) };
            share.Toggled += (_, _) => Save(_settings with { ShareActivity = share.IsOn });
            panel.Children.Add(share);
            var logout = Item("\uF3B1", "Wyloguj się", async () =>
            {
                flyout.Hide();
                await SocialAsync(() => _social.HeartbeatAsync(null));
                _social.SignOut();
                _lastIncoming = -1;
                _friends.Clear();
                _myName = _myCode = "";
                UpdateAccount();
                if (_page == "friends") RebuildFriends();
            });
            logout.Foreground = Brush(255, 232, 110, 120);
            button.Flyout = flyout;
        }
        Account.Child = button;
    }
}
