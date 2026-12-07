using System.Security.Cryptography;
using System.Xml.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mira.API.Services.Security;
using Xunit;

namespace Mira.API.Tests;

public sealed class KeyRingXmlEncryptorTests
{
    [Fact]
    public void EncryptsAndAuthenticatesThePersistedXml()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["DataProtection:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            }).Build();
        using var services = new ServiceCollection().AddSingleton(configuration).BuildServiceProvider();
        var encryptor = new KeyRingXmlEncryptor(configuration);
        var decryptor = new KeyRingXmlDecryptor(services);
        var plaintext = new XElement("key", "private-data");

        var first = encryptor.Encrypt(plaintext).EncryptedElement;
        var second = encryptor.Encrypt(plaintext).EncryptedElement;

        Assert.NotEqual(first.Attribute("nonce")?.Value, second.Attribute("nonce")?.Value);
        Assert.DoesNotContain("private-data", first.ToString());
        Assert.True(XNode.DeepEquals(plaintext, decryptor.Decrypt(first)));

        var tampered = Convert.FromBase64String(first.Value);
        tampered[0] ^= 1;
        first.Value = Convert.ToBase64String(tampered);
        Assert.ThrowsAny<CryptographicException>(() => decryptor.Decrypt(first));
    }
}
