using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using IronHawk.Core;
using IronHawk.Models;
using IronHawk.Services;

namespace IronHawk.Views;

/// <summary>
/// Adds a site: fill in from a QR code on the screen, an image or the clipboard (all read on this PC), or type the
/// setup key. Shows the current code so it can be checked against the site before saving.
/// </summary>
public sealed class AddAccountDialog : AccountFields
{
    private readonly Border _banner = new() { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 12, 9), Margin = new Thickness(0, 0, 0, 14), Visibility = Visibility.Collapsed };
    private readonly TextBlock _bannerText = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, LineHeight = 19 };
    private readonly TextBlock _bannerIcon = new() { FontSize = 14, Margin = new Thickness(0, 1, 10, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly bool _scanFirst;

    public OtpAccount? Result { get; private set; }

    public AddAccountDialog(bool scanFirst = false)
        : base("Add account", "Scan the QR code the site shows, or type in its setup key.", false, "Add account", new OtpAccount())
    {
        _scanFirst = scanFirst;
        HeaderGlyph = Ic.QrCode;

        // "Fill in from" buttons go above the fields.
        var sources = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        sources.Children.Add(Ui.Button(Ic.QrCode, "Scan screen", "PrimaryButton", async (_, _) => await ScanScreen(),
            "Finds a setup QR code anywhere on your screen. IronHawk hides itself for a moment while it looks.").Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        sources.Children.Add(Ui.Button(Ic.FolderOpen, "Open image…", click: (_, _) => OpenImage(), tooltip: "A screenshot or photo of the QR code").Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
        sources.Children.Add(Ui.Button(Ic.Link, "Paste", click: (_, _) => Paste(), tooltip: "Paste a setup link (otpauth://), a setup key, or a copied QR code image"));

        var bannerRow = new DockPanel();
        DockPanel.SetDock(_bannerIcon, Dock.Left);
        _bannerIcon.Style = (Style)FindResource("Icon");
        bannerRow.Children.Add(_bannerIcon);
        bannerRow.Children.Add(_bannerText);
        _banner.Child = bannerRow;
        _banner.BorderThickness = new Thickness(1);

        Body.Children.Insert(1, sources);
        Body.Children.Insert(2, _banner);
        Body.Children.Insert(3, Divider("or type it in"));

        Loaded += async (_, _) =>
        {
            if (_scanFirst && !App.IsAutomated) await ScanScreen();
            else IssuerBox.Focus();
        };
    }

    private static FrameworkElement Divider(string text)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 14) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        Border Line() { var b = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center }; b.SetResourceReference(Border.BackgroundProperty, "Brush.Border"); return b; }
        g.Children.Add(Line());
        g.Children.Add(Ui.Text(text.ToUpperInvariant(), muted: true, size: 11, weight: FontWeights.SemiBold).Also(t => t.Margin = new Thickness(12, 0, 12, 0)).At(1));
        g.Children.Add(Line().At(2));
        return g;
    }

    private void Banner(string text, bool good)
    {
        _bannerText.Text = text;
        _bannerIcon.Text = good ? Ic.CheckCircle : Ic.Info;
        string fg = good ? "Brush.Positive" : "Brush.Warn", bg = good ? "Brush.PositiveSoft" : "Brush.WarnSoft";
        _bannerIcon.SetResourceReference(TextBlock.ForegroundProperty, fg);
        _bannerText.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Text");
        _banner.SetResourceReference(Border.BackgroundProperty, bg);
        _banner.SetResourceReference(Border.BorderBrushProperty, fg);
        _banner.Visibility = Visibility.Visible;
    }

    // ----- Sources -----

    private bool _scanning;

    private async Task ScanScreen()
    {
        if (_scanning) return;
        _scanning = true;
        ShowError(null);
        var main = Owner;
        var oldState = main?.WindowState ?? WindowState.Normal;
        try
        {
            // Step out of the way so the QR code behind IronHawk is visible, then take one picture of every monitor.
            Opacity = 0;
            if (main != null) main.WindowState = WindowState.Minimized;
            await Task.Delay(450);
            var shot = QrCodes.CaptureScreen();
            if (main != null) main.WindowState = oldState;
            Opacity = 1;
            Activate();
            Cursor = System.Windows.Input.Cursors.Wait;
            var texts = await Task.Run(() => QrCodes.Read(shot));
            UseQrTexts(texts, "on your screen");
        }
        catch (Exception ex)
        {
            Banner("IronHawk couldn't look at the screen: " + ex.Message, good: false);
        }
        finally
        {
            if (main != null && main.WindowState == WindowState.Minimized) main.WindowState = oldState;
            Opacity = 1;
            Cursor = null;
            _scanning = false;
        }
    }

    private void OpenImage()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open a picture of the QR code",
            Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff|All files|*.*",
        };
        if (dlg.ShowDialog(this) != true) return;
        try { UseQrTexts(QrCodes.ReadFile(dlg.FileName), "in that picture"); }
        catch (Exception ex) { Banner("IronHawk couldn't open that picture: " + ex.Message, good: false); }
    }

    private void Paste()
    {
        try
        {
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } img)
            {
                UseQrTexts(QrCodes.Read(img), "in the copied picture");
                return;
            }
            if (Clipboard.ContainsText())
            {
                string text = Clipboard.GetText().Trim();
                if (text.StartsWith("otpauth", StringComparison.OrdinalIgnoreCase)) { UseQrTexts([text], "in the copied link"); return; }
                if (Base32.Clean(text) is { Length: >= 8 })
                {
                    SecretBox.Text = text;
                    Banner("Pasted the setup key. Add the site's name and check the code below.", good: true);
                    IssuerBox.Focus();
                    return;
                }
            }
            Banner("The clipboard doesn't have a setup link, setup key or QR code picture in it.", good: false);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            Banner("Another app is using the clipboard. Try again.", good: false);
        }
    }

    /// <summary>Fills the fields from the first setup link among the QR codes found.</summary>
    private void UseQrTexts(List<string> texts, string where)
    {
        if (texts.Count == 0)
        {
            Banner($"No QR code found {where}. Make sure the whole QR code is showing and not covered, then try again, or type the setup key below.", good: false);
            return;
        }
        var parsed = texts.Select(t => (Text: t, Ok: OtpUri.TryParse(t, out var a, out var err), Account: a, Error: err)).ToList();
        var first = parsed.FirstOrDefault(p => p.Ok);
        if (first.Account == null)
        {
            Banner(parsed[0].Error ?? $"The QR code {where} isn't a two-step sign-in setup code.", good: false);
            return;
        }
        Fill(first.Account);
        int others = parsed.Count(p => p.Ok) - 1;
        string extra = others > 0 ? $" ({others} more setup code{(others == 1 ? "" : "s")} {where}: add {(others == 1 ? "it" : "them")} next.)" : "";
        if (Store.Contains(first.Account))
            Banner($"{first.Account.Title} is already in IronHawk.{extra}", good: false);
        else
            Banner($"Found {first.Account.Title}{(first.Account.Name.Length > 0 ? " · " + first.Account.Name : "")}. Check the details, then add it.{extra}", good: true);
    }

    protected override string? TrySave()
    {
        var a = Collect(out string? error);
        if (a == null) return error;
        if (Store.Contains(a)) return $"{a.Title} ({a.Name}) is already in IronHawk with this setup key.";
        Result = a;
        return null;
    }
}

