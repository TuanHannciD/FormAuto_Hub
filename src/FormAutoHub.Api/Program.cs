using FormAutoHub.Api.Data;
using FormAutoHub.Api.Auth;
using FormAutoHub.Api.Configuration;
using FormAutoHub.Api.Integrations.AI;
using FormAutoHub.Api.Integrations.GoogleForms;
using FormAutoHub.Api.Integrations.Google;
using FormAutoHub.Api.Services;
using FormAutoHub.Api.Services.Nckh;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Text;

var verifyProtectedData = args.Contains("--verify-protected-data", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(verifyProtectedData ? [] : args);

if (verifyProtectedData)
{
    builder.Logging.ClearProviders();
}

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string ''DefaultConnection'' is not configured.");

var allowedCorsOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>()
    ?? [
        "http://localhost:3000",
        "http://localhost:3001",
        "http://localhost:3020",
        "http://localhost:5173",
        "http://127.0.0.1:3000",
        "http://127.0.0.1:3001",
        "http://127.0.0.1:3020",
        "http://127.0.0.1:5173",
        "https://*.trycloudflare.com",
        "https://*.servertun.pp.ua"
    ];

builder.Services.AddControllers();
builder.Services.AddFormAutoHubDataProtection(builder.Configuration, readOnly: verifyProtectedData);
builder.Services.AddScoped<ProtectedDataVerificationService>();
builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection(AuthOptions.SectionName));
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy
            .WithOrigins(allowedCorsOrigins)
            .SetIsOriginAllowedToAllowWildcardSubdomains()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
builder.Services.AddDbContext<FormAutoHubDbContext>(options =>
    options.UseSqlServer(connectionString, sqlOptions =>
    {
        sqlOptions.EnableRetryOnFailure();
    }));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var authOptions = builder.Configuration.GetSection(AuthOptions.SectionName).Get<AuthOptions>() ?? new AuthOptions();
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = authOptions.Issuer,
            ValidAudience = authOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(authOptions.SigningKey)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserContext, HttpCurrentUserContext>();
builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IGoogleIdentityVerifier, GoogleIdentityVerifier>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IPackageService, PackageService>();
builder.Services.AddScoped<ITopupOrderService, TopupOrderService>();
builder.Services.AddScoped<IAdminTopupOrderService, AdminTopupOrderService>();
builder.Services.AddScoped<AdminCreditOperationsService>();
builder.Services.AddScoped<TopupEvidenceService>();
builder.Services.AddScoped<ICreditService, CreditService>();
builder.Services.AddScoped<ICreditReservationService, CreditReservationService>();
builder.Services.AddScoped<ISubmissionSettlementService, SubmissionSettlementService>();
builder.Services.AddScoped<IProfileService, ProfileService>();
builder.Services.AddScoped<IPaymentSecretProtector, PaymentSecretProtector>();
builder.Services.AddScoped<IPaymentProviderSettingsService, PaymentProviderSettingsService>();
builder.Services.AddScoped<IAiProviderSecretProtector, AiProviderSecretProtector>();
builder.Services.AddScoped<IAiProviderSettingsService, AiProviderSettingsService>();
builder.Services.AddScoped<IPayosSignatureService, PayosSignatureService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IAdminPaymentReportService, AdminPaymentReportService>();
builder.Services.AddScoped<IFormProjectService, FormProjectService>();
builder.Services.AddScoped<IAnswerRuleService, AnswerRuleService>();
builder.Services.AddScoped<IResponseGenerationService, ResponseGenerationService>();
builder.Services.AddScoped<IGenerationBatchWriter, GenerationBatchWriter>();
builder.Services.AddScoped<IGenerationHistoryService, GenerationHistoryService>();
builder.Services.AddScoped<IAiPromptGuardService, AiPromptGuardService>();
builder.Services.AddScoped<IAiOutputValidator, AiOutputValidator>();
builder.Services.AddScoped<IAiPromptProfileService, AiPromptProfileService>();

