using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using IronHawk.Core;
using IronHawk.Models;

namespace IronHawk.Views;

/// <summary>Small builders for UI created from code. All colors follow the theme through resource references.</summary>
public static class Ui
{
    public static Style S(string key) => (Style)Application.Current.FindResource(key);

    public static TextBlock Text(string text, bool muted = false, double size = 13.5, FontWeight? weight = null, string? brushKey = null)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey ?? (muted ? "Brush.TextMuted" : "Brush.Text"));
        return tb;
    }

    public static TextBlock Wrap(string text, bool muted = false, double size = 13.5, double lineHeight = 0)
    {
        var tb = Text(text, muted, size);
        tb.TextWrapping = TextWrapping.Wrap;
        tb.TextTrimming = TextTrimming.None;
        if (lineHeight > 0) tb.LineHeight = lineHeight;
        return tb;
    }

    public static TextBlock Icon(string glyph, double size = 16, string? brushKey = null, bool filled = false)
    {
        var tb = new TextBlock { Text = glyph, FontSize = size, Style = S("Icon") };
        if (filled) tb.SetResourceReference(TextBlock.FontFamilyProperty, "IconFontFilled");
        if (brushKey != null) tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return tb;
    }

    public static Brush Hex(string hex)
    {
        try { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; }
        catch (FormatException) { return Brushes.SlateGray; }
    }

    public static TextBlock PageTitle(string text) => new() { Text = text, Style = S("PageTitle") };

    /// <summary>A button with an icon and a label.</summary>
    public static Button Button(string glyph, string label, string style = "GhostButton", RoutedEventHandler? click = null, string? tooltip = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Icon(glyph, 15).Also(i => i.Margin = new Thickness(0, 0, 8, 0)));
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button { Style = S(style), Content = row, ToolTip = tooltip };
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        if (click != null) b.Click += click;
        return b;
    }

    /// <summary>A small square icon-only button.</summary>
    public static Button IconButton(string glyph, string tooltip, RoutedEventHandler click, double size = 15)
    {
        var b = new Button { Style = S("BaseButton"), Padding = new Thickness(7), MinHeight = 32, MinWidth = 32, ToolTip = tooltip, Content = Icon(glyph, size) };
        b.SetResourceReference(Control.ForegroundProperty, "Brush.TextMuted");
        System.Windows.Automation.AutomationProperties.SetName(b, tooltip);
        b.Click += click;
        return b;
    }

    /// <summary>A menu item's header with an icon in front.</summary>
    public static StackPanel MenuHeader(string glyph, string text, string brushKey = "Brush.Accent")
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Icon(glyph, 14, brushKey).Also(i => { i.Width = 24; }));
        sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }

    /// <summary>A rounded square with the account's initials on its color.</summary>
    public static Border Monogram(OtpAccount account, double size = 40)
    {
        var tile = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.28),
            Background = Hex(string.IsNullOrEmpty(account.Color) ? Palette.For(account.Title) : account.Color),
            VerticalAlignment = VerticalAlignment.Center,
        };
        tile.Child = new TextBlock
        {
            Text = account.Monogram, FontSize = size * (account.Monogram.Length > 1 ? 0.36 : 0.44), FontWeight = FontWeights.Bold,
            Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        return tile;
    }

    public static Border Card(UIElement child, Thickness? padding = null)
    {
        var c = new Border { Style = S("Card"), Child = child };
        if (padding is Thickness p) c.Padding = p;
        return c;
    }

    /// <summary>Card heading with an icon, and optionally something on the right.</summary>
    public static DockPanel CardHeader(string glyph, string title, UIElement? right = null)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        if (right != null) { DockPanel.SetDock(right, Dock.Right); dock.Children.Add(right); }
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(Icon(glyph, 16, "Brush.Accent").Also(i => i.Margin = new Thickness(0, 0, 9, 0)));
        left.Children.Add(new TextBlock { Text = title, Style = S("CardTitle"), VerticalAlignment = VerticalAlignment.Center });
        dock.Children.Add(left);
        return dock;
    }

    /// <summary>A soft rounded label.</summary>
    public static Border Chip(string text, string? glyph = null, string fg = "Brush.TextMuted", string bg = "Brush.SurfaceAlt")
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph != null) row.Children.Add(Icon(glyph, 11, fg).Also(i => i.Margin = new Thickness(0, 0, 6, 0)));
        row.Children.Add(Text(text, size: 12, weight: FontWeights.SemiBold, brushKey: fg));
        var chip = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 3, 10, 4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = row };
        chip.SetResourceReference(Border.BackgroundProperty, bg);
        return chip;
    }

    /// <summary>
    /// The countdown ring: a track circle and an arc that shrinks as the code's time runs out.
    /// Call <see cref="SetRing"/> each second.
    /// </summary>
    public static Grid Ring(double size = 30)
    {
        var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        var track = new Ellipse { StrokeThickness = 3 };
        track.SetResourceReference(Shape.StrokeProperty, "Brush.Track");
        var arc = new Path { StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        arc.SetResourceReference(Shape.StrokeProperty, "Brush.Highlight");
        var label = new TextBlock { FontSize = size * 0.36, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");
        g.Children.Add(track);
        g.Children.Add(arc);
        g.Children.Add(label);
        return g;
    }

    public static void SetRing(Grid ring, int secondsLeft, int period)
    {
        var arc = (Path)ring.Children[1];
        var label = (TextBlock)ring.Children[2];
        double size = ring.Width, r = (size - 3) / 2, c = size / 2;
        double fraction = Math.Clamp(secondsLeft / (double)period, 0, 1);
        label.Text = secondsLeft.ToString();
        bool urgent = secondsLeft <= 5;
        arc.SetResourceReference(Shape.StrokeProperty, urgent ? "Brush.Danger" : "Brush.Highlight");
        label.SetResourceReference(TextBlock.ForegroundProperty, urgent ? "Brush.Danger" : "Brush.TextMuted");
        if (fraction >= 0.999)
        {
            arc.Data = new EllipseGeometry(new Point(c, c), r, r);
            return;
        }
        double angle = fraction * 360;
        double rad = (angle - 90) * Math.PI / 180;
        var end = new Point(c + r * Math.Cos(rad), c + r * Math.Sin(rad));
        var fig = new PathFigure { StartPoint = new Point(c, c - r), IsClosed = false };
        fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true));
        arc.Data = new PathGeometry([fig]);
    }

    public static T At<T>(this T element, int column, int row = 0) where T : UIElement
    {
        Grid.SetColumn(element, column);
        Grid.SetRow(element, row);
        return element;
    }

    public static T Also<T>(this T element, Action<T> tweak)
    {
        tweak(element);
        return element;
    }
}
