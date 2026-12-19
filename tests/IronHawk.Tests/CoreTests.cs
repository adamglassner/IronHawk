using System.Text;
using System.Text.Json.Nodes;
using IronHawk.Core;
using Xunit;

namespace IronHawk.Tests;

public class OtpTests
{
    // RFC 6238 Appendix B (8 digits). Keys are the ASCII strings the RFC uses, repeated to each hash's size.
    private static readonly byte[] Sha1Key = Encoding.ASCII.GetBytes("12345678901234567890");
    private static readonly byte[] Sha256Key = Encoding.ASCII.GetBytes("12345678901234567890123456789012");
    private static readonly byte[] Sha512Key = Encoding.ASCII.GetBytes("1234567890123456789012345678901234567890123456789012345678901234");

    [Theory]
    [InlineData(59, "94287082", "46119246", "90693936")]
    [InlineData(1111111109, "07081804", "68084774", "25091201")]
    [InlineData(1111111111, "14050471", "67062674", "99943326")]
    [InlineData(1234567890, "89005924", "91819424", "93441116")]
    [InlineData(2000000000, "69279037", "90698825", "38618901")]
    [InlineData(20000000000, "65353130", "77737706", "47863826")]
    public void Rfc6238(long time, string sha1, string sha256, string sha512)
    {
        Assert.Equal(sha1, Otp.Totp(Sha1Key, time, 30, 8, "SHA1"));
        Assert.Equal(sha256, Otp.Totp(Sha256Key, time, 30, 8, "SHA256"));
        Assert.Equal(sha512, Otp.Totp(Sha512Key, time, 30, 8, "SHA512"));
    }

    [Fact]
    public void Rfc4226()
    {
        string[] expected = ["755224", "287082", "359152", "969429", "338314", "254676", "287922", "162583", "399871", "520489"];
        for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], Otp.Hotp(Sha1Key, i));
    }

    [Fact]
    public void Base32RoundTripAndForgiveness()
    {
        Assert.Equal(Sha1Key, Base32.Decode("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"));
        Assert.Equal(Sha1Key, Base32.Decode("gezd gnbv gy3t qojq-gezd gnbv gy3t qojq=="));
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Base32.Encode(Sha1Key));
        Assert.Null(Base32.Decode("ABC1"));   // 1 isn't base32
        Assert.Equal("MZXW6", Base32.Encode("foo"u8));
    }

    [Fact]
    public void SecondsLeftAndGrouping()
    {
        Assert.Equal(30, Otp.SecondsLeft(60));
        Assert.Equal(1, Otp.SecondsLeft(89));
        Assert.Equal("123 456", Otp.Group("123456"));
        Assert.Equal("1234 5678", Otp.Group("12345678"));
    }
}

public class UriTests
{
    [Fact]
    public void ParsesAFullLink()
    {
        var a = OtpUri.Parse("otpauth://totp/ACME%20Co:john.doe@email.com?secret=HXDMVJECJJWSRB3HWIZR4IFUGFTMXBOZ&issuer=ACME%20Co&algorithm=SHA256&digits=8&period=60");
        Assert.Equal("ACME Co", a.Issuer);
        Assert.Equal("john.doe@email.com", a.Name);
        Assert.Equal("HXDMVJECJJWSRB3HWIZR4IFUGFTMXBOZ", a.Secret);
        Assert.Equal("SHA256", a.Algorithm);
        Assert.Equal(8, a.Digits);
        Assert.Equal(60, a.Period);
    }

    [Fact]
    public void IssuerFromLabelAndDefaults()
    {
        var a = OtpUri.Parse("otpauth://totp/Example:alice@google.com?secret=jbsw y3dp ehpk 3pxp");
        Assert.Equal("Example", a.Issuer);
        Assert.Equal("alice@google.com", a.Name);
        Assert.Equal("JBSWY3DPEHPK3PXP", a.Secret);
        Assert.Equal(("SHA1", 6, 30), (a.Algorithm, a.Digits, a.Period));
    }