/// <summary>Edits a site's name, account name and color. The setup key can't be changed (add the site again instead).</summary>
public sealed class EditAccountDialog : AccountFields
{
    public OtpAccount Result { get; private set; }

    public EditAccountDialog(OtpAccount account)
        : base($"Edit {account.Title}", "Change how this account is named and colored. Its codes stay the same.", true, "Save", account.Clone(), editing: true)
    {
        Result = account;
        HeaderGlyph = Ic.Pencil;
        Loaded += (_, _) => IssuerBox.Focus();
    }

    protected override string? TrySave()
    {
        var a = Collect(out string? error);
        if (a == null) return error;
        Result = a;
        return null;
    }
}

/// <summary>The fields Add and Edit share: site, account, setup key, options, color and the live code preview.</summary>
public abstract class AccountFields : DialogShell
{
    protected readonly TextBox IssuerBox = new();
    protected readonly TextBox NameBox = new();
    protected readonly TextBox SecretBox = new();
    private readonly ComboBox _algorithm = new();
    private readonly ComboBox _digits = new();
    private readonly ComboBox _period = new();
    private readonly WrapPanel _colors = new();
    private readonly StackPanel _options = new() { Visibility = Visibility.Collapsed };
    private readonly TextBlock _preview = new();
    private readonly TextBlock _previewNote;
    private readonly Grid _ring = Ui.Ring(30);
    private readonly Border _previewCard = new() { CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 4, 0, 4) };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly OtpAccount _start;
    private readonly bool _editing;
    private string _color;

    protected AccountFields(string title, string subtitle, bool allowDelete, string saveText, OtpAccount start, bool editing = false)
        : base(title, subtitle, allowDelete, saveText, 560)
    {
        _start = start;
        _editing = editing;
        _color = start.Color;

        IssuerBox.Text = start.Issuer;
        NameBox.Text = start.Name;
        SecretBox.Text = start.Secret;
        SecretBox.FontFamily = (FontFamily)FindResource("CodeFont");
        SecretBox.CharacterCasing = CharacterCasing.Upper;
        foreach (var box in new[] { IssuerBox, NameBox, SecretBox }) box.TextChanged += (_, _) => UpdatePreview();

        var names = new Grid();
        names.ColumnDefinitions.Add(new ColumnDefinition());
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        names.ColumnDefinitions.Add(new ColumnDefinition());
        names.Children.Add(Labelled("Site or app", IssuerBox, "Like GitHub or Microsoft").At(0));
        names.Children.Add(Labelled("Account", NameBox, "Your username or email there").At(2));
        Body.Children.Add(names);

        if (!editing)
        {
            AddField("Setup key", SecretBox, "The code the site shows under or next to its QR code, often in groups of four letters.", required: true);

            _algorithm.ItemsSource = Otp.Algorithms;
            _algorithm.SelectedItem = Otp.NormalizeAlgorithm(start.Algorithm);
            _digits.ItemsSource = new[] { 6, 7, 8 };
            _digits.SelectedItem = start.Digits;
            _period.ItemsSource = new[] { 30, 60, 90, 120 };
            _period.SelectedItem = start.Period is 30 or 60 or 90 or 120 ? start.Period : 30;
            foreach (var c in new[] { _algorithm, _digits, _period }) c.SelectionChanged += (_, _) => UpdatePreview();
            var row = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            for (int i = 0; i < 5; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = i % 2 == 1 ? new GridLength(12) : new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Labelled("Algorithm", _algorithm, null).At(0));
            row.Children.Add(Labelled("Digits", _digits, null).At(2));
            row.Children.Add(Labelled("New code every", _period, "seconds").At(4));
            _options.Children.Add(Ui.Wrap("Only change these if the site says to. Almost every site uses SHA1, 6 digits and 30 seconds, and a setup QR code fills them in for you.", muted: true, size: 12));
            _options.Children.Add(row);
            var toggle = new Button { Style = (Style)FindResource("LinkButton"), Content = "More options", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, -6, 0, 8) };
            toggle.Click += (_, _) =>
            {
                bool show = _options.Visibility != Visibility.Visible;
                _options.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                toggle.Content = show ? "Fewer options" : "More options";
            };
            Body.Children.Add(toggle);
            Body.Children.Add(_options.Also(o => o.Margin = new Thickness(0, 0, 0, 12)));
        }

        // Color
        BuildColors();
        AddField("Color", _colors);

        // Live preview of the code
        var previewRow = new DockPanel();
        DockPanel.SetDock(_ring, Dock.Right);
        previewRow.Children.Add(_ring);
        var left = new StackPanel();
        left.Children.Add(Ui.Text("CODE RIGHT NOW", muted: true, size: 11, weight: FontWeights.SemiBold));
        _preview.FontFamily = (FontFamily)FindResource("CodeFont");
        _preview.FontSize = 26;
        _preview.FontWeight = FontWeights.SemiBold;
        _preview.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Code");
        left.Children.Add(_preview);
        _previewNote = Ui.Wrap("", muted: true, size: 12);
        left.Children.Add(_previewNote);
        previewRow.Children.Add(left);
        _previewCard.SetResourceReference(Border.BackgroundProperty, "Brush.SurfaceAlt");
        _previewCard.Child = previewRow;
        Body.Children.Add(_previewCard);

        _timer.Tick += (_, _) => UpdatePreview();
        Loaded += (_, _) => { UpdatePreview(); if (!App.IsAutomated) _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
    }

    private static StackPanel Labelled(string label, FrameworkElement input, string? hint)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        sp.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
        sp.Children.Add(input);
        if (hint != null) sp.Children.Add(Ui.Text(hint, muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 5, 0, 0)));
        return sp;
    }

    private void BuildColors()
    {
        _colors.Children.Clear();
        string auto = Palette.For(IssuerBox.Text.Trim().Length > 0 ? IssuerBox.Text.Trim() : NameBox.Text.Trim());
        string current = string.IsNullOrEmpty(_color) ? auto : _color;
        foreach (string hex in Palette.Colors)
        {
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("DotSwatch"),
                Tag = Ui.Hex(hex),
                IsChecked = string.Equals(hex, current, StringComparison.OrdinalIgnoreCase),
                GroupName = "AccountColor",
            };
            string value = hex;
            swatch.Checked += (_, _) => _color = value;
            _colors.Children.Add(swatch);
        }
    }

    /// <summary>Fills the fields from a scanned or pasted account.</summary>
    protected void Fill(OtpAccount a)
    {
        IssuerBox.Text = a.Issuer;
        NameBox.Text = a.Name;
        SecretBox.Text = a.Secret;
        _algorithm.SelectedItem = Otp.NormalizeAlgorithm(a.Algorithm);
        _digits.SelectedItem = a.Digits;
        if (a.Period is 30 or 60 or 90 or 120) _period.SelectedItem = a.Period;
        else _period.ItemsSource = new[] { a.Period, 30, 60, 90, 120 };
        _period.SelectedItem = a.Period;
        _color = "";
        BuildColors();
        UpdatePreview();
    }

    private OtpAccount Current() => new()
    {
        Id = _start.Id,
        Created = _start.Created,
        Issuer = IssuerBox.Text,
        Name = NameBox.Text,
        Secret = _editing ? _start.Secret : SecretBox.Text,
        Algorithm = _editing ? _start.Algorithm : _algorithm.SelectedItem as string ?? "SHA1",
        Digits = _editing ? _start.Digits : _digits.SelectedItem as int? ?? 6,
        Period = _editing ? _start.Period : _period.SelectedItem as int? ?? 30,
        Color = _color,
    };

    private void UpdatePreview()
    {
        var a = Current();
        long now = Otp.Now();
        if (Base32.Clean(a.Secret) is { Length: >= 8 })
        {
            string code = Otp.Totp(Base32.Decode(a.Secret) ?? [], now, a.Period, a.Digits, a.Algorithm);
            _preview.Text = Otp.Group(code);
            _previewNote.Text = _editing ? "Unchanged by editing." : "Type this into the site to check it works.";
            Ui.SetRing(_ring, Otp.SecondsLeft(now, a.Period), a.Period);
            _ring.Visibility = Visibility.Visible;
        }
        else
        {
            _preview.Text = new string('•', 3) + " " + new string('•', 3);
            _previewNote.Text = "Shows here once the setup key is filled in.";
            _ring.Visibility = Visibility.Hidden;
        }
    }

    /// <summary>The account from the fields, or null with an error.</summary>
    protected OtpAccount? Collect(out string? error)
    {
        var a = Current();
        error = a.Validate();
        return error == null ? a : null;
    }
}
