using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;

namespace FormAutoHub.Api.Configuration;

public static class DataProtectionServiceCollectionExtensions
{
    public static IServiceCollection AddFormAutoHubDataProtection(
        this IServiceCollection services,
        IConfiguration configuration,
        bool readOnly = false)
    {
        var settings = configuration.GetSection("DataProtection");
        var dataProtection = services.AddDataProtection();

        if (readOnly)
        {
            dataProtection.DisableAutomaticKeyGeneration();
        }

        var keysPath = settings["KeysPath"];
        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            if (!readOnly)
            {
                Directory.CreateDirectory(keysPath);
            }

            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        var certificatePath = settings["CertificatePath"];
        var previousCertificates = settings.GetSection("PreviousCertificates").GetChildren().ToArray();
        if (!string.IsNullOrWhiteSpace(certificatePath) || previousCertificates.Length > 0)
        {
            if (string.IsNullOrWhiteSpace(keysPath))
            {
                throw new InvalidOperationException("Data Protection certificates require an explicit key directory.");
            }

            var certificates = new List<X509Certificate2>();
            if (!string.IsNullOrWhiteSpace(certificatePath))
            {
                var certificate = LoadCertificate(certificatePath, settings["CertificatePasswordFile"]);
                dataProtection.ProtectKeysWithCertificate(certificate);
                certificates.Add(certificate);
            }

            foreach (var previous in previousCertificates)
            {
                certificates.Add(LoadCertificate(previous["Path"], previous["PasswordFile"]));
            }

            dataProtection.UnprotectKeysWithAnyCertificate(certificates.ToArray());
        }

        return services;
    }

    private static X509Certificate2 LoadCertificate(string? path, string? passwordFile)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(passwordFile))
        {
            throw new InvalidOperationException("Data Protection certificates require a path and password file.");
        }

        var password = File.ReadAllText(passwordFile).TrimEnd('\r', '\n');
        var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.EphemeralKeySet);
        if (!certificate.HasPrivateKey)
        {
            certificate.Dispose();
            throw new InvalidOperationException("A Data Protection certificate is missing its private key.");
        }

        return certificate;
    }
}