    [Fact]
    public void RoundTripsThroughToUri()
    {
        var a = new OtpAccount { Issuer = "Big & Co", Name = "me@x.com", Secret = "JBSWY3DPEHPK3PXP", Digits = 8, Algorithm = "SHA512" };
        Assert.Null(a.Validate());
        var b = OtpUri.Parse(a.ToUri());
        Assert.Equal((a.Issuer, a.Name, a.Secret, a.Digits, a.Algorithm, a.Period), (b.Issuer, b.Name, b.Secret, b.Digits, b.Algorithm, b.Period));
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("otpauth://hotp/X?secret=JBSWY3DPEHPK3PXP&counter=1")]
    [InlineData("otpauth://totp/X")]
    [InlineData("otpauth://totp/X?secret=NOT*BASE32")]
    [InlineData("otpauth-migration://offline?data=abc")]
    public void RejectsWithAMessage(string link)
    {
        var ex = Assert.Throws<FormatException>(() => OtpUri.Parse(link));
        Assert.False(string.IsNullOrWhiteSpace(ex.Message));
    }

    [Fact]
    public void FindsLinksInText()
    {
        string text = "Exported:\notpauth://totp/A:a?secret=JBSWY3DPEHPK3PXP\n\n\"otpauth://totp/B?secret=GEZDGNBVGY3TQOJQ&issuer=B\"\notpauth://hotp/C?secret=JBSWY3DPEHPK3PXP";
        var list = OtpUri.ParseMany(text, out int skipped);
        Assert.Equal(["A", "B"], list.Select(a => a.Issuer));
        Assert.Equal(1, skipped);
    }
}

public class FileTests
{
    private static List<OtpAccount> Sample() =>
    [
        new() { Issuer = "GitHub", Name = "alex", Secret = "JBSWY3DPEHPK3PXP" },
        new() { Issuer = "Contoso", Name = "alex@contoso.com", Secret = "GEZDGNBVGY3TQOJQ", Digits = 8, Period = 60, Algorithm = "SHA256" },
    ];

    [Fact]
    public void AccountFileRoundTrip()
    {
        byte[] key = Seal.Random(32);
        var f = new AccountFile { WrappedKey = "dGVzdA==" };
        f.SealAccounts(key, Sample());
        var back = AccountFile.Parse(f.ToJson());
        Assert.Equal("device", back.Protection);
        var list = back.OpenAccounts(key);
        Assert.Equal(["GitHub", "Contoso"], list.Select(a => a.Issuer));
        Assert.Equal(Sample()[1].CodeAt(1_700_000_000), list[1].CodeAt(1_700_000_000));
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => back.OpenAccounts(Seal.Random(32)));
    }

    [Fact]
    public void BackupRoundTripAndWrongPassword()
    {
        string json = Backup.Create(Sample(), "correct horse", iterations: 20_000);
        Assert.True(Backup.IsBackup(json));
        Assert.DoesNotContain("JBSWY3DPEHPK3PXP", json);
        Assert.Equal(2, Backup.Open(json, "correct horse").Count);
        Assert.Throws<WrongPasswordException>(() => Backup.Open(json, "wrong"));
        Assert.Throws<FormatException>(() => Backup.Open("{\"format\":\"other\"}", "x"));
    }

    [Fact]
    public void TamperedBackupFails()
    {
        var o = JsonNode.Parse(Backup.Create(Sample(), "pw", iterations: 20_000))!.AsObject();
        string data = (string)o["data"]!;
        char c = data[10] == 'A' ? 'B' : 'A';
        o["data"] = data[..10] + c + data[11..];
        Assert.Throws<WrongPasswordException>(() => Backup.Open(o.ToJsonString(), "pw"));
    }

    /// <summary>tests/vectors.json is written by IronHawk for Android's tests (mobile/test/vectors_test.dart).</summary>
    [Fact]
    public void OpensAnAndroidBackup()
    {
        var v = JsonNode.Parse(File.ReadAllText("vectors.json"))!;
        var accounts = Backup.Open(v["backup"]!.ToJsonString(), (string)v["password"]!);
        Assert.Equal((int)v["count"]!, accounts.Count);
        foreach (var c in v["codes"]!.AsArray())
            Assert.Equal((string)c!["code"]!, accounts.First(a => a.Issuer == (string)c["issuer"]!).CodeAt((long)c["time"]!));
    }
}
