using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IronHawk.Views;

namespace IronHawk.Services;

/// <summary><c>IronHawk.exe --screenshots &lt;folder&gt;</c>: saves every page and dialog in light and dark mode (CI).</summary>
public static class Screenshots
{
    public static string? OutputFolder { get; set; }
    public static bool IsRunning => OutputFolder != null;

    private const double Width = 1280, Height = 800, Scale = 1.25;
    private static int _failures;

    public static async Task<int> RunAsync(MainWindow window)
    {
        Directory.CreateDirectory(OutputFolder!);
        window.WindowState = WindowState.Normal;
        window.Left = 0; window.Top = 0;
        window.Width = Width; window.Height = Height;
        await SelfTest.Idle();

        foreach (var mode in new[] { AppTheme.Light, AppTheme.Dark })
        {
            App.ApplyTheme(mode);
            string m = mode.ToLowerInvariant();
            if (Store.HasPassword) Store.SetPassword(null);
            foreach (var a in Store.Accounts.ToList()) Store.Remove(a);

            window.GoTo("codes", force: true);
            await Shot(window, $"01-welcome-{m}");

            Store.AddMany(SampleAccounts.Create());
            window.GoTo("codes", force: true);
            await Shot(window, $"02-codes-{m}");

            window.SearchBox.Text = "co";
            await Shot(window, $"03-search-{m}");
            window.ClearSearch();

            window.GoTo("backup", force: true);
            await Shot(window, $"04-backup-{m}");

            window.GoTo("settings", force: true);
            await Shot(window, $"05-settings-{m}");

            var a0 = Store.Accounts[0];
            await DialogShot(new AddAccountDialog(), $"06-add-{m}");
            await DialogShot(new EditAccountDialog(a0), $"07-edit-{m}");
            await DialogShot(new QrDialog(a0), $"08-qr-{m}");
            await DialogShot(new ConfirmDialog($"Delete {a0.Title}?", "IronHawk will stop making codes for this account. If two-step sign-in is still on for this site, you'll need another way to sign in, like its backup codes.", "Delete", danger: true), $"09-delete-{m}");

            Store.SetPassword("screenshot password");
            Store.Lock();
            await Shot(window, $"10-locked-{m}");
            await Task.Run(() => Store.TryUnlock("screenshot password"));
            await SelfTest.Idle();
            window.GoTo("settings", force: true);
            await Shot(window, $"11-settings-password-{m}");
        }
        try { Directory.Delete(Store.Folder, true); } catch { }
        return _failures;
    }

    private static async Task DialogShot(DialogShell dialog, string name)
    {
        dialog.Show();
        await SelfTest.Idle();
        await Task.Delay(150);
        await SelfTest.Idle();
        Render(dialog.Card, name);
        dialog.Close();
        await SelfTest.Idle();
    }

    private static async Task Shot(MainWindow window, string name)
    {
        await SelfTest.Idle();
        await Task.Delay(150);
        await SelfTest.Idle();
        Render((FrameworkElement)window.Content, name);
    }

    private static void Render(FrameworkElement root, string name)
    {
        try
        {
            var bmp = new RenderTargetBitmap((int)(root.ActualWidth * Scale), (int)(root.ActualHeight * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var file = File.Create(Path.Combine(OutputFolder!, name + ".png"));
            png.Save(file);
        }
        catch (Exception ex)
        {
            _failures++;
            File.WriteAllText(Path.Combine(OutputFolder!, name + ".error.txt"), ex.ToString());
        }
    }
}
