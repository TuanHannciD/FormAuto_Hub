using System.Security.Cryptography;
using FormAutoHub.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace FormAutoHub.Api.Services;

public sealed record ProtectedSecretCounts(int Checked, int Unreadable);

public sealed record ProtectedDataVerificationResult(
    ProtectedSecretCounts Payos,
    ProtectedSecretCounts Ai,
    ProtectedSecretCounts Google)
{
    public bool Passed => Payos.Unreadable == 0 && Ai.Unreadable == 0 && Google.Unreadable == 0;
}

public sealed class ProtectedDataVerificationService(
    FormAutoHubDbContext db,
    IPaymentSecretProtector paymentProtector,
    IAiProviderSecretProtector aiProtector,
    IGoogleTokenProtector googleProtector)
{
    public async Task<ProtectedDataVerificationResult> VerifyAsync(CancellationToken cancellationToken)
    {
        var payos = await VerifyGroupAsync(
            db.PaymentProviderSettings.AsNoTracking().Select(row => (string?)row.EncryptedApiKey)
                .Concat(db.PaymentProviderSettings.AsNoTracking().Select(row => (string?)row.EncryptedChecksumKey)),
            paymentProtector.Unprotect, cancellationToken);
        var ai = await VerifyGroupAsync(
            db.AiProviderSettings.AsNoTracking().Select(row => (string?)row.EncryptedApiKey),
            aiProtector.Unprotect, cancellationToken);
        var google = await VerifyGroupAsync(
            db.UserExternalLogins.AsNoTracking().Select(row => row.EncryptedAccessToken)
                .Concat(db.UserExternalLogins.AsNoTracking().Select(row => row.EncryptedRefreshToken)),
            googleProtector.Unprotect, cancellationToken);

        return new(payos, ai, google);
    }

    private static async Task<ProtectedSecretCounts> VerifyGroupAsync(
        IQueryable<string?> encryptedValues,
        Func<string, string> unprotect,
        CancellationToken cancellationToken)
    {
        var count = 0;
        var unreadable = 0;
        await foreach (var value in encryptedValues.AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            count++;
            try
            {
                _ = unprotect(value);
            }
            catch (Exception exception) when (exception is CryptographicException or FormatException)
            {
                unreadable++;
            }
        }

        return new(count, unreadable);
    }
}
