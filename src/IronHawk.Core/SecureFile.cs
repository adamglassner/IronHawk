using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace IronHawk.Core;

/// <summary>
/// AES-256-GCM sealing and PBKDF2-SHA256 password keys, shared by the account file and backups.
/// Sealed text is "v1." + base64(nonce ‖ ciphertext ‖ tag); IronHawk for Android uses exactly the same.
/// </summary>
public static class Seal
{
    public const int Iterations = 600_000;

    public static byte[] Random(int n) => RandomNumberGenerator.GetBytes(n);

    public static byte[] KeyFromPassword(string password, byte[] salt, int iterations = Iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, 32);

    public static string Close(byte[] key, byte[] plain, string aad)
    {
        byte[] nonce = Random(12), tag = new byte[16], cipher = new byte[plain.Length];
        using (var gcm = new AesGcm(key, 16)) gcm.Encrypt(nonce, plain, cipher, tag, Encoding.UTF8.GetBytes(aad));
        return "v1." + Convert.ToBase64String([.. nonce, .. cipher, .. tag]);
    }

    /// <summary>Throws <see cref="CryptographicException"/> if the key is wrong or the data was changed.</summary>
    public static byte[] Open(byte[] key, string sealedText, string aad)
    {
        if (!sealedText.StartsWith("v1.")) throw new FormatException("Unknown format.");
        byte[] all = Convert.FromBase64String(sealedText[3..]);
        if (all.Length < 28) throw new FormatException("The file is damaged.");
        byte[] plain = new byte[all.Length - 28];
        using var gcm = new AesGcm(key, 16);
        gcm.Decrypt(all.AsSpan(0, 12), all.AsSpan(12, plain.Length), all.AsSpan(all.Length - 16), plain, Encoding.UTF8.GetBytes(aad));
        return plain;
    }
}

/// <summary>The accounts inside a sealed file.</summary>
public sealed class AccountList
{
    [JsonPropertyName("accounts")] public List<OtpAccount> Accounts { get; set; } = [];

    public static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this, Json);
    public static AccountList FromBytes(byte[] b) => JsonSerializer.Deserialize<AccountList>(b, Json) ?? new AccountList();
}

public sealed class WrongPasswordException() : Exception("That password isn't right.");

/// <summary>
/// The account file on this device (accounts.ironhawk). Protection is either "device" (a random key, kept by the
/// platform: Windows DPAPI for the signed-in user, or the Android Keystore) or "password" (a key made from the
/// person's IronHawk password). The device key is never in the file in the clear.
/// </summary>
public sealed class AccountFile
{
    public const string Aad = "ironhawk-accounts-v1";

    public string Protection { get; set; } = "device";
    /// <summary>"device": the data key, wrapped by the platform (base64).</summary>
    public string? WrappedKey { get; set; }
    public byte[]? Salt { get; set; }
    public int Iterations { get; set; } = Seal.Iterations;
    public string Data { get; set; } = "";

    public string ToJson()
    {
        var o = new JsonObject { ["format"] = "ironhawk-accounts", ["v"] = 1, ["protection"] = Protection };
        if (WrappedKey != null) o["wrappedKey"] = WrappedKey;
        if (Salt != null) o["kdf"] = new JsonObject { ["name"] = "pbkdf2-sha256", ["iterations"] = Iterations, ["salt"] = Convert.ToBase64String(Salt) };
        o["data"] = Data;
        return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    public static AccountFile Parse(string json)
    {
        var o = JsonNode.Parse(json)?.AsObject() ?? throw new FormatException("The account file is empty.");
        if ((string?)o["format"] != "ironhawk-accounts") throw new FormatException("This isn't an IronHawk account file.");
        if ((int?)o["v"] is not 1) throw new FormatException("This account file was made by a newer IronHawk. Update IronHawk to open it.");
        var f = new AccountFile
        {
            Protection = (string?)o["protection"] ?? "device",
            WrappedKey = (string?)o["wrappedKey"],
            Data = (string?)o["data"] ?? "",
        };
        if (o["kdf"] is JsonObject kdf)
        {
            f.Salt = Convert.FromBase64String((string?)kdf["salt"] ?? "");
            f.Iterations = (int?)kdf["iterations"] ?? Seal.Iterations;
        }
        return f;
    }

    public void SealAccounts(byte[] key, IEnumerable<OtpAccount> accounts) =>
        Data = Seal.Close(key, new AccountList { Accounts = accounts.ToList() }.ToBytes(), Aad);

    public List<OtpAccount> OpenAccounts(byte[] key) => AccountList.FromBytes(Seal.Open(key, Data, Aad)).Accounts;
}

/// <summary>
/// A password-protected backup (.ironhawk), for moving accounts between PCs and phones or keeping a copy somewhere
/// safe. Windows and Android read each other's backups.
/// </summary>
public static class Backup
{
    public const string Aad = "ironhawk-backup-v1";
    public const string Extension = ".ironhawk";

    public static string Create(IEnumerable<OtpAccount> accounts, string password, int iterations = Seal.Iterations)
    {
        var list = accounts.ToList();
        byte[] salt = Seal.Random(16);
        byte[] key = Seal.KeyFromPassword(password, salt, iterations);
        var o = new JsonObject
        {
            ["format"] = "ironhawk-backup",
            ["v"] = 1,
            ["created"] = DateTimeOffset.UtcNow.ToString("O"),
            ["count"] = list.Count,
            ["kdf"] = new JsonObject { ["name"] = "pbkdf2-sha256", ["iterations"] = iterations, ["salt"] = Convert.ToBase64String(salt) },
            ["data"] = Seal.Close(key, new AccountList { Accounts = list }.ToBytes(), Aad),
        };
        CryptographicOperations.ZeroMemory(key);
        return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>True if the text looks like an IronHawk backup (so the file picker can say what's wrong).</summary>
    public static bool IsBackup(string text)
    {
        try { return (string?)JsonNode.Parse(text)?["format"] == "ironhawk-backup"; }
        catch (JsonException) { return false; }
    }

    /// <summary>Throws <see cref="WrongPasswordException"/> or <see cref="FormatException"/>.</summary>
    public static List<OtpAccount> Open(string text, string password)
    {
        JsonObject o;
        try { o = JsonNode.Parse(text)?.AsObject() ?? throw new FormatException("The backup is empty."); }
        catch (JsonException) { throw new FormatException("This isn't an IronHawk backup."); }
        if ((string?)o["format"] != "ironhawk-backup") throw new FormatException("This isn't an IronHawk backup.");
        if ((int?)o["v"] is not 1) throw new FormatException("This backup was made by a newer IronHawk. Update IronHawk to open it.");
        var kdf = o["kdf"]?.AsObject() ?? throw new FormatException("The backup is damaged.");
        byte[] salt = Convert.FromBase64String((string?)kdf["salt"] ?? "");
        int iterations = (int?)kdf["iterations"] ?? Seal.Iterations;
        if (iterations is < 10_000 or > 10_000_000) throw new FormatException("The backup is damaged.");
        byte[] key = Seal.KeyFromPassword(password, salt, iterations);
        try
        {
            var accounts = AccountList.FromBytes(Seal.Open(key, (string?)o["data"] ?? "", Aad)).Accounts;
            foreach (var a in accounts) a.Validate();
            return accounts;
        }
        catch (CryptographicException) { throw new WrongPasswordException(); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
