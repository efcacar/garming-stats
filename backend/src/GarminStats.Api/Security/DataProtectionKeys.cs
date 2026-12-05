using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Options;

namespace GarminStats.Api.Security;

/// <summary>
/// The ASP.NET Data Protection key ring (it signs/encrypts the session cookie) lives in PostgreSQL, never on disk.
/// Each key is additionally encrypted with the same env-supplied AES-GCM key ring as the Garmin tokens, so a database
/// dump alone cannot be used to forge session cookies.
/// </summary>
public sealed class SecretXmlEncryptor(ISecretProtector protector) : IXmlEncryptor
{
    public const string Context = "dataprotection-key-ring";

    public EncryptedXmlInfo Encrypt(XElement plaintextElement)
    {
        var element = new XElement("secret", protector.Protect(plaintextElement.ToString(SaveOptions.DisableFormatting), Context));
        return new EncryptedXmlInfo(element, typeof(SecretXmlDecryptor));
    }
}

public sealed class SecretXmlDecryptor(IServiceProvider services) : IXmlDecryptor
{
    public XElement Decrypt(XElement encryptedElement)
    {
        var protector = services.GetRequiredService<ISecretProtector>();
        return XElement.Parse(protector.Unprotect(encryptedElement.Value, SecretXmlEncryptor.Context));
    }
}

public static class DataProtectionSetup
{
    public static IServiceCollection AddDbDataProtection(this IServiceCollection services)
    {
        services.AddDataProtection().SetApplicationName("garmin-stats").PersistKeysToDbContext<Data.AppDbContext>();
        services.AddOptions<KeyManagementOptions>().Configure<IServiceProvider>((o, sp) =>
            o.XmlEncryptor = new SecretXmlEncryptor(sp.GetRequiredService<ISecretProtector>()));
        return services;
    }
}
