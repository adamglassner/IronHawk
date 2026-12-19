using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using IronHawk.Core;
using IronHawk.Models;
using IronHawk.Services;

namespace IronHawk.Views;

/// <summary>Encrypted backups, moving accounts between PCs and phones, and importing or exporting setup links.</summary>
public sealed class BackupView : UserControl
{
    public BackupView()
    {
        var root = new StackPanel();
        root.Children.Add(Ui.PageTitle("Backup & move"));
        root.Children.Add(Ui.Wrap("IronHawk keeps your accounts only on this PC and never uploads them. That makes a backup important: " +
                                  "if this PC is lost or reset, a backup is how you get your codes back.", muted: true, size: 14, lineHeight: 21)
            .Also(t => { t.Margin = new Thickness(0, 6, 0, 24); t.MaxWidth = 760; t.HorizontalAlignment = HorizontalAlignment.Left; }));

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
        grid.RowDefinitions.Add(new RowDefinition());

        grid.Children.Add(Section(Ic.Export, "Back up your accounts",
            "Saves every account to one file, encrypted with a password you choose. Keep it somewhere safe, like a USB drive. " +
            "IronHawk for Windows and Android can both open it.",
            Ui.Button(Ic.Save, "Export backup…", "PrimaryButton", (_, _) => ExportBackup())).At(0, 0));

        grid.Children.Add(Section(Ic.Import, "Restore or move accounts",
            "Opens an IronHawk backup from this PC, another PC or your phone and adds its accounts. Accounts you already have are skipped.",
            Ui.Button(Ic.FolderOpen, "Import backup…", "PrimaryButton", (_, _) => ImportBackup())).At(2, 0));

        grid.Children.Add(Section(Ic.Phone, "Move one account to your phone",
            "On the Codes page, open an account's menu (⋯) and choose Show QR code. Scan it with IronHawk for Android or another authenticator app. " +
            "It goes straight from the screen to the phone, with nothing sent over the internet.",
            Ui.Button(Ic.Timer, "Go to Codes", click: (_, _) => MainWindow.Instance?.GoTo("codes"))).At(0, 2));

        var linkButtons = new WrapPanel();
        linkButtons.Children.Add(Ui.Button(Ic.Document, "Import setup links…", click: (_, _) => ImportLinks()).Also(b => b.Margin = new Thickness(0, 0, 8, 8)));
        linkButtons.Children.Add(Ui.Button(Ic.Export, "Export setup links…", click: (_, _) => ExportLinks()).Also(b => b.Margin = new Thickness(0, 0, 0, 8)));
        grid.Children.Add(Section(Ic.Link, "Setup links (otpauth://)",
            "Import a text file of otpauth:// links, which most other authenticator apps can export. " +
            "Exporting writes them unencrypted, for moving to another app: delete the file afterwards.",
            linkButtons).At(2, 2));

        root.Children.Add(grid);
        Content = root;
    }

