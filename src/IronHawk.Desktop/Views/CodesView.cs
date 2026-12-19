using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using IronHawk.Core;
using IronHawk.Models;
using IronHawk.Services;

namespace IronHawk.Views;

/// <summary>The main page: a card per account with its live code and a countdown ring. Click a card to copy its code.</summary>
public sealed class CodesView : UserControl
{
    private const double CardMin = 300, Gap = 16;

    private readonly WrapPanel _cards = new();
    private readonly ContentControl _message = new() { Focusable = false };
    private readonly StackPanel _headerButtons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private Button? _sort, _scan;
    private readonly StackPanel _root = new();
    private readonly TextBlock _subtitle = Ui.Text("", muted: true, size: 14);
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly List<CodeCard> _live = [];

    public CodesView()
    {
        Content = _root;
        BuildHeader();
        _root.Children.Add(_message);
        _root.Children.Add(_cards);
        _cards.SizeChanged += (_, _) => SizeCards();
        Rebuild();

        _timer.Interval = TimeSpan.FromMilliseconds(250);
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) => { if (!App.IsAutomated) _timer.Start(); };
        Unloaded += (_, _) => _timer.Stop();
    }

    private void BuildHeader()
    {
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 22) };
        var buttons = _headerButtons;
        buttons.Children.Add(_sort = SortButton());
        buttons.Children.Add(_scan = Ui.Button(Ic.QrCode, "Scan screen", click: (_, _) => MainWindow.Instance?.AddAccount(scanFirst: true),
            tooltip: "Find a setup QR code on your screen and add it").Also(b => b.Margin = new Thickness(8, 0, 10, 0)));
        buttons.Children.Add(Ui.Button(Ic.Add, "Add account", "PrimaryButton", (_, _) => MainWindow.Instance?.AddAccount()));
        DockPanel.SetDock(buttons, Dock.Right);
        header.Children.Add(buttons);
        var titles = new StackPanel();
        titles.Children.Add(Ui.PageTitle("Codes"));
        titles.Children.Add(_subtitle.Also(t => t.Margin = new Thickness(0, 4, 0, 0)));
        header.Children.Add(titles);
        _root.Children.Add(header);
    }

    private Button SortButton()
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        void SetLabel() => label.Text = App.Settings.Sort == "added" ? "Newest first" : "A to Z";
        SetLabel();
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Ui.Icon(Ic.Sort, 14).Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        row.Children.Add(label);
        var b = new Button { Style = Ui.S("GhostButton"), Content = row, ToolTip = "Sort accounts" };
        b.Click += (_, _) =>
        {
            var menu = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Bottom };
            foreach (var (key, text) in new[] { ("name", "A to Z"), ("added", "Newest first") })
            {
                var item = new MenuItem { Header = Ui.MenuHeader(App.Settings.Sort == key ? Ic.Check : "", text) };
                item.Click += (_, _) => { App.Settings.Sort = key; App.Settings.Save(); SetLabel(); Rebuild(); };
                menu.Items.Add(item);
            }
            menu.IsOpen = true;
        };
        return b;
    }

    /// <summary>Rebuilds the cards (after a change or a new search).</summary>
    public void Rebuild()
    {
        _cards.Children.Clear();
        _live.Clear();
        _message.Content = null;
        var all = Store.Accounts;
        string q = MainWindow.Instance?.Search ?? "";
        var shown = all.Where(a => q.Length == 0
                                   || a.Issuer.Contains(q, StringComparison.OrdinalIgnoreCase)
                                   || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
        shown = App.Settings.Sort == "added"
            ? shown.OrderByDescending(a => a.Created)
            : shown.OrderBy(a => a.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase);
        var list = shown.ToList();

        _subtitle.Text = all.Count == 0
            ? "Codes for two-step sign-in, made on this PC."
            : q.Length > 0
                ? $"{list.Count} of {all.Count} accounts match “{q}”"
                : $"{all.Count} account{(all.Count == 1 ? "" : "s")} · click a card to copy its code";

        if (_sort != null && _scan != null) _sort.Visibility = _scan.Visibility = all.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (all.Count == 0)
        {
            _message.Content = EmptyState();
            return;
        }
        if (list.Count == 0)
        {
            _message.Content = NoMatches(q);
            return;
        }
        long now = Otp.Now();
        foreach (var a in list)
        {
            var card = new CodeCard(a);
            card.Update(now);
            _live.Add(card);
            _cards.Children.Add(card.Root);
        }
        SizeCards();
    }

    private void SizeCards()
    {
        double width = _cards.ActualWidth;
        if (width <= 0) width = 860;
        int columns = Math.Max(1, (int)((width + Gap) / (CardMin + Gap)));
        double cardWidth = Math.Floor((width - Gap * (columns - 1)) / columns) - 0.5;
        int i = 0;
        foreach (var c in _live)
        {
            c.Root.Width = cardWidth;
            c.Root.Margin = new Thickness(0, 0, (i % columns) == columns - 1 ? 0 : Gap, Gap);
            i++;
        }
    }

    private long _lastSecond;

    private void Tick()
    {
        long now = Otp.Now();
        if (now == _lastSecond) return;
        _lastSecond = now;
        foreach (var c in _live) c.Update(now);
    }

    /// <summary>For the self-test: the codes the cards show right now.</summary>
    public IEnumerable<(string Issuer, string Code)> ShownCodes => _live.Select(c => (c.Account.Issuer, c.ShownCode));

    // ----- Empty states -----

    private static FrameworkElement EmptyState()
    {
        var hero = new Border { CornerRadius = new CornerRadius(20), Padding = new Thickness(36, 32, 36, 32), MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Stretch };
        hero.SetResourceReference(Border.BackgroundProperty, "Brush.Hero");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        left.Children.Add(Ui.Text("Add your first account", size: 26, weight: FontWeights.Bold, brushKey: "Brush.HeroText")
            .Also(t => t.FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont")));
        left.Children.Add(Ui.Wrap("IronHawk makes the six-digit codes sites ask for when you sign in with two-step verification. " +
                                  "Everything stays on this PC.", size: 14, lineHeight: 21)
            .Also(t => { t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.HeroMuted"); t.Margin = new Thickness(0, 8, 0, 20); }));
        string[] steps =
        [
            "On the site, open its security settings and turn on two-step sign-in with an authenticator app.",
            "Click Scan screen while its QR code is showing, or type in the setup key it gives you.",
            "Type the code IronHawk shows back into the site to finish.",
        ];
        for (int i = 0; i < steps.Length; i++)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var num = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
            num.SetResourceReference(Border.BackgroundProperty, "Brush.Highlight");
            num.Child = new TextBlock { Text = (i + 1).ToString(), FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(num, Dock.Left);
            row.Children.Add(num);
            row.Children.Add(Ui.Wrap(steps[i], size: 13.5, lineHeight: 20).Also(t => { t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.HeroText"); t.VerticalAlignment = VerticalAlignment.Center; }));
            left.Children.Add(row);
        }
        var buttons = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(Ui.Button(Ic.QrCode, "Scan screen", "PrimaryButton", (_, _) => MainWindow.Instance?.AddAccount(scanFirst: true)).Also(b => b.Margin = new Thickness(0, 0, 10, 10)));
        buttons.Children.Add(Ui.Button(Ic.Key, "Enter a setup key", click: (_, _) => MainWindow.Instance?.AddAccount())
            .Also(b => { b.Margin = new Thickness(0, 0, 10, 10); HeroOutline(b); }));
        buttons.Children.Add(Ui.Button(Ic.Import, "Restore a backup", click: (_, _) => MainWindow.Instance?.GoTo("backup"))
            .Also(b => { b.Margin = new Thickness(0, 0, 0, 10); HeroOutline(b); }));
        left.Children.Add(buttons);
        grid.Children.Add(left);

        // A sample card on the right, so it's clear what you'll get.
        var sample = new Border { Width = 190, Margin = new Thickness(24, 0, 0, 0), CornerRadius = new CornerRadius(16), Padding = new Thickness(18), VerticalAlignment = VerticalAlignment.Center };
        sample.SetResourceReference(Border.BackgroundProperty, "Brush.SidebarCard");
        var sp = new StackPanel();
        var demo = new OtpAccount { Issuer = "Your site", Name = "you@example.com", Color = "#3B6FD4" };
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(Ui.Monogram(demo, 30).Also(m => m.Margin = new Thickness(0, 0, 10, 0)));
        top.Children.Add(Ui.Text("Your site", weight: FontWeights.SemiBold, brushKey: "Brush.HeroText"));
        sp.Children.Add(top);
        var codeRow = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
        var ring = Ui.Ring(28);
        Ui.SetRing(ring, 21, 30);
        DockPanel.SetDock(ring, Dock.Right);
        codeRow.Children.Add(ring);
        codeRow.Children.Add(new TextBlock { Text = "482 913", FontSize = 26, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)Application.Current.FindResource("CodeFont") }
            .Also(t => t.SetResourceReference(TextBlock.ForegroundProperty, "Brush.HeroText")));
        sp.Children.Add(codeRow);
        sample.Child = sp;
        grid.Children.Add(sample.At(1));
        hero.Child = grid;
        return hero;
    }

    /// <summary>An outline button that reads on the dark welcome card in both themes.</summary>
    private static void HeroOutline(Button b)
    {
        b.Background = Brushes.Transparent;
        b.SetResourceReference(ForegroundProperty, "Brush.HeroText");
        b.SetResourceReference(BorderBrushProperty, "Brush.HeroMuted");
    }

    private static FrameworkElement NoMatches(string q)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 40, 0, 0), Width = 420, HorizontalAlignment = HorizontalAlignment.Left };
        sp.Children.Add(Ui.Icon(Ic.Search, 30, "Brush.TextMuted").Also(i => i.HorizontalAlignment = HorizontalAlignment.Left));
        sp.Children.Add(Ui.Text($"No accounts match “{q}”", size: 17, weight: FontWeights.SemiBold).Also(t => t.Margin = new Thickness(0, 12, 0, 4)));
        sp.Children.Add(Ui.Wrap("Search looks at site names and account names. Press Esc in the search box to clear it.", muted: true));
        return sp;
    }
}

/// <summary>One account's card.</summary>
internal sealed class CodeCard
{
    public OtpAccount Account { get; }
    public Border Root { get; }
    public string ShownCode { get; private set; } = "";

    private readonly TextBlock _code = new();
    private readonly TextBlock _next;
    private readonly Grid _ring = Ui.Ring(34);
    private readonly Border _copied;
    private long _counter = -1;
    private readonly byte[] _key;

    public CodeCard(OtpAccount account)
    {
        Account = account;
        _key = Base32.Decode(account.Secret) ?? [];

        Root = new Border { Style = Ui.S("Card"), Padding = new Thickness(18, 16, 14, 16), Cursor = Cursors.Hand, ToolTip = "Click to copy the code" };
        System.Windows.Automation.AutomationProperties.SetName(Root, $"{account.Title} {account.Subtitle}");
        var stack = new StackPanel();

        // Top: tile, names, menu
        var top = new DockPanel();
        var more = Ui.IconButton(Ic.More, "More", (s, e) => ShowMenu((Button)s));
        more.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(more, Dock.Right);
        top.Children.Add(more);
        var tile = Ui.Monogram(account, 40);
        tile.Margin = new Thickness(0, 0, 12, 0);
        DockPanel.SetDock(tile, Dock.Left);
        top.Children.Add(tile);
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Ui.Text(account.Title, size: 15, weight: FontWeights.SemiBold));
        if (account.Subtitle.Length > 0) names.Children.Add(Ui.Text(account.Subtitle, muted: true, size: 12.5).Also(t => t.Margin = new Thickness(0, 2, 0, 0)));
        top.Children.Add(names);
        stack.Children.Add(top);

        // Code + ring
        var codeRow = new DockPanel { Margin = new Thickness(0, 14, 4, 0) };
        DockPanel.SetDock(_ring, Dock.Right);
        codeRow.Children.Add(_ring);
        _code.FontSize = account.Digits > 6 ? 28 : 31;
        _code.FontWeight = FontWeights.SemiBold;
        _code.FontFamily = (FontFamily)Application.Current.FindResource("CodeFont");
        _code.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Code");
        _code.VerticalAlignment = VerticalAlignment.Center;
        codeRow.Children.Add(_code);
        stack.Children.Add(codeRow);

        // Next code / Copied
        var foot = new Grid { Margin = new Thickness(0, 6, 0, 0), Height = 22 };
        _next = Ui.Text("", muted: true, size: 12);
        _copied = Ui.Chip("Copied", Ic.Check, "Brush.Positive", "Brush.PositiveSoft");
        _copied.Visibility = Visibility.Collapsed;
        foot.Children.Add(_next);
        foot.Children.Add(_copied);
        stack.Children.Add(foot);

        Root.Child = stack;
        Root.MouseEnter += (_, _) => Root.SetResourceReference(Border.BorderBrushProperty, "Brush.Accent");
        Root.MouseLeave += (_, _) => Root.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        Root.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && IsInside<Button>(d)) return;
            Copy();
        };
        Root.ContextMenu = BuildMenu();
    }

    private static bool IsInside<T>(DependencyObject d) where T : DependencyObject
    {
        for (var p = d; p != null; p = VisualTreeHelper.GetParent(p) ?? LogicalTreeHelper.GetParent(p))
            if (p is T) return true;
        return false;
    }

    public void Update(long now)
    {
        long counter = now / Account.Period;
        int left = Otp.SecondsLeft(now, Account.Period);
        if (counter != _counter)
        {
            _counter = counter;
            ShownCode = Otp.Totp(_key, now, Account.Period, Account.Digits, Account.Algorithm);
            _code.Text = Otp.Group(ShownCode);
        }
        Ui.SetRing(_ring, left, Account.Period);
        if (left <= 8)
        {
            string next = Otp.Totp(_key, now + Account.Period, Account.Period, Account.Digits, Account.Algorithm);
            _next.Text = $"Next  {Otp.Group(next)}";
        }
        else _next.Text = Account.Period != 30 ? $"New code every {Account.Period} seconds" : "";
    }

    public void Copy()
    {
        if (!SecureClipboard.Copy(ShownCode))
        {
            Toaster.Show("Another app is using the clipboard. Try again.");
            return;
        }
        _copied.Visibility = Visibility.Visible;
        _next.Visibility = Visibility.Hidden;
        if (!App.IsAutomated)
            _copied.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.8) };
        t.Tick += (_, _) => { t.Stop(); _copied.Visibility = Visibility.Collapsed; _next.Visibility = Visibility.Visible; };
        t.Start();
        int secs = App.Settings.ClipboardSeconds;
        Toaster.Show(secs > 0 ? $"Copied {Account.Title}'s code. It clears from the clipboard in {secs} seconds." : $"Copied {Account.Title}'s code.");
    }

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        void Add(string glyph, string text, Action act, string brush = "Brush.Accent")
        {
            var item = new MenuItem { Header = Ui.MenuHeader(glyph, text, brush) };
            item.Click += (_, _) => act();
            menu.Items.Add(item);
        }
        Add(Ic.Copy, "Copy code", Copy);
        Add(Ic.QrCode, "Show QR code (move to a phone)…", () => new QrDialog(Account).ShowDialog());
        Add(Ic.Pencil, "Edit…", Edit);
        menu.Items.Add(new Separator());
        Add(Ic.Delete, "Delete…", Delete, "Brush.Danger");
        return menu;
    }

    private void ShowMenu(Button anchor)
    {
        var menu = BuildMenu();
        menu.PlacementTarget = anchor;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void Edit()
    {
        var dialog = new EditAccountDialog(Account);
        if (dialog.ShowDialog() != true) return;
        if (dialog.DeleteRequested) { Delete(confirmed: true); return; }
        Store.Update(dialog.Result);
        Toaster.Show($"Saved {dialog.Result.Title}.");
    }

    private void Delete() => Delete(confirmed: false);

    private void Delete(bool confirmed)
    {
        if (!confirmed && !new ConfirmDialog(
                $"Delete {Account.Title}?",
                $"IronHawk will stop making codes for {Account.Title}{(Account.Subtitle.Length > 0 ? " (" + Account.Subtitle + ")" : "")}. " +
                "If two-step sign-in is still on for this site, you'll need another way to sign in, like its backup codes. " +
                "Turn it off on the site first, or make sure you have a backup.",
                "Delete", danger: true).ShowDialog().GetValueOrDefault())
            return;
        Store.Remove(Account);
        Toaster.Show($"Deleted {Account.Title}.");
    }
}
