using System.IO;
using System.Windows;
using System.Windows.Threading;
using IronHawk.Core;
using IronHawk.Views;

namespace IronHawk.Services;

/// <summary>
/// <c>IronHawk.exe --self-test &lt;file&gt;</c>, run by CI on Windows: one-time codes against RFC 6238, the account
/// file (DPAPI and password protection, lock and unlock, restart), backups, QR codes (draw → read, screen capture),
/// the clipboard, and every page and dialog in light and dark mode. Writes PASS/FAIL lines and exits with the number
/// of failures. Uses a throwaway folder, never the real accounts.
/// </summary>
public static class SelfTest
{
    public static string? OutputFile { get; set; }
    public static bool IsRunning => OutputFile != null;

    private static int _failures;
    private static volatile string _current = "starting up";
    private static System.Threading.Timer? _watchdog;

    private static void Write(string line)
    {
        try { File.AppendAllText(OutputFile!, line + Environment.NewLine); } catch { /* best effort */ }
    }

    public static void RecordUnhandled(Exception ex)
    {
        _failures++;
        Write($"FAIL  unhandled during '{_current}': {ex.ToString().Replace(Environment.NewLine, " | ")}");
    }

    public static void StartWatchdog()
    {
        try { File.WriteAllText(OutputFile!, ""); } catch { }
        _watchdog = new System.Threading.Timer(_ =>
        {
            Write($"FAIL  watchdog: still running after 4 minutes (last step: {_current})");
            Environment.Exit(99);
        }, null, TimeSpan.FromMinutes(4), Timeout.InfiniteTimeSpan);
    }

    private static async Task Check(string what, Func<Task> action)
    {
        _current = what;
        try { await action(); Write($"PASS  {what}"); }
        catch (Exception ex) { _failures++; Write($"FAIL  {what}: {ex.GetType().Name}: {ex.Message}"); }
    }

    private static Task Check(string what, Action action) => Check(what, () => { action(); return Task.CompletedTask; });