    private static Border Section(string glyph, string title, string text, FrameworkElement action)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.CardHeader(glyph, title));
        sp.Children.Add(Ui.Wrap(text, muted: true, lineHeight: 20).Also(t => t.Margin = new Thickness(0, 0, 0, 16)));
        action.HorizontalAlignment = HorizontalAlignment.Left;
        sp.Children.Add(action);
        return Ui.Card(sp, new Thickness(22, 20, 22, 20));
    }

    // ----- Backups -----

    private static void ExportBackup()
    {
        if (Store.Accounts.Count == 0)
        {
            Toaster.Show("There are no accounts to back up yet.");
            return;
        }
        var pw = new PasswordDialog("Backup password", "The backup is encrypted with this password. You'll need it to restore the backup, so write it down somewhere safe.",
            "Choose file…", isNew: true, hint: "It doesn't have to be your IronHawk password.");
        if (pw.ShowDialog() != true) return;
        var dlg = new SaveFileDialog
        {
            Title = "Save IronHawk backup",
            FileName = $"IronHawk backup {DateTime.Now:yyyy-MM-dd}{Backup.Extension}",
            Filter = $"IronHawk backup (*{Backup.Extension})|*{Backup.Extension}",
            DefaultExt = Backup.Extension,
        };
        if (dlg.ShowDialog(MainWindow.Instance) != true) return;
        try
        {
            var accounts = Store.Accounts.ToList();
            string password = pw.Password;
            MainWindow.Instance!.Cursor = System.Windows.Input.Cursors.Wait;
            string json = Backup.Create(accounts, password);
            File.WriteAllText(dlg.FileName, json);
            Toaster.Show($"Backed up {accounts.Count} account{(accounts.Count == 1 ? "" : "s")} to {Path.GetFileName(dlg.FileName)}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(MainWindow.Instance!, "The backup couldn't be saved: " + ex.Message, "IronHawk", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { MainWindow.Instance!.Cursor = null; }
    }

    private static void ImportBackup()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open IronHawk backup",
            Filter = $"IronHawk backup (*{Backup.Extension})|*{Backup.Extension}|All files|*.*",
        };
        if (dlg.ShowDialog(MainWindow.Instance) != true) return;
        string text;
        try { text = File.ReadAllText(dlg.FileName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toaster.Show("That file couldn't be opened: " + ex.Message);
            return;
        }
        if (!Backup.IsBackup(text))
        {
            if (text.Contains("otpauth://", StringComparison.OrdinalIgnoreCase)) { AddLinks(text); return; }
            new ConfirmDialog("Not an IronHawk backup", "That file isn't an IronHawk backup. Pick a .ironhawk file made with Export backup.", "OK", glyph: Ic.Info).ShowDialog();
            return;
        }
        List<OtpAccount>? found = null;
        var pw = new PasswordDialog("Open backup", Path.GetFileName(dlg.FileName), "Open", isNew: false, hint: "The password chosen when the backup was made.",
            check: p =>
            {
                try { found = Backup.Open(text, p); return null; }
                catch (WrongPasswordException ex) { return ex.Message; }
                catch (FormatException ex) { return ex.Message; }
            });
        if (pw.ShowDialog() != true || found == null) return;
        var (added, skipped) = Store.AddMany(found);
        Report(added, skipped, "in the backup");
    }

    // ----- Setup links -----

    private static void ImportLinks()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open a file of setup links",
            Filter = "Text files|*.txt;*.csv;*.json;*.uri|All files|*.*",
        };
        if (dlg.ShowDialog(MainWindow.Instance) != true) return;
        try { AddLinks(File.ReadAllText(dlg.FileName)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Toaster.Show("That file couldn't be opened: " + ex.Message); }
    }

    private static void AddLinks(string text)
    {
        var accounts = OtpUri.ParseMany(text, out int bad);
        if (accounts.Count == 0)
        {
            new ConfirmDialog("No setup links found", bad > 0
                ? $"The file has {bad} link{(bad == 1 ? "" : "s")} IronHawk can't use (like counter-based HOTP codes)."
                : "The file doesn't have any otpauth:// setup links in it.", "OK", glyph: Ic.Info).ShowDialog();
            return;
        }
        var (added, skipped) = Store.AddMany(accounts);
        Report(added, skipped + bad, "in the file");
    }

    private static void ExportLinks()
    {
        if (Store.Accounts.Count == 0) { Toaster.Show("There are no accounts to export yet."); return; }
        if (!new ConfirmDialog("Export without encryption?",
                "The file will hold every account's setup key in plain text. Anyone who opens it can make your codes. " +
                "Use it only to move to another app, and delete it straight after. For a backup, use Export backup instead.",
                "Export anyway", danger: true, glyph: Ic.Warning).ShowDialog().GetValueOrDefault())
            return;
        var dlg = new SaveFileDialog { Title = "Export setup links", FileName = "IronHawk setup links.txt", Filter = "Text file (*.txt)|*.txt", DefaultExt = ".txt" };
        if (dlg.ShowDialog(MainWindow.Instance) != true) return;
        try
        {
            File.WriteAllLines(dlg.FileName, Store.Accounts.Select(a => a.ToUri()));
            Toaster.Show($"Exported {Store.Accounts.Count} setup links. Delete the file when you've finished with it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Toaster.Show("The file couldn't be saved: " + ex.Message); }
    }

    private static void Report(int added, int skipped, string where)
    {
        string msg = added switch
        {
            0 => $"Nothing new {where}: you already have {(skipped == 1 ? "that account" : "those accounts")}.",
            1 => $"Added 1 account.",
            _ => $"Added {added} accounts.",
        };
        if (added > 0 && skipped > 0) msg += $" Skipped {skipped} (already here or not usable).";
        Toaster.Show(msg);
        if (added > 0) MainWindow.Instance?.GoTo("codes", force: true);
    }
}
