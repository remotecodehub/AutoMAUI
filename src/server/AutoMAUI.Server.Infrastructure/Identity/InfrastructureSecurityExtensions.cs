using AutoMAUI.Server.Application.Admin;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Provisioning;
using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Infrastructure.Admin;
using AutoMAUI.Server.Infrastructure.Persistence;
using AutoMAUI.Server.Infrastructure.Provisioning;
using AutoMAUI.Server.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace AutoMAUI.Server.Infrastructure.Identity;

/// <summary>
/// Registers ASP.NET Core Identity, JWT Bearer + API Key authentication, SMTP email delivery,
/// multi-account provider profiles, Cloudflare tunnel configuration, and setup/health probes inside Infrastructure.
/// </summary>
public static class InfrastructureSecurityExtensions
{
    /// <summary>
    /// Policy scheme name selecting API Key authentication when <c>X-Api-Key</c> is present and JWT Bearer otherwise.
    /// </summary>
    public const string CombinedAuthScheme = "AutoMauiAuth";

    /// <summary>
    /// Registers Identity, authentication schemes, security services, and provider profile services.
    /// </summary>
    public static IServiceCollection AddAutoMauiIdentityAndSecurity(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddDataProtection()
            .SetApplicationName("AutoMAUI.Server");

        services.AddOptions<Microsoft.AspNetCore.DataProtection.KeyManagement.KeyManagementOptions>()
            .Configure<IOptions<SecretProtectionOptions>>(static (dpOptions, secretOptions) =>
            {
                var configuredDir = secretOptions.Value.KeyDirectory;
                var fullPath = Path.IsPathRooted(configuredDir)
                    ? configuredDir
                    : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, configuredDir));
                Directory.CreateDirectory(fullPath);
                dpOptions.XmlRepository = new Microsoft.AspNetCore.DataProtection.Repositories.FileSystemXmlRepository(
                    new DirectoryInfo(fullPath),
                    Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
            });

        services
            .AddIdentityCore<ApplicationUser>(static options =>
            {
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AutoMauiDbContext>()
            .AddDefaultTokenProviders();

        services.AddSingleton<JwtTokenGenerator>();
        services.AddSingleton<DurableSecretKeyRing>();
        services.AddSingleton<ISecretReferenceResolver, EnvironmentSecretReferenceResolver>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();

        services.AddScoped<ISecretStore, EncryptedSecretStore>();
        services.AddScoped<ISecretBootstrapMigrationService, SecretBootstrapMigrationService>();
        services.AddScoped<ISecurityAuditRepository, EfSecurityAuditRepository>();
        services.AddScoped<IProviderProfileRepository, EfProviderProfileRepository>();
        services.AddScoped<IProviderProfileService, ProviderProfileService>();
        services.AddScoped<IIdentityBootstrapService, IdentityBootstrapService>();
        services.AddScoped<IAuthService, IdentityAuthService>();
        services.AddScoped<IApiKeyService, ApiKeyService>();
        services.AddScoped<ITunnelConfigurationService, TunnelConfigurationService>();
        services.AddScoped<ISetupStatusService, SetupStatusService>();
        services.AddScoped<ISystemHealthProbe, EfSystemHealthProbe>();
        services.AddScoped<IAdminOperationsService, AdminOperationsService>();

        services
            .AddAuthentication(static options =>
            {
                options.DefaultAuthenticateScheme = CombinedAuthScheme;
                options.DefaultChallengeScheme = CombinedAuthScheme;
            })
            .AddPolicyScheme(CombinedAuthScheme, "AutoMAUI JWT Bearer or API Key", static options =>
            {
                options.ForwardDefaultSelector = static context =>
                    context.Request.Headers.ContainsKey(ApiKeyAuthenticationHandler.HeaderName)
                        ? ApiKeyAuthenticationHandler.SchemeName
                        : JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer()
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
                ApiKeyAuthenticationHandler.SchemeName,
                static _ => { });

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>(static (bearerOptions, jwtOptionsAccessor) =>
            {
                var jwt = jwtOptionsAccessor.Value;
                var keyBytes = JwtTokenGenerator.ResolveSigningKeyBytes(jwt.SigningKey);
                bearerOptions.RequireHttpsMetadata = false;
                bearerOptions.SaveToken = false;
                bearerOptions.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = keyBytes.Length >= 32
                        ? new SymmetricSecurityKey(keyBytes)
                        : new SymmetricSecurityKey(new byte[32]),
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(jwt.ClockSkewSeconds)
                };
            });

        return services;
    }
}