    private static void Expect(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static Task Idle() => Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    public static async Task<int> RunAsync(MainWindow window)
    {
        Write($"IronHawk {App.VersionText} self-test, {DateTime.Now:yyyy-MM-dd h:mm tt}, folder {Store.Folder}");

        await Check("one-time codes match RFC 6238 (SHA1, SHA256, SHA512)", () =>
        {
            var k1 = System.Text.Encoding.ASCII.GetBytes("12345678901234567890");
            var k2 = System.Text.Encoding.ASCII.GetBytes("12345678901234567890123456789012");
            var k5 = System.Text.Encoding.ASCII.GetBytes("1234567890123456789012345678901234567890123456789012345678901234");
            Expect(Otp.Totp(k1, 59, 30, 8, "SHA1") == "94287082", "SHA1");
            Expect(Otp.Totp(k2, 1111111109, 30, 8, "SHA256") == "68084774", "SHA256");
            Expect(Otp.Totp(k5, 20000000000, 30, 8, "SHA512") == "47863826", "SHA512");
        });

        await Check("empty start shows the welcome card", async () =>
        {
            Expect(Store.Accounts.Count == 0 && !Store.HasPassword && !Store.IsLocked, "store should start empty and unlocked");
            window.GoTo("codes", force: true);
            await Idle();
            Expect(window.CurrentPage is CodesView, "Codes page");
        });

        var samples = SampleAccounts.Create();
        await Check("add accounts; the file is encrypted and reopens after a restart", () =>
        {
            var (added, skipped) = Store.AddMany(samples.Select(a => a.Clone()));
            Expect(added == samples.Count && skipped == 0, $"added {added}, skipped {skipped}");
            string file = File.ReadAllText(Store.FilePath);
            Expect(!samples.Any(a => file.Contains(a.Secret)) && !file.Contains(samples[0].Issuer), "setup keys or names are readable in the file");
            Expect(Store.AddMany(samples.Select(a => a.Clone())).Added == 0, "duplicates were added");
            Expect(Store.Load() == null && Store.Accounts.Count == samples.Count, "reload");
        });

        await Check("the Codes page shows the right live codes", async () =>
        {
            window.GoTo("codes", force: true);
            await Idle();
            var page = (CodesView)window.CurrentPage!;
            var shown = page.ShownCodes.ToList();
            Expect(shown.Count == samples.Count, $"{shown.Count} cards");
            long now = Otp.Now();
            foreach (var (issuer, code) in shown)
            {
                var a = Store.Accounts.First(x => x.Issuer == issuer);
                Expect(code == a.CodeAt(now) || code == a.CodeAt(now - 1) || code == a.CodeAt(now - a.Period), $"{issuer}: shows {code}, expected {a.CodeAt(now)}");
            }
        });

        await Check("search filters the cards", async () =>
        {
            window.SearchBox.Text = samples[1].Issuer[..4];
            await Idle();
            int n = ((CodesView)window.CurrentPage!).ShownCodes.Count();
            Expect(n >= 1 && n < samples.Count, $"{n} cards after searching");
            window.ClearSearch();
            await Idle();
        });

        await Check("copying puts the code on the clipboard and clearing removes it", () =>
        {
            string code = Store.Accounts[0].CurrentCode();
            Expect(SecureClipboard.Copy(code), "copy");
            Expect(Clipboard.GetText() == code, "clipboard text");
            SecureClipboard.ClearNow();
            Expect(!Clipboard.ContainsText() || Clipboard.GetText() != code, "still on the clipboard");
        });

        await Check("QR codes: draw a setup code and read it back", () =>
        {
            foreach (var a in Store.Accounts)
            {
                var read = QrCodes.Read(QrCodes.Draw(a.ToUri()));
                Expect(read.Count == 1 && read[0] == a.ToUri(), $"{a.Issuer}: read {read.Count}");
                Expect(OtpUri.Parse(read[0]).CodeAt(1_700_000_000) == a.CodeAt(1_700_000_000), "parsed code");
            }
        });

        await Check("screen capture works", () =>
        {
            var shot = QrCodes.CaptureScreen();
            Expect(shot.PixelWidth > 100 && shot.PixelHeight > 100, $"{shot.PixelWidth}×{shot.PixelHeight}");
            QrCodes.Read(shot); // must not throw on a real screen
        });

        await Check("password: turn on, lock, wrong and right password, restart, turn off", async () =>
        {
            await Task.Run(() => Store.SetPassword("correct horse battery"));
            Expect(Store.HasPassword, "password on");
            Store.Lock();
            await Idle();
            Expect(Store.IsLocked && Store.Accounts.Count == 0, "locked and forgotten");
            Expect(window.LockHost.Content is LockView, "lock screen shown");
            Expect(!await Task.Run(() => Store.TryUnlock("wrong password")), "wrong password unlocked");
            Expect(await Task.Run(() => Store.TryUnlock("correct horse battery")), "right password");
            await Idle();
            Expect(!Store.IsLocked && Store.Accounts.Count == samples.Count && window.LockHost.Content == null, "unlocked");
            Expect(Store.Load() == null && Store.IsLocked, "restart opens locked");
            Expect(await Task.Run(() => Store.TryUnlock("correct horse battery")) && Store.Accounts.Count == samples.Count, "unlock after restart");
            Store.SetPassword(null);
            Expect(!Store.HasPassword && Store.Load() == null && !Store.IsLocked && Store.Accounts.Count == samples.Count, "password off");
        });

        await Check("backup: export, wrong password, import skips what's already here", () =>
        {
            string json = Backup.Create(Store.Accounts, "backup password", 20_000);
            try { Backup.Open(json, "nope"); throw new InvalidOperationException("wrong password accepted"); }
            catch (WrongPasswordException) { }
            var back = Backup.Open(json, "backup password");
            Expect(back.Count == samples.Count, "count");
            Expect(Store.AddMany(back).Added == 0, "duplicates added");
        });

        foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
        {
            await Check($"every page and dialog opens ({theme})", async () =>
            {
                App.ApplyTheme(theme);
                foreach (var key in new[] { "codes", "backup", "settings" })
                {
                    window.GoTo(key, force: true);
                    await Idle();
                    Expect(window.CurrentKey == key, key);
                }
                var a = Store.Accounts[0];
                foreach (var d in new Window[]
                         {
                             new AddAccountDialog(), new EditAccountDialog(a), new QrDialog(a),
                             new PasswordDialog("Backup password", "x", "OK", isNew: true), new ConfirmDialog("Delete?", "x", "Delete", danger: true),
                         })
                {
                    d.Show();
                    await Idle();
                    d.Close();
                }
            });
        }
        App.ApplyTheme(AppTheme.Light);

        await Check("delete an account", () =>
        {
            var a = Store.Accounts[^1];
            Store.Remove(a);
            Expect(Store.Accounts.Count == samples.Count - 1 && Store.Load() == null && Store.Accounts.Count == samples.Count - 1, "removed");
        });

        Write(_failures == 0 ? "All checks passed." : $"{_failures} check(s) failed.");
        _watchdog?.Dispose();
        try { Directory.Delete(Store.Folder, true); } catch { }
        return _failures;
    }
}

/// <summary>Made-up accounts for the self-test and screenshots. Every name and key is invented.</summary>
public static class SampleAccounts
{
    public static List<OtpAccount> Create()
    {
        var list = new List<OtpAccount>
        {
            new() { Issuer = "Northwind Mail", Name = "alex.rivera@northwind.example", Secret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP" },
            new() { Issuer = "Codeforge", Name = "arivera", Secret = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ" },
            new() { Issuer = "Tailspin Bank", Name = "Checking ••4417", Secret = "KRSXG5CTMVRXEZLUKN2XAZLSKNSWG4TFOQ", Digits = 8, Algorithm = "SHA256" },
            new() { Issuer = "Wingtip Cloud", Name = "alex@rivera.example", Secret = "MFRGGZDFMZTWQ2LKNNWG23TPOBYXE43U", Period = 60 },
            new() { Issuer = "Fabrikam VPN", Name = "a.rivera", Secret = "ONSWG4TFORQXGZLUON2HE2LOM4QHI3ZA" },
            new() { Issuer = "Contoso", Name = "alex.rivera@contoso.example", Secret = "NBSWY3DPFQQHO33SNRSCCZLOMRSWY3DP", Algorithm = "SHA512" },
        };
        int day = 0;
        foreach (var a in list) { a.Validate(); a.Created = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero).AddDays(day++); }
        return list;
    }
}
