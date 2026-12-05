using System.Security.Cryptography;
using System.Text;

namespace GarminStats.Api.Security;

public interface ISecretProtector
{
    /// <summary>Encrypts <paramref name="plaintext"/> binding it to <paramref name="context"/> (e.g. the user id).</summary>
    string Protect(string plaintext, string context);
    string Unprotect(string protectedValue, string context);
}

/// <summary>
/// AES-256-GCM authenticated encryption with a versioned key ring (rotation-friendly).
/// Format: v1.{keyId}.{base64(nonce|tag|ciphertext)}. The context is authenticated as AAD, so a
/// ciphertext copied to another user's row fails to decrypt. Keys come from configuration/env, never from the database.
/// </summary>
public sealed class SecretProtector : ISecretProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly Dictionary<string, byte[]> _keys = new(StringComparer.Ordinal);
    private readonly string _activeKeyId;

    public SecretProtector(IConfiguration config)
    {
        var section = config.GetSection("Security:EncryptionKeys");
        foreach (var child in section.GetChildren())
        {
            var raw = child.Value;
            if (string.IsNullOrWhiteSpace(raw)) continue;
            byte[] key;
            try { key = Convert.FromBase64String(raw); }
            catch (FormatException) { throw new InvalidOperationException($"Encryption key '{child.Key}' is not valid base64."); }
            if (key.Length != 32) throw new InvalidOperationException($"Encryption key '{child.Key}' must be 32 bytes (base64 of 256 bits).");
            _keys[child.Key] = key;
        }
        _activeKeyId = config["Security:ActiveKeyId"] ?? "";
        if (_keys.Count == 0 || !_keys.ContainsKey(_activeKeyId))
            throw new InvalidOperationException(
                "Missing encryption key. Set Security__ActiveKeyId and Security__EncryptionKeys__<id> (base64, 32 bytes). Generate one with: openssl rand -base64 32");
    }

    public string Protect(string plaintext, string context)
    {
        var key = _keys[_activeKeyId];
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var data = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[data.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, data, cipher, tag, Encoding.UTF8.GetBytes(context));
        var blob = new byte[NonceSize + TagSize + cipher.Length];
        nonce.CopyTo(blob, 0);
        tag.CopyTo(blob, NonceSize);
        cipher.CopyTo(blob, NonceSize + TagSize);
        return $"v1.{_activeKeyId}.{Convert.ToBase64String(blob)}";
    }

    public string Unprotect(string protectedValue, string context)
    {
        var parts = protectedValue.Split('.', 3);
        if (parts.Length != 3 || parts[0] != "v1") throw new CryptographicException("Unsupported secret format.");
        if (!_keys.TryGetValue(parts[1], out var key)) throw new CryptographicException("Unknown encryption key id.");
        var blob = Convert.FromBase64String(parts[2]);
        if (blob.Length < NonceSize + TagSize) throw new CryptographicException("Corrupt secret.");
        var nonce = blob.AsSpan(0, NonceSize);
        var tag = blob.AsSpan(NonceSize, TagSize);
        var cipher = blob.AsSpan(NonceSize + TagSize);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(nonce, cipher, tag, plain, Encoding.UTF8.GetBytes(context));
        return Encoding.UTF8.GetString(plain);
    }
}
