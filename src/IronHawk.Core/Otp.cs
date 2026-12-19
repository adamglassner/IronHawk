using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace IronHawk.Core;

/// <summary>RFC 4226 (HOTP) and RFC 6238 (TOTP) one-time codes.</summary>
public static class Otp
{
    public static readonly string[] Algorithms = ["SHA1", "SHA256", "SHA512"];

    /// <summary>The code for <paramref name="unixSeconds"/> (TOTP).</summary>
    public static string Totp(byte[] key, long unixSeconds, int period = 30, int digits = 6, string algorithm = "SHA1") =>
        Hotp(key, Math.Max(0, unixSeconds) / Math.Max(1, period), digits, algorithm);

    /// <summary>The code for an event counter (HOTP). TOTP is HOTP with the counter = time / period.</summary>
    public static string Hotp(byte[] key, long counter, int digits = 6, string algorithm = "SHA1")
    {
        Span<byte> msg = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(msg, counter);
        byte[] mac = NormalizeAlgorithm(algorithm) switch
        {
            "SHA256" => HMACSHA256.HashData(key, msg),
            "SHA512" => HMACSHA512.HashData(key, msg),
            _ => HMACSHA1.HashData(key, msg),
        };
        int offset = mac[^1] & 0x0F;
        int binary = ((mac[offset] & 0x7F) << 24) | (mac[offset + 1] << 16) | (mac[offset + 2] << 8) | mac[offset + 3];
        long mod = 1;
        for (int i = 0; i < digits; i++) mod *= 10;
        return ((long)binary % mod).ToString().PadLeft(digits, '0');
    }

    /// <summary>Seconds until the current code changes (1 to <paramref name="period"/>).</summary>
    public static int SecondsLeft(long unixSeconds, int period = 30) => period - (int)(unixSeconds % period);

    public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>"123456" → "123 456", "12345678" → "1234 5678".</summary>
    public static string Group(string code) => code.Length switch
    {
        6 => code[..3] + " " + code[3..],
        7 => code[..3] + " " + code[3..],
        8 => code[..4] + " " + code[4..],
        _ => code,
    };

    public static string NormalizeAlgorithm(string? a)
    {
        string s = (a ?? "").Trim().ToUpperInvariant().Replace("-", "").Replace("HMAC", "");
        return s is "SHA256" or "SHA512" ? s : "SHA1";
    }
}

/// <summary>RFC 4648 base32, the format sites give setup keys in. Decoding forgives spaces, dashes, lower case and padding.</summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Upper case with spaces, dashes and padding removed, or null if it has characters base32 doesn't use.</summary>
    public static string? Clean(string? text)
    {
        if (text == null) return null;
        var sb = new StringBuilder(text.Length);
        foreach (char ch in text)
        {
            if (ch is ' ' or '-' or '=' or '\t' or '\r' or '\n') continue;
            char u = char.ToUpperInvariant(ch);
            if (Alphabet.IndexOf(u) < 0) return null;
            sb.Append(u);
        }
        return sb.ToString();
    }

    public static byte[]? Decode(string? text)
    {
        string? s = Clean(text);
        if (string.IsNullOrEmpty(s)) return null;
        var bytes = new List<byte>(s.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (char ch in s)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(ch);
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                bytes.Add((byte)((buffer >> bits) & 0xFF));
            }
        }
        return bytes.ToArray();
    }

    public static string Encode(ReadOnlySpan<byte> data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                sb.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }
}
