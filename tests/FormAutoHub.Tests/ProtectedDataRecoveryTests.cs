using FormAutoHub.Api.Auth;
using FormAutoHub.Api.Contracts;
using FormAutoHub.Api.Controllers;
using FormAutoHub.Api.Data;
using FormAutoHub.Api.Domain;
using FormAutoHub.Api.Entities;
using FormAutoHub.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.EntityFrameworkCore;

namespace FormAutoHub.Tests;

public sealed class ProtectedDataRecoveryTests : IDisposable
{
    private readonly DirectoryInfo _source = Directory.CreateTempSubdirectory("fah-source-");
    private readonly DirectoryInfo _target = Directory.CreateTempSubdirectory("fah-target-");

    [Fact]
    public async Task RecoveryAndScopedRollback_PreservePaymentAndCreditRecords()
    {
        await using var db = CreateContext();
        var source = new PaymentSecretProtector(DataProtectionProvider.Create(_source));
        var target = new PaymentSecretProtector(DataProtectionProvider.Create(_target));
        var settings = new PaymentProviderSetting
        {
            Id = Guid.NewGuid(),
            Provider = PaymentProviders.PayOS,
            ClientId = "test-client",
            EncryptedApiKey = source.Protect("test-api-key"),
            EncryptedChecksumKey = source.Protect("test-checksum-key"),
            ReturnUrl = "https://example.test/return",
            CancelUrl = "https://example.test/cancel",
            IsEnabled = true
        };
        db.Add(settings);
        db.Add(new TopupOrder { Id = Guid.NewGuid(), Status = TopupOrderStatuses.Pending });
        db.Add(new PaymentRecord { Id = Guid.NewGuid(), Provider = PaymentProviders.PayOS });
        db.Add(new CreditTransaction { Id = Guid.NewGuid(), Amount = 100 });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(AdminPaymentsController).Assembly);
        builder.Services.AddAuthentication("TestAdmin")
            .AddScheme<AuthenticationSchemeOptions, TestAdminHandler>("TestAdmin", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(db);
        builder.Services.AddSingleton<IPaymentSecretProtector>(target);
        builder.Services.AddScoped<ICurrentUserContext, AdminUser>();
        builder.Services.AddScoped<IPaymentProviderSettingsService, PaymentProviderSettingsService>();
        builder.Services.AddScoped<IAdminPaymentReportService, AdminPaymentReportService>();

        await using var app = builder.Build();
        app.UseExceptionHandler(error => error.Run(context =>
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            return Task.CompletedTask;
        }));
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        const string route = "/api/admin/payment-providers/payos";
        using var rejected = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);

        client.DefaultRequestHeaders.Add("X-Test-Admin", "true");
        using var inaccessible = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.InternalServerError, inaccessible.StatusCode);

        using var saved = await client.PutAsJsonAsync(route, new UpdatePayosProviderSettingsRequest(
            settings.ClientId, "test-api-key", "test-checksum-key",
            settings.ReturnUrl, settings.CancelUrl, settings.IsEnabled));
        saved.EnsureSuccessStatusCode();
        db.ChangeTracker.Clear();
        var response = await client.GetFromJsonAsync<PayosProviderSettingsResponse>(route);

        Assert.NotNull(response);
        Assert.True(response.HasApiKey);
        Assert.True(response.HasChecksumKey);
        var written = await db.PaymentProviderSettings.SingleAsync();
        Assert.Equal(settings.Id, written.Id);
        Assert.Equal(settings.ClientId, written.ClientId);
        Assert.Equal(settings.ReturnUrl, written.ReturnUrl);
        Assert.Equal(settings.CancelUrl, written.CancelUrl);
        Assert.Equal(settings.IsEnabled, written.IsEnabled);
        Assert.Equal("test-api-key", target.Unprotect(written.EncryptedApiKey));
        Assert.Equal("test-checksum-key", target.Unprotect(written.EncryptedChecksumKey));
        Assert.StartsWith("****", response.ApiKeyPreview);
        Assert.StartsWith("****", response.ChecksumKeyPreview);

        // The protected rollback snapshot restores only the PayOS settings row.
        db.Entry(written).CurrentValues.SetValues(settings);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        using var rolledBack = await client.GetAsync(route);
        Assert.Equal(HttpStatusCode.InternalServerError, rolledBack.StatusCode);
        var restored = await db.PaymentProviderSettings.SingleAsync();
        Assert.Equal(settings.EncryptedApiKey, restored.EncryptedApiKey);
        Assert.Equal(settings.EncryptedChecksumKey, restored.EncryptedChecksumKey);
        Assert.Equal(TopupOrderStatuses.Pending, (await db.TopupOrders.SingleAsync()).Status);
        Assert.Single(await db.PaymentRecords.ToListAsync());
        Assert.Equal(100, (await db.CreditTransactions.SingleAsync()).Amount);
    }

    [Fact]
    public async Task Verification_ChecksAllStoredSecretsAndReportsPerGroupWithoutTrackingWrites()
    {
        await using var db = CreateContext();
        var other = DataProtectionProvider.Create(_source);
        var current = DataProtectionProvider.Create(_target);
        var payos = new PaymentSecretProtector(current);
        var ai = new AiProviderSecretProtector(current);
        var google = new GoogleTokenProtector(current);
        db.Add(new PaymentProviderSetting
        {
            Id = Guid.NewGuid(),
            Provider = PaymentProviders.PayOS,
            EncryptedApiKey = payos.Protect("test-api"),
            EncryptedChecksumKey = new PaymentSecretProtector(other).Protect("test-checksum")
        });
        db.Add(new AiProviderSetting { Id = Guid.NewGuid(), EncryptedApiKey = ai.Protect("test-ai") });
        db.Add(new UserExternalLogin
        {
            Id = Guid.NewGuid(),
            Provider = "Google",
            EncryptedAccessToken = google.Protect("test-access"),
            EncryptedRefreshToken = "invalid ciphertext"
        });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await new ProtectedDataVerificationService(db, payos, ai, google).VerifyAsync(default);

        Assert.False(result.Passed);
        Assert.Equal(new ProtectedSecretCounts(2, 1), result.Payos);
        Assert.Equal(new ProtectedSecretCounts(1, 0), result.Ai);
        Assert.Equal(new ProtectedSecretCounts(2, 1), result.Google);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    private static FormAutoHubDbContext CreateContext() => new(
        new DbContextOptionsBuilder<FormAutoHubDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public void Dispose()
    {
        _source.Delete(recursive: true);
        _target.Delete(recursive: true);
    }

    private sealed class AdminUser : ICurrentUserContext
    {
        public Guid UserId { get; } = Guid.NewGuid();
        public bool IsAdmin => true;
    }

    public sealed class TestAdminHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.ContainsKey("X-Test-Admin"))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Admin")], Scheme.Name);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
