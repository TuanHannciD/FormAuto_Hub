using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FormAutoHub.Api.Configuration;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FormAutoHub.Tests;

public sealed class DataProtectionCertificateTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("fah-certificate-");

    [Fact]
    public void Rotation_ReadsLegacyAndCurrentKeysWithPreviousCertificate()
    {
        var keysPath = _folder.CreateSubdirectory("keys").FullName;
        var olderCertificate = CreateCertificate("older");
        var newerCertificate = CreateCertificate("newer");
        var settings = new Dictionary<string, string?> { ["DataProtection:KeysPath"] = keysPath };

        using var legacy = BuildServices(settings);
        var oldPayload = Protector(legacy).Protect("test-legacy");

        settings["DataProtection:CertificatePath"] = olderCertificate.Path;
        settings["DataProtection:CertificatePasswordFile"] = olderCertificate.PasswordFile;

        using var older = BuildServices(settings);
        var now = DateTimeOffset.UtcNow;
        var protectedKey = older.GetRequiredService<IKeyManager>().CreateNewKey(now, now.AddDays(90));
        var protectedPayload = Protector(older).Protect("test-protected");
        var protectedXml = File.ReadAllText(Path.Combine(keysPath, $"key-{protectedKey.KeyId:D}.xml"));
        Assert.Contains("EncryptedXmlDecryptor", protectedXml);
        Assert.Equal("test-legacy", Protector(older).Unprotect(oldPayload));

        settings["DataProtection:CertificatePath"] = newerCertificate.Path;
        settings["DataProtection:CertificatePasswordFile"] = newerCertificate.PasswordFile;

        using var wrong = BuildServices(settings);
        Assert.Throws<CryptographicException>(() => Protector(wrong).Unprotect(protectedPayload));

        settings["DataProtection:PreviousCertificates:0:Path"] = olderCertificate.Path;
        settings["DataProtection:PreviousCertificates:0:PasswordFile"] = olderCertificate.PasswordFile;

        using var rotated = BuildServices(settings);
        Assert.Equal("test-legacy", Protector(rotated).Unprotect(oldPayload));
        Assert.Equal("test-protected", Protector(rotated).Unprotect(protectedPayload));
    }

    private (string Path, string PasswordFile) CreateCertificate(string name)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}.test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var path = Path.Combine(_folder.FullName, $"{name}.pfx");
        var passwordFile = Path.Combine(_folder.FullName, $"{name}.password");
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pfx, password));
        File.WriteAllText(passwordFile, password);
        return (path, passwordFile);
    }

    private static IDataProtector Protector(ServiceProvider provider) =>
        provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("FormAutoHub.Tests.Certificate");

    private static ServiceProvider BuildServices(Dictionary<string, string?> settings) =>
        new ServiceCollection().AddFormAutoHubDataProtection(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build()).BuildServiceProvider();

    public void Dispose() => _folder.Delete(recursive: true);
}
