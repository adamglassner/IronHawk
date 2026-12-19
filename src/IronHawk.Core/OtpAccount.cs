using System.Text;
using System.Text.Json.Serialization;

namespace IronHawk.Core;

/// <summary>One site's two-step sign-in: who it's for and the secret its codes are made from.</summary>
public sealed class OtpAccount
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>The site or company ("GitHub").</summary>
    [JsonPropertyName("issuer")] public string Issuer { get; set; } = "";
    /// <summary>The account on that site ("alex@example.com").</summary>
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>Base32 setup key, upper case, no spaces.</summary>
    [JsonPropertyName("secret")] public string Secret { get; set; } = "";
    [JsonPropertyName("algorithm")] public string Algorithm { get; set; } = "SHA1";
    [JsonPropertyName("digits")] public int Digits { get; set; } = 6;
    [JsonPropertyName("period")] public int Period { get; set; } = 30;
    /// <summary>Tile color, "#RRGGBB".</summary>
    [JsonPropertyName("color")] public string Color { get; set; } = "";
    [JsonPropertyName("created")] public DateTimeOffset Created { get; set; } = DateTimeOffset.UtcNow;

    [JsonIgnore] public string Title => string.IsNullOrWhiteSpace(Issuer) ? (string.IsNullOrWhiteSpace(Name) ? "Account" : Name) : Issuer;
    [JsonIgnore] public string Subtitle => string.IsNullOrWhiteSpace(Issuer) ? "" : Name;

    /// <summary>One or two letters for the tile.</summary>
    [JsonIgnore]
    public string Monogram
    {
        get
        {
            var words = Title.Split(new[] { ' ', '.', '-', '_', '@' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return "?";
            if (words.Length == 1) return words[0][..1].ToUpperInvariant();
            return (words[0][..1] + words[1][..1]).ToUpperInvariant();
        }
    }

    public string CodeAt(long unixSeconds) => Otp.Totp(Base32.Decode(Secret) ?? [], unixSeconds, Period, Digits, Algorithm);
    public string CurrentCode() => CodeAt(Otp.Now());

    /// <summary>Checks the fields and tidies them. Returns an error a person can act on, or null.</summary>
    public string? Validate()
    {
        Issuer = Issuer.Trim();
        Name = Name.Trim();
        if (Issuer.Length == 0 && Name.Length == 0) return "Give the account a name, like the site it's for.";
        string? clean = Base32.Clean(Secret);
        if (string.IsNullOrEmpty(clean)) return Secret.Trim().Length == 0
            ? "Enter the setup key the site showed you."
            : "That setup key has characters setup keys don't use. Setup keys are letters A to Z and numbers 2 to 7.";
        if (clean.Length < 8) return "That setup key is too short. Check that you copied all of it.";
        Secret = clean;
        Algorithm = Otp.NormalizeAlgorithm(Algorithm);
        if (Digits is < 6 or > 8) return "Codes can have 6, 7 or 8 digits.";
        if (Period is < 10 or > 300) return "The time step must be between 10 and 300 seconds.";
        if (string.IsNullOrEmpty(Color)) Color = Palette.For(Title);
        return null;
    }

    public OtpAccount Clone() => (OtpAccount)MemberwiseClone();

    /// <summary>The account as an otpauth:// link (what a setup QR code holds).</summary>
    public string ToUri()
    {
        string label = Uri.EscapeDataString(string.IsNullOrEmpty(Issuer) ? Name : $"{Issuer}:{Name}");
        var sb = new StringBuilder($"otpauth://totp/{label}?secret={Secret}");
        if (!string.IsNullOrEmpty(Issuer)) sb.Append("&issuer=").Append(Uri.EscapeDataString(Issuer));
        if (Algorithm != "SHA1") sb.Append("&algorithm=").Append(Algorithm);
        if (Digits != 6) sb.Append("&digits=").Append(Digits);
        if (Period != 30) sb.Append("&period=").Append(Period);
        return sb.ToString();
    }
}

/// <summary>Tile colors that read well with white letters, picked from the name so an account keeps its color.</summary>
public static class Palette
{
    public static readonly string[] Colors =
    [
        "#3B6FD4", "#D9622B", "#2E8B6E", "#8C4FD1", "#C93A62", "#1F8FB3",
        "#B7811A", "#5A6B7E", "#3F9142", "#B4462E", "#4C5FD6", "#0F7C86",
    ];

    public static string For(string name)
    {
        uint h = 2166136261;
        foreach (char c in name.ToLowerInvariant()) h = (h ^ c) * 16777619;
        return Colors[h % (uint)Colors.Length];
    }
}

/// <summary>Reads otpauth:// links, from a setup QR code, a pasted link or a text file of them.</summary>
public static class OtpUri
{
    /// <summary>The account in an otpauth://totp/ link. Throws <see cref="FormatException"/> with a message a person can act on.</summary>
    public static OtpAccount Parse(string text)
    {
        text = text.Trim();
        if (text.StartsWith("otpauth-migration://", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("That's a Google Authenticator export code. In Google Authenticator, use each account's own setup key instead, or add the accounts again from each site.");
        if (!text.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(text, UriKind.Absolute, out var uri))
            throw new FormatException("That isn't a setup link. Setup links start with otpauth://.");
        string type = uri.Host.ToLowerInvariant();
        if (type == "hotp") throw new FormatException("This is a counter-based (HOTP) code. IronHawk makes time-based codes (TOTP), which is what almost every site uses.");
        if (type != "totp") throw new FormatException("IronHawk doesn't recognize this kind of setup link.");

        var query = ParseQuery(uri.Query);
        string label = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        string issuer = query.GetValueOrDefault("issuer") ?? "";
        string name = label;
        int colon = label.IndexOf(':');
        if (colon >= 0)
        {
            string labelIssuer = label[..colon].Trim();
            name = label[(colon + 1)..].Trim();
            if (issuer.Length == 0) issuer = labelIssuer;
        }

        var account = new OtpAccount
        {
            Issuer = issuer.Trim(),
            Name = name.Trim(),
            Secret = query.GetValueOrDefault("secret") ?? "",
            Algorithm = query.GetValueOrDefault("algorithm") ?? "SHA1",
            Digits = int.TryParse(query.GetValueOrDefault("digits"), out int d) ? d : 6,
            Period = int.TryParse(query.GetValueOrDefault("period"), out int p) ? p : 30,
        };
        if (account.Secret.Length == 0) throw new FormatException("That setup link has no secret in it.");
        string? error = account.Validate();
        if (error != null) throw new FormatException(error);
        return account;
    }

    public static bool TryParse(string text, out OtpAccount? account, out string? error)
    {
        try { account = Parse(text); error = null; return true; }
        catch (FormatException ex) { account = null; error = ex.Message; return false; }
    }

    /// <summary>Every otpauth://totp/ link in a block of text (one per line, or anywhere in it).</summary>
    public static List<OtpAccount> ParseMany(string text, out int skipped)
    {
        var list = new List<OtpAccount>();
        skipped = 0;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"otpauth://[^\s""'<>]+", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            if (TryParse(m.Value, out var a, out _)) list.Add(a!);
            else skipped++;
        }
        return list;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = part.IndexOf('=');
            string k = Uri.UnescapeDataString((eq < 0 ? part : part[..eq]).Replace('+', ' '));
            string v = eq < 0 ? "" : Uri.UnescapeDataString(part[(eq + 1)..].Replace('+', ' '));
            d.TryAdd(k, v);
        }
        return d;
    }
}