var aiProviderAdapter = builder.Configuration["AI:ProviderAdapter"];
if (string.Equals(aiProviderAdapter, "Deterministic", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddScoped<IAiProviderAdapter, DeterministicAiProviderAdapter>();
}
else if (string.Equals(aiProviderAdapter, "OpenAICompatible", StringComparison.OrdinalIgnoreCase))
{
    var aiTimeoutSeconds = builder.Configuration.GetValue<int>("AI:RequestTimeoutSeconds", 300);
    builder.Services.AddHttpClient<IAiProviderAdapter, OpenAiCompatibleProviderAdapter>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(aiTimeoutSeconds);
    });
}
else
{
    builder.Services.AddScoped<IAiProviderAdapter, DisabledAiProviderAdapter>();
}
builder.Services.AddScoped<IAiGenerationService, AiGenerationService>();
builder.Services.AddScoped<IAiAnalyticsService, AiAnalyticsService>();
builder.Services.AddScoped<SubmissionService>();
builder.Services.AddScoped<ISubmissionService>(services => services.GetRequiredService<SubmissionService>());
builder.Services.AddScoped<IDirectRuleSubmissionService, DirectRuleSubmissionService>();
builder.Services.AddScoped<ISubmissionCompatibilityService, SubmissionCompatibilityService>();
builder.Services.AddHttpClient<IGoogleFormsClient, GoogleFormsClient>()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient<IPayosClient, PayosClient>();

builder.Services.AddScoped<IGoogleTokenProtector, GoogleTokenProtector>();
builder.Services.AddHttpClient<IGoogleOAuthService, GoogleOAuthService>();
builder.Services.AddHttpClient<IGoogleFormsApiService, GoogleFormsApiService>();
builder.Services.AddScoped<IResearchFormService, ResearchFormService>();
builder.Services.AddScoped<IResearchModelService, ResearchModelService>();
builder.Services.AddScoped<IResearchCanvasService, ResearchCanvasService>();
builder.Services.AddScoped<IResearchDataService, ResearchDataService>();
builder.Services.AddScoped<IResearchExportService, ResearchExportService>();

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

var app = builder.Build();

if (verifyProtectedData)
{
    try
    {
        var keysPath = app.Configuration["DataProtection:KeysPath"];
        if (string.IsNullOrWhiteSpace(keysPath) || !Directory.Exists(keysPath) ||
            !Directory.EnumerateFiles(keysPath, "key-*.xml").Any())
        {
            Console.Error.WriteLine("Protected data verification requires an existing, nonempty key ring.");
            Environment.ExitCode = 2;
            return;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var scope = app.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<FormAutoHubDbContext>().Database;
        var expectedDatabase = app.Configuration["FORMAUTO_EXPECTED_DATABASE"];
        if (string.IsNullOrWhiteSpace(expectedDatabase) ||
            !string.Equals(expectedDatabase, database.GetDbConnection().Database, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Protected data verification requires the expected database name.");
            Environment.ExitCode = 2;
            return;
        }

        var pendingMigrations = await database.GetPendingMigrationsAsync(timeout.Token);
        if (pendingMigrations.Any())
        {
            Console.Error.WriteLine("Protected data verification requires a database with the candidate release's migrations applied.");
            Environment.ExitCode = 2;
            return;
        }

        var result = await scope.ServiceProvider.GetRequiredService<ProtectedDataVerificationService>()
            .VerifyAsync(timeout.Token);
        Console.WriteLine($"PayOS: {result.Payos.Checked} checked, {result.Payos.Unreadable} unreadable");
        Console.WriteLine($"AI: {result.Ai.Checked} checked, {result.Ai.Unreadable} unreadable");
        Console.WriteLine($"Google OAuth: {result.Google.Checked} checked, {result.Google.Unreadable} unreadable");
        Environment.ExitCode = result.Passed ? 0 : 1;
    }
    catch (Exception)
    {
        // This command is used in CI and must not echo database, account, or key details.
        Console.Error.WriteLine("Protected data verification could not run.");
        Environment.ExitCode = 2;
    }
    return;
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FormAutoHubDbContext>();
    db.Database.Migrate();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllers();

app.Run();
