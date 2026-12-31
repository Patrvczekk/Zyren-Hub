using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ZyrenHub.Core;

namespace ZyrenHub.App;

// ekran znajomych (lista na całą szerokość) i karta konta pod menu
public sealed partial class MainWindow
{
    private int _friendTab;
    private Grid? _friendHome;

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

        _friendHome = new Grid { RowSpacing = 16 };
        _friendHome.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _friendHome.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _friendHome.RowDefinitions.Add(new RowDefinition());

        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        string[] names = ["Wszyscy", "Online", "Zaproszenia"];
        for (var i = 0; i < names.Length; i++)
        {
            var index = i;
            var tab = Chip(names[i], i == _friendTab);
            tab.Click += (_, _) => { _friendTab = index; RebuildFriends(); };
            tabs.Children.Add(tab);
        }
        Place(_friendHome, tabs, 0);

        var bar = new Grid { ColumnSpacing = 10 };
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _friendFilter = new TextBox { PlaceholderText = "Szukaj", CornerRadius = new CornerRadius(18) };
        _friendFilter.TextChanged += (_, _) => DrawFriends();
        var code = new TextBox { PlaceholderText = "Kod znajomego", MaxLength = 8, CornerRadius = new CornerRadius(18) };
        var add = Chip("Dodaj", true);
        _socialNote = Label("", 12, 0.7);
        add.Click += async (_, _) =>
        {
            if (await SocialAsync(async () => { await _social.AddFriendAsync(code.Text.Trim()); await LoadFriendsAsync(); }))
            {
                code.Text = "";
                _socialNote!.Text = "Zaproszenie wysłane";
            }
        };
        Place(bar, _friendFilter, 0);
        Place(bar, code, 1);
        Place(bar, add, 2);
        var top = new StackPanel { Spacing = 6 };
        top.Children.Add(bar);
        top.Children.Add(_socialNote);
        Place(_friendHome, top, 0, 1);

        _friendList = new StackPanel { Spacing = 6 };
        Place(_friendHome, new ScrollViewer { Content = _friendList }, 0, 2);

        _friendStage = new Grid { Height = Math.Max(460, Root.ActualHeight - 200) };
        Body.Children.Add(_friendStage);
        DrawFriends();
        _ = SocialAsync(LoadFriendsAsync);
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
        if (_friendList is null || _friendStage is null || _friendHome is null || _page != "friends") return;
        if (_chatWith is not null)
        {
            if (_friends.FirstOrDefault(f => f.Id == _chatWith.Id) is { } current && _chatStatus is not null) _chatStatus.Text = Status(current);
            return;
        }
        if (!_friendStage.Children.Contains(_friendHome))
        {
            _friendStage.Children.Clear();
            _friendStage.RowDefinitions.Clear();
            _friendStage.Children.Add(_friendHome);
        }
        var filter = _friendFilter?.Text.Trim() ?? "";
        var key = $"{filter}|{_friendTab}|{string.Join("|", _friends.Select(f => $"{f.Id}{f.Name}{f.Online}{f.Playing}{f.Accepted}"))}";
        if (key == _listDrawn) return;
        _listDrawn = key;
        _friendList.Children.Clear();
        var shown = _friends
            .Where(f => f.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .Where(f => _friendTab == 0 || (_friendTab == 1 ? f.Accepted && f.Online : !f.Accepted));
        foreach (var friend in shown) _friendList.Children.Add(FriendRow(friend));
        if (_friendList.Children.Count == 0) _friendList.Children.Add(Label(_friends.Count == 0 ? "Wpisz kod znajomego, żeby wysłać zaproszenie." : "Nikogo tu nie ma.", 14, 0.55));
    }

    private FrameworkElement FriendRow(Friend friend)
    {
        var row = new Grid { ColumnSpacing = 14, Padding = new Thickness(16, 12, 16, 12), CornerRadius = new CornerRadius(20), Background = Brush(18, 255, 255, 255) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Place(row, (FrameworkElement)Face(friend, 44), 0);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        text.Children.Add(Label(friend.Name, 15));
        text.Children.Add(Label(Status(friend), 12, 0.55));
        Place(row, text, 1);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        if (friend.Accepted)
        {
            var write = Chip("Napisz", false);
            write.Click += async (_, _) => await OpenChatAsync(friend);
            actions.Children.Add(write);
        }
        else if (friend.Incoming)
        {
            var accept = Chip("Akceptuj", true);
            accept.Click += async (_, _) => await SocialAsync(async () => { await _social.AcceptAsync(friend.Id); await LoadFriendsAsync(); });
            actions.Children.Add(accept);
        }
        var remove = new MenuFlyoutItem { Text = friend.Accepted ? "Usuń ze znajomych" : "Odrzuć zaproszenie" };
        remove.Click += async (_, _) => await SocialAsync(async () => { await _social.RemoveAsync(friend.Id); await LoadFriendsAsync(); });
        var menu = new MenuFlyout();
        menu.Items.Add(remove);
        var more = Chip("•••", false);
        more.Flyout = menu;
        actions.Children.Add(more);
        Place(row, actions, 2);
        return row;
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
            var panel = new StackPanel { Spacing = 10, Width = 240 };
            panel.Children.Add(Label(name, 18));
            var copy = Chip($"Kopiuj kod {_myCode}", false);
            copy.Click += (_, _) => { CopyCode(); copy.Content = "Skopiowano"; };
            panel.Children.Add(copy);
            var share = new ToggleSwitch { Header = "Pokazuj, w co gram", IsOn = _settings.ShareActivity };
            share.Toggled += (_, _) => Save(_settings with { ShareActivity = share.IsOn });
            panel.Children.Add(share);
            var logout = Chip("Wyloguj", false);
            logout.Click += async (_, _) =>
            {
                await SocialAsync(() => _social.HeartbeatAsync(null));
                _social.SignOut();
                _lastIncoming = -1;
                _friends.Clear();
                _myName = _myCode = "";
                UpdateAccount();
                if (_page == "friends") RebuildFriends();
            };
            panel.Children.Add(logout);
            button.Flyout = new Flyout { Content = panel };
        }
        Account.Child = button;
    }
}
