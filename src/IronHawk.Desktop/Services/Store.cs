using System.IO;
using System.Security.Cryptography;
using IronHawk.Core;

namespace IronHawk.Services;

/// <summary>
/// The accounts, kept in %AppData%\IronHawk\accounts.ironhawk, encrypted with AES-256-GCM. Without an IronHawk
/// password the key is wrapped with Windows DPAPI, so only this Windows account on this PC can open the file;
/// with a password the key is made from it (PBKDF2-SHA256, 600,000 rounds) and IronHawk opens locked.
/// Nothing here ever touches the network.
/// </summary>
public static class Store
{
    public static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IronHawk");
    public static string FilePath => Path.Combine(Folder, "accounts.ironhawk");

    private static readonly List<OtpAccount> _accounts = [];
    private static byte[]? _key;
    private static AccountFile _file = new();

    public static IReadOnlyList<OtpAccount> Accounts => _accounts;
    public static bool HasPassword => _file.Protection == "password";
    public static bool IsLocked { get; private set; }

    public static event EventHandler? Changed;
    public static event EventHandler? LockChanged;

    /// <summary>Opens (or creates) the account file. Returns a message for the person if something went wrong.</summary>
    public static string? Load()
    {
        Directory.CreateDirectory(Folder);
        if (!File.Exists(FilePath))
        {
            if (File.Exists(FilePath + ".bak")) File.Copy(FilePath + ".bak", FilePath);
            else
            {
                NewDeviceFile([]);
                return null;
            }
        }
        foreach (string path in new[] { FilePath, FilePath + ".bak" })
        {
            try
            {
                _file = AccountFile.Parse(File.ReadAllText(path));
                if (HasPassword)
                {
                    _accounts.Clear();
                    IsLocked = true;
                    return null;
                }
                _key = ProtectedData.Unprotect(Convert.FromBase64String(_file.WrappedKey ?? ""), null, DataProtectionScope.CurrentUser);
                Replace(_file.OpenAccounts(_key));
                IsLocked = false;
                if (path != FilePath) Save();
                return null;
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or IOException or System.Text.Json.JsonException)
            {
                // Try the backup copy next.
            }
        }
        // Neither copy opens (moved from another PC or Windows account, or damaged). Keep it aside, start fresh.
        string aside = Path.Combine(Folder, $"accounts-unreadable-{DateTime.Now:yyyyMMdd-HHmmss}.ironhawk");
        try { File.Move(FilePath, aside); } catch (IOException) { }
        NewDeviceFile([]);
        return "IronHawk couldn't open your saved accounts. This happens when the file was copied from another PC or Windows account, " +
               "which can't read it. The file was kept as " + Path.GetFileName(aside) + " in " + Folder + ".\n\n" +
               "To move accounts between PCs, use Backup › Export backup, then Import backup on the other PC.";
    }

    /// <summary>Slow on purpose (PBKDF2). Call from a background thread.</summary>
    public static bool TryUnlock(string password)
    {
        if (!HasPassword || _file.Salt == null) return true;
        byte[] key = Seal.KeyFromPassword(password, _file.Salt, _file.Iterations);
        try
        {
            var list = _file.OpenAccounts(key);
            _key = key;
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
            {
                Replace(list);
                IsLocked = false;
                LockChanged?.Invoke(null, EventArgs.Empty);
                Changed?.Invoke(null, EventArgs.Empty);
            });
            return true;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(key);
            return false;
        }
    }

    public static void Lock()
    {
        if (!HasPassword || IsLocked) return;
        if (_key != null) CryptographicOperations.ZeroMemory(_key);
        _key = null;
        _accounts.Clear();
        IsLocked = true;
        SecureClipboard.ClearNow();
        LockChanged?.Invoke(null, EventArgs.Empty);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Turns the IronHawk password on or changes it (slow: run off the UI thread), or with null turns it off.</summary>
    public static void SetPassword(string? password)
    {
        if (IsLocked) throw new InvalidOperationException("Unlock first.");
        if (password == null)
        {
            NewDeviceFile(_accounts.ToList());
        }
        else
        {
            byte[] salt = Seal.Random(16);
            byte[] key = Seal.KeyFromPassword(password, salt);
            if (_key != null) CryptographicOperations.ZeroMemory(_key);
            _key = key;
            _file = new AccountFile { Protection = "password", Salt = salt };
            Save();
        }
        System.Windows.Application.Current?.Dispatcher.Invoke(() => LockChanged?.Invoke(null, EventArgs.Empty));
    }

    private static void NewDeviceFile(List<OtpAccount> accounts)
    {
        byte[] key = Seal.Random(32);
        _file = new AccountFile
        {
            Protection = "device",
            WrappedKey = Convert.ToBase64String(ProtectedData.Protect(key, null, DataProtectionScope.CurrentUser)),
        };
        if (_key != null && !ReferenceEquals(_key, key)) CryptographicOperations.ZeroMemory(_key);
        _key = key;
        Replace(accounts);
        IsLocked = false;
        Save();
    }

    private static void Replace(IEnumerable<OtpAccount> list)
    {
        _accounts.Clear();
        _accounts.AddRange(list);
    }

    // ----- Changes -----

    public static void Add(OtpAccount account)
    {
        _accounts.Add(account);
        SaveAndNotify();
    }

    public static void Update(OtpAccount account)
    {
        int i = _accounts.FindIndex(a => a.Id == account.Id);
        if (i < 0) return;
        _accounts[i] = account;
        SaveAndNotify();
    }

    public static void Remove(OtpAccount account)
    {
        _accounts.RemoveAll(a => a.Id == account.Id);
        SaveAndNotify();
    }

    /// <summary>True if an account with the same setup key and name is already here.</summary>
    public static bool Contains(OtpAccount a) =>
        _accounts.Any(x => x.Secret == a.Secret && string.Equals(x.Issuer, a.Issuer, StringComparison.OrdinalIgnoreCase)
                                                && string.Equals(x.Name, a.Name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds the accounts that aren't here yet. Returns (added, already here).</summary>
    public static (int Added, int Skipped) AddMany(IEnumerable<OtpAccount> accounts)
    {
        int added = 0, skipped = 0;
        foreach (var a in accounts)
        {
            if (a.Validate() != null || Contains(a)) { skipped++; continue; }
            if (_accounts.Any(x => x.Id == a.Id)) a.Id = Guid.NewGuid().ToString("N");
            _accounts.Add(a);
            added++;
        }
        if (added > 0) SaveAndNotify();
        return (added, skipped);
    }

    private static void SaveAndNotify()
    {
        Save();
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Writes a temporary file and swaps it in, keeping the previous version as .bak.</summary>
    private static void Save()
    {
        if (_key == null || IsLocked) return;
        _file.SealAccounts(_key, _accounts);
        Directory.CreateDirectory(Folder);
        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, _file.ToJson());
        if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak", ignoreMetadataErrors: true);
        else File.Move(tmp, FilePath);
    }
}
