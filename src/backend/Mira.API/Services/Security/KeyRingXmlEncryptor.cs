using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;

namespace Mira.API.Services.Security;

public sealed class KeyRingXmlEncryptor(IConfiguration configuration) : IXmlEncryptor
{
    private readonly byte[] _key = ReadKey(configuration);

    public EncryptedXmlInfo Encrypt(XElement plaintextElement)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plaintext = Encoding.UTF8.GetBytes(plaintextElement.ToString(SaveOptions.DisableFormatting));
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];

        using var aes = new AesGcm(_key, tag.Length);
        aes.Encrypt(nonce, plaintext, ciphertext, tag);
        CryptographicOperations.ZeroMemory(plaintext);

        return new EncryptedXmlInfo(
            new XElement("aesGcm",
                new XAttribute("nonce", Convert.ToBase64String(nonce)),
                new XAttribute("tag", Convert.ToBase64String(tag)),
                Convert.ToBase64String(ciphertext)),
            typeof(KeyRingXmlDecryptor));
    }

    internal static byte[] ReadKey(IConfiguration configuration)
    {
        var value = configuration["DataProtection:Key"]
            ?? throw new InvalidOperationException("DataProtection:Key was not configured.");
        var key = Convert.FromBase64String(value);
        return key.Length == 32
            ? key
            : throw new InvalidOperationException("DataProtection:Key must contain 32 random bytes.");
    }
}

public sealed class KeyRingXmlDecryptor(IServiceProvider services) : IXmlDecryptor
{
    public XElement Decrypt(XElement encryptedElement)
    {
        var key = KeyRingXmlEncryptor.ReadKey(services.GetRequiredService<IConfiguration>());
        var nonce = Convert.FromBase64String((string?)encryptedElement.Attribute("nonce") ?? "");
        var tag = Convert.FromBase64String((string?)encryptedElement.Attribute("tag") ?? "");
        var ciphertext = Convert.FromBase64String(encryptedElement.Value);
        var plaintext = new byte[ciphertext.Length];

        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
            using var stream = new MemoryStream(plaintext);
            return XElement.Load(stream);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
