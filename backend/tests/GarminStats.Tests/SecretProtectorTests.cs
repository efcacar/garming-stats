using System.Security.Cryptography;
using GarminStats.Api.Security;
using Microsoft.Extensions.Configuration;

namespace GarminStats.Tests;

public class SecretProtectorTests
{
    private static string Key(byte seed) => Convert.ToBase64String(Enumerable.Repeat(seed, 32).Select(b => b).ToArray());

    private static SecretProtector Make(string active, params (string id, string key)[] keys)
    {
        var d = new Dictionary<string, string?> { ["Security:ActiveKeyId"] = active };
        foreach (var (id, key) in keys) d[$"Security:EncryptionKeys:{id}"] = key;
        return new SecretProtector(new ConfigurationBuilder().AddInMemoryCollection(d).Build());
    }

    [Fact]
    public void RoundTrips()
    {
        var p = Make("k1", ("k1", Key(1)));
        var enc = p.Protect("token-secreto", "user-1");
        Assert.DoesNotContain("token-secreto", enc);
        Assert.Equal("token-secreto", p.Unprotect(enc, "user-1"));
    }

    [Fact]
    public void RejectsOtherUserContext()
    {
        var p = Make("k1", ("k1", Key(1)));
        var enc = p.Protect("token", "user-1");
        Assert.ThrowsAny<CryptographicException>(() => p.Unprotect(enc, "user-2"));
    }

    [Fact]
    public void DetectsTampering()
    {
        var p = Make("k1", ("k1", Key(1)));
        var enc = p.Protect("token", "u");
        var tampered = enc[..^2] + (enc[^2] == 'A' ? "B=" : "A=");
        Assert.ThrowsAny<Exception>(() => p.Unprotect(tampered, "u"));
    }

    [Fact]
    public void SupportsKeyRotation()
    {
        var old = Make("k1", ("k1", Key(1))).Protect("token", "u");
        var rotated = Make("k2", ("k1", Key(1)), ("k2", Key(2)));
        Assert.Equal("token", rotated.Unprotect(old, "u"));
        Assert.StartsWith("v1.k2.", rotated.Protect("x", "u"));
    }

    [Fact]
    public void FailsFastWithoutValidKey()
    {
        Assert.Throws<InvalidOperationException>(() => Make("k1"));
        Assert.Throws<InvalidOperationException>(() => Make("k1", ("k1", Convert.ToBase64String(new byte[16]))));
    }

    [Fact]
    public void NonceIsUniquePerEncryption()
    {
        var p = Make("k1", ("k1", Key(1)));
        Assert.NotEqual(p.Protect("same", "u"), p.Protect("same", "u"));
    }
}
