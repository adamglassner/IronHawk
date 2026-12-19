using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using IronHawk.Models;
using IronHawk.Services;

namespace IronHawk.Views;

public sealed class SettingsView : UserControl
{
    private readonly StackPanel _root = new();

    public SettingsView()
    {
        Content = _root;
        Build();
        Store.LockChanged += Rebuild;
        Unloaded += (_, _) => Store.LockChanged -= Rebuild;
    }

    private void Rebuild(object? s, EventArgs e) => Build();

    private void Build()
    {
        _root.Children.Clear();
        _root.Children.Add(Ui.PageTitle("Settings"));
        _root.Children.Add(Ui.Text("How IronHawk looks and keeps your codes safe.", muted: true, size: 14).Also(t => t.Margin = new Thickness(0, 4, 0, 24)));
        _root.Children.Add(SecurityCard().Also(c => c.Margin = new Thickness(0, 0, 0, 18)));
        _root.Children.Add(AppearanceCard().Also(c => c.Margin = new Thickness(0, 0, 0, 18)));
        _root.Children.Add(AboutCard());
    }

    private static FrameworkElement Row(string title, string text, FrameworkElement control)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
        control.VerticalAlignment = VerticalAlignment.Center;
        control.Margin = new Thickness(24, 0, 0, 0);
        DockPanel.SetDock(control, Dock.Right);
        dock.Children.Add(control);
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(title, weight: FontWeights.SemiBold));
        sp.Children.Add(Ui.Wrap(text, muted: true, size: 12.5, lineHeight: 18).Also(t => t.Margin = new Thickness(0, 3, 0, 0)));
        dock.Children.Add(sp);
        return dock;
    }

    private static Border Separator()
    {
        var b = new Border { Height = 1, Margin = new Thickness(0, 10, 0, 10) };
        b.SetResourceReference(Border.BackgroundProperty, "Brush.Border");
        return b;
    }

    private static ComboBox Choice<T>(IEnumerable<(T Value, string Label)> options, T current, Action<T> set)
    {
        var list = options.ToList();
        var combo = new ComboBox { MinWidth = 170, ItemsSource = list.Select(o => o.Label).ToList() };
        combo.SelectedIndex = Math.Max(0, list.FindIndex(o => Equals(o.Value, current)));
        combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) set(list[combo.SelectedIndex].Value); };
        return combo;
    }

    private FrameworkElement SecurityCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.ShieldLock, "Security"));

        FrameworkElement passwordControl;
        if (Store.HasPassword)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(Ui.Button(Ic.KeyReset, "Change", click: (_, _) => SetPassword(change: true)).Also(b => b.Margin = new Thickness(0, 0, 8, 0)));
            buttons.Children.Add(Ui.Button(Ic.Unlock, "Turn off", click: (_, _) => TurnOffPassword()));
            passwordControl = buttons;
        }
        else passwordControl = Ui.Button(Ic.Lock, "Turn on", "PrimaryButton", (_, _) => SetPassword(change: false));
        sp.Children.Add(Row("IronHawk password",
            Store.HasPassword
                ? "On. IronHawk opens locked, and your accounts are encrypted with a key made from your password."
                : "Off. Your accounts are encrypted so only your Windows account on this PC can open them. Turn this on to also need a password to see your codes.",
            passwordControl));

        if (Store.HasPassword)
        {
            sp.Children.Add(Separator());
            sp.Children.Add(Row("Lock after", "Locks IronHawk when you haven't used the PC for this long.",
                Choice(new[] { (1, "1 minute"), (5, "5 minutes"), (15, "15 minutes"), (60, "1 hour"), (0, "Never") }, App.Settings.AutoLockMinutes,
                    v => { App.Settings.AutoLockMinutes = v; App.Settings.Save(); })));
            sp.Children.Add(Separator());
            var lockWith = new CheckBox { IsChecked = App.Settings.LockWithWindows, Content = "" };
            lockWith.Checked += (_, _) => { App.Settings.LockWithWindows = true; App.Settings.Save(); };
            lockWith.Unchecked += (_, _) => { App.Settings.LockWithWindows = false; App.Settings.Save(); };
            sp.Children.Add(Row("Lock with Windows", "Also locks when you lock Windows (Windows key + L) or the PC goes to sleep.", lockWith));
        }

        sp.Children.Add(Separator());
        sp.Children.Add(Row("Clear copied codes", "Removes a code you copied from the clipboard after a while. Codes are never kept in clipboard history or synced to other devices.",
            Choice(new[] { (15, "After 15 seconds"), (30, "After 30 seconds"), (60, "After 1 minute"), (0, "Never") }, App.Settings.ClipboardSeconds,
                v => { App.Settings.ClipboardSeconds = v; App.Settings.Save(); })));
        return Ui.Card(sp, new Thickness(24, 20, 24, 18));
    }

    private static void SetPassword(bool change)
    {
        var dialog = new PasswordDialog(change ? "Change password" : "Turn on IronHawk password",
            "You'll type this each time you open IronHawk. If you forget it, nobody can open your accounts, so make a backup too (Backup & move).",
            change ? "Change password" : "Turn on", isNew: true,
            check: p => { Store.SetPassword(p); return null; });
        if (dialog.ShowDialog() == true) Toaster.Show(change ? "Password changed." : "IronHawk password is on. IronHawk will open locked from now on.");
    }

    private static void TurnOffPassword()
    {
        if (!new ConfirmDialog("Turn off the password?",
                "IronHawk will open without asking for a password. Your accounts stay encrypted so only your Windows account on this PC can open them.",
                "Turn off", glyph: Ic.Unlock).ShowDialog().GetValueOrDefault())
            return;
        Store.SetPassword(null);
        Toaster.Show("IronHawk password is off.");
    }

    private static FrameworkElement AppearanceCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Sun, "Appearance"));
        sp.Children.Add(Row("Theme", "Light, dark, or the same as Windows.",
            Choice(new[] { (AppTheme.System, "Match Windows"), (AppTheme.Light, "Light"), (AppTheme.Dark, "Dark") }, App.Settings.Theme, App.SetThemePreference)));
        return Ui.Card(sp, new Thickness(24, 20, 24, 18));
    }

    private static FrameworkElement AboutCard()
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(Ic.Info, "About IronHawk"));
        sp.Children.Add(Ui.Wrap($"IronHawk {App.VersionText}, the authenticator from Bytehawk Studio.", lineHeight: 20));
        sp.Children.Add(Ui.Wrap("Local only: IronHawk never connects to the internet. There's no account, no sync and no tracking. " +
                                "Your accounts are saved encrypted on this PC (AES-256-GCM), and codes are made here from each site's setup key (TOTP, RFC 6238).",
            muted: true, size: 12.5, lineHeight: 19).Also(t => t.Margin = new Thickness(0, 6, 0, 14)));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(Ui.Button(Ic.FolderOpen, "Open data folder", click: (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Store.Folder}\"") { UseShellExecute = true }); }
            catch (Exception ex) { Toaster.Show("Couldn't open the folder: " + ex.Message); }
        }));
        sp.Children.Add(buttons);
        sp.Children.Add(Ui.Text("© 2026 Bytehawk Studio", muted: true, size: 12).Also(t => t.Margin = new Thickness(0, 16, 0, 0)));
        return Ui.Card(sp, new Thickness(24, 20, 24, 18));
    }
}
