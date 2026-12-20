using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Encodings.Web;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Tests;

/// <summary>
/// Provides an in-memory ASP.NET Core test host for <see cref="Program"/> backed by an isolated temporary SQLite database.
/// </summary>
/// <param name="environmentName">The hosting environment name to run under.</param>
/// <param name="configurationOverrides">Optional in-memory configuration overrides.</param>
/// <param name="enforceRealAuth">When <see langword="true"/>, enforces real JWT Bearer and API Key authentication without any test auth stub.</param>
public sealed class TestServerFactory(
    string environmentName = "Production",
    IReadOnlyDictionary<string, string?>? configurationOverrides = null,
    bool enforceRealAuth = false) : WebApplicationFactory<Program>
{
    /// <summary>
    /// Deterministic 512-bit Base64 test signing key used only by automated tests.
    /// </summary>
    internal const string DefaultTestJwtKey = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZWYwMTIzNDU2Nzg5YWJjZGVmMDEyMzQ1Njc4OWFiY2RlZg==";

    /// <summary>
    /// Isolated temporary SQLite file path allocated for this factory instance.
    /// </summary>
    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"automaui-server-test-{Guid.NewGuid():N}.db");

    /// <summary>
    /// Isolated temporary directory for Data Protection and Secret Store key rings.
    /// </summary>
    private readonly string _keyDirectory = Path.Combine(
        Path.GetTempPath(),
        $"automaui-server-keys-{Guid.NewGuid():N}");

    /// <summary>
    /// Gets the in-memory fake email sender capturing transactional emails dispatched by the test host.
    /// </summary>
    public RecordingEmailSender EmailSender { get; } = new();

    /// <summary>
    /// Configures the web host environment, isolated SQLite connection string, fake SMTP sender, and optional test auth handler.
    /// </summary>
    /// <param name="builder">The web host builder to configure.</param>
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environmentName);

        builder.ConfigureServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(TestFaultController).Assembly);
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(EmailSender);

            if (!enforceRealAuth)
            {
                services.AddAuthentication(static options =>
                {
                    options.DefaultAuthenticateScheme = TestRootAuthenticationHandler.SchemeName;
                    options.DefaultChallengeScheme = TestRootAuthenticationHandler.SchemeName;
                })
                .AddScheme<AuthenticationSchemeOptions, TestRootAuthenticationHandler>(
                    TestRootAuthenticationHandler.SchemeName,
                    static _ => { });
            }
        });

        builder.ConfigureAppConfiguration((_, configBuilder) =>
        {
            var defaults = new Dictionary<string, string?>
            {
                ["Database:ConnectionString"] = $"Data Source={_databasePath}",
                ["Database:AutoMigrateOnStartup"] = "true",
                ["Jwt:SigningKey"] = DefaultTestJwtKey,
                ["SecretProtection:KeyDirectory"] = _keyDirectory,
                ["SecretProtection:MasterKey"] = DefaultTestJwtKey
            };

            configBuilder.AddInMemoryCollection(defaults);

            if (configurationOverrides is not null)
            {
                configBuilder.AddInMemoryCollection(configurationOverrides);
            }
        });
    }

    /// <summary>
    /// Installs the test-only Root authentication handler and fake email sender for legacy non-auth integration tests.
    /// </summary>
    internal static void AddTestRootAuthAndFakeEmail(IServiceCollection services)
    {
        services.RemoveAll<IEmailSender>();
        services.AddSingleton<IEmailSender, RecordingEmailSender>();
        services.AddAuthentication(static options =>
        {
            options.DefaultAuthenticateScheme = TestRootAuthenticationHandler.SchemeName;
            options.DefaultChallengeScheme = TestRootAuthenticationHandler.SchemeName;
        })
        .AddScheme<AuthenticationSchemeOptions, TestRootAuthenticationHandler>(
            TestRootAuthenticationHandler.SchemeName,
            static _ => { });
    }

    /// <summary>
    /// Disposes the test host and deletes the isolated temporary SQLite database file.
    /// </summary>
    /// <returns>A task representing asynchronous disposal.</returns>
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        SqliteConnection.ClearAllPools();
        DeleteIfExists(_databasePath);
        DeleteIfExists($"{_databasePath}-wal");
        DeleteIfExists($"{_databasePath}-shm");
        if (Directory.Exists(_keyDirectory))
        {
            try { Directory.Delete(_keyDirectory, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>
    /// Deletes a temporary file if it exists, ignoring transient file lock cleanup issues.
    /// </summary>
    /// <param name="path">The file path to remove.</param>
    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path))
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
        }
    }
}

/// <summary>
/// Test-only fake <see cref="IEmailSender"/> recording all outgoing transactional emails in memory without network/SMTP access.
/// </summary>
public sealed class RecordingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<RecordedEmail> _sent = new();

    /// <summary>
    /// Gets or sets a value indicating whether <see cref="SendAsync"/> should simulate an SMTP delivery failure.
    /// </summary>
    public bool SimulateFailure { get; set; }

    /// <summary>
    /// Gets all recorded emails in chronological order.
    /// </summary>
    public IReadOnlyList<RecordedEmail> SentEmails => _sent.ToArray();

    /// <summary>
    /// Records the outgoing email in memory or throws if <see cref="SimulateFailure"/> is enabled.
    /// </summary>
    public Task SendAsync(
        string recipientEmail,
        EmailTemplateKind templateKind,
        string subject,
        string plainTextBody,
        CancellationToken cancellationToken = default)
    {
        if (SimulateFailure)
        {
            throw new InvalidOperationException("Simulated SMTP delivery failure.");
        }

        _sent.Enqueue(new RecordedEmail(recipientEmail, templateKind, subject, plainTextBody));
        return Task.CompletedTask;
    }
}

/// <summary>
/// Recorded transactional email captured by <see cref="RecordingEmailSender"/>.
/// </summary>
public sealed record RecordedEmail(
    string RecipientEmail,
    EmailTemplateKind TemplateKind,
    string Subject,
    string PlainTextBody);

/// <summary>
/// Test-only authentication handler issuing a Root principal for legacy non-auth integration tests.
/// Never registered in production.
/// </summary>
internal sealed class TestRootAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Test authentication scheme name.</summary>
    public const string SchemeName = "TestRootAuth";

    /// <summary>Issues an authenticated Root claims principal for test requests.</summary>
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "test-root-user"),
            new(ClaimTypes.Email, "test-root@automaui.local"),
            new(ClaimTypes.Role, AutoMauiRoles.Root)
        };

        foreach (var permission in AutoMauiPermissions.All)
        {
            claims.Add(new Claim(AutoMauiPermissions.ClaimType, permission));
        }

        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
