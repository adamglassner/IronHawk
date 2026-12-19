using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IronHawk.Core;
using IronHawk.Models;
using IronHawk.Services;

namespace IronHawk.Views;

/// <summary>A yes/no question in the Hawkline dialog style.</summary>
public sealed class ConfirmDialog : DialogShell
{
    public ConfirmDialog(string title, string message, string yes, bool danger = false, string? glyph = null)
        : base(title, "", false, yes, 500)
    {
        if (danger) UseDangerTone(glyph);
        else if (glyph != null) HeaderGlyph = glyph;
        Body.Children.Add(Ui.Wrap(message, lineHeight: 21).Also(t => t.Margin = new Thickness(0, 0, 0, 6)));
    }

    protected override string? TrySave() => null;
}

/// <summary>
/// Asks for a password: a new one (typed twice) or an existing one. An optional check runs off the UI thread
/// (password keys are slow on purpose) and can turn the password down with a message.
/// </summary>
public sealed class PasswordDialog : DialogShell
{
    private readonly PasswordBox _first = new();
    private readonly PasswordBox _second = new();
    private readonly bool _isNew;
    private readonly Func<string, string?>? _check;

    public string Password { get; private set; } = "";

    public PasswordDialog(string title, string subtitle, string saveText, bool isNew, string? hint = null, Func<string, string?>? check = null)
        : base(title, subtitle, false, saveText, 500)
    {
        _isNew = isNew;
        _check = check;
        HeaderGlyph = isNew ? Ic.Password : Ic.Lock;
        AddField(isNew ? "New password" : "Password", _first, hint);
        if (isNew) AddField("Type it again", _second);
        Loaded += (_, _) => _first.Focus();
    }

    protected override string? TrySave()
    {
        string p = _first.Password;
        if (p.Length == 0) return "Type a password.";
        if (_isNew)
        {
            if (p.Length < 8) return "Use at least 8 characters. A few words together make a password that's long and easy to remember.";
            if (p != _second.Password) return "The two passwords don't match.";
        }
        Password = p;
        return null;
    }

    protected override Task<string?>? SaveAsync()
    {
        if (_check == null) return null;
        string p = Password;
        return Task.Run(() => _check(p));
    }
}

/// <summary>
/// Shows an account's setup QR code so a phone (IronHawk for Android, or any authenticator app) can scan it.
/// Nothing is sent anywhere; the phone reads it from the screen.
/// </summary>
public sealed class QrDialog : DialogShell
{
    public QrDialog(OtpAccount account)
        : base($"Move {account.Title} to a phone", "Scan this with IronHawk for Android (Add › Scan QR code) or another authenticator app.", false, "Done", 520)
    {
        HeaderGlyph = Ic.QrCode;
        HideCancel();

        var frame = new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(16), Padding = new Thickness(14),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 14),
        };
        frame.SetResourceReference(Border.BorderBrushProperty, "Brush.Border");
        frame.BorderThickness = new Thickness(1);
        var image = new Image { Source = QrCodes.Draw(account.ToUri(), 300), Width = 260, Height = 260 };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        frame.Child = image;
        Body.Children.Add(frame);

        var who = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
        who.Children.Add(Ui.Monogram(account, 28).Also(m => m.Margin = new Thickness(0, 0, 10, 0)));
        who.Children.Add(Ui.Text(account.Title, weight: FontWeights.SemiBold));
        if (account.Subtitle.Length > 0) who.Children.Add(Ui.Text("  ·  " + account.Subtitle, muted: true));
        Body.Children.Add(who);

        var warn = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 12) };
        warn.SetResourceReference(Border.BackgroundProperty, "Brush.WarnSoft");
        var row = new DockPanel();
        row.Children.Add(Ui.Icon(Ic.Warning, 14, "Brush.Warn").Also(i => { i.Margin = new Thickness(0, 2, 10, 0); i.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(i, Dock.Left); }));
        row.Children.Add(Ui.Wrap("Anyone who scans this QR code can make this account's codes. Only show it to your own phone, and close this when you're done.", size: 12.5, lineHeight: 18));
        warn.Child = row;
        Body.Children.Add(warn);

        // The setup key, for apps that can't scan
        var key = Ui.Text(Spaced(account.Secret), size: 13).Also(t => { t.FontFamily = (FontFamily)FindResource("CodeFont"); t.TextWrapping = TextWrapping.Wrap; t.Visibility = Visibility.Collapsed; });
        var show = new Button { Style = (Style)FindResource("LinkButton"), Content = "Show the setup key instead", HorizontalAlignment = HorizontalAlignment.Left };
        show.Click += (_, _) =>
        {
            bool visible = key.Visibility == Visibility.Visible;
            key.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            show.Content = visible ? "Show the setup key instead" : "Hide the setup key";
        };
        Body.Children.Add(show);
        Body.Children.Add(key.Also(k => k.Margin = new Thickness(0, 6, 0, 4)));
    }

    private static string Spaced(string s) => string.Join(" ", Enumerable.Range(0, (s.Length + 3) / 4).Select(i => s.Substring(i * 4, Math.Min(4, s.Length - i * 4))));

    protected override string? TrySave() => null;
}
