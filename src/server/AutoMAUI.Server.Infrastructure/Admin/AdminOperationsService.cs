using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AutoMAUI.Server.Application.Admin;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Security;
using AutoMAUI.Server.Domain.Security;
using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Identity;
using AutoMAUI.Server.Infrastructure.Persistence;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AutoMAUI.Server.Infrastructure.Admin;

/// <summary>
/// Infrastructure implementation of <see cref="IAdminOperationsService"/> providing Root-only granular reset
/// (with dry-run preview), allowlisted runtime configuration management with secret masking,
/// and authenticated host-supervisor restart orchestration.
/// </summary>
internal sealed class AdminOperationsService(
    AutoMauiDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    ISecretStore secretStore,
    ISecurityAuditRepository auditRepository,
    IConfiguration configuration,
    IOptions<InferenceOptions> inferenceOptions,
    IOptions<ProvisioningOptions> provisioningOptions,
    IOptions<SmtpOptions> smtpOptions,
    IOptions<ServerOptions> serverOptions,
    IOptions<AdminSupervisorOptions> supervisorOptions,
    IHttpClientFactory httpClientFactory,
    TimeProvider timeProvider,
    ILogger<AdminOperationsService> logger) : IAdminOperationsService
{
    /// <summary>Masked placeholder returned for configured secret runtime settings.</summary>
    private const string MaskedSecretPlaceholder = "********";

    /// <summary>Concurrency guard ensuring only one restart request runs at a time.</summary>
    private static readonly SemaphoreSlim RestartGate = new(1, 1);

    /// <summary>Tracks whether a restart request is currently in progress.</summary>
    private static volatile bool _restartInProgress;

    /// <summary>UTC timestamp of the last restart request.</summary>
    private static DateTimeOffset? _lastRestartRequestedAtUtc;

    /// <summary>Safe outcome summary of the last restart request.</summary>
    private static string? _lastRestartOutcome;

    /// <summary>Allowlisted runtime configuration schema descriptors.</summary>
    private static readonly IReadOnlyDictionary<string, AllowlistedConfigSpec> Allowlist =
        new Dictionary<string, AllowlistedConfigSpec>(StringComparer.OrdinalIgnoreCase)
        {
            ["Inference:Provider"] = new(
                "Inference:Provider",
                "Inference",
                "enum",
                IsSecret: false,
                RequiresRestart: true,
                DefaultValue: "Disabled",
                AllowedValues: ["Disabled", "OpenAiCompatibleHttp", "EmbeddedGguf"],
                SecretRef: null,
                MinInt: null,
                MaxInt: null,
                Description: "Active inference provider mode (Disabled, OpenAiCompatibleHttp, or EmbeddedGguf)."),
            ["Inference:Endpoint"] = new(
                "Inference:Endpoint",
                "Inference",
                "uri",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: string.Empty,
                AllowedValues: null,
                SecretRef: null,
                MinInt: null,
                MaxInt: null,
                Description: "Base HTTP/HTTPS URL of the OpenAI-compatible inference endpoint."),
            ["Inference:ModelId"] = new(
                "Inference:ModelId",
                "Inference",
                "string",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: "default",
                AllowedValues: null,
                SecretRef: null,
                MinInt: null,
                MaxInt: null,
                Description: "Default model identifier sent in inference requests."),
            ["Inference:ApiKey"] = new(
                "Inference:ApiKey",
                "Inference",
                "secret",
                IsSecret: true,
                RequiresRestart: false,
                DefaultValue: string.Empty,
                AllowedValues: null,
                SecretRef: "secret:config.inference.apikey",
                MinInt: null,
                MaxInt: null,
                Description: "Optional bearer API key for the remote inference endpoint (stored encrypted in ISecretStore)."),
            ["Inference:RequestTimeoutSeconds"] = new(
                "Inference:RequestTimeoutSeconds",
                "Inference",
                "int",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: "120",
                AllowedValues: null,
                SecretRef: null,
                MinInt: 5,
                MaxInt: 600,
                Description: "Bounded timeout in seconds for inference generation requests (5–600)."),
            ["Inference:WarmUpTimeoutSeconds"] = new(
                "Inference:WarmUpTimeoutSeconds",
                "Inference",
                "int",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: "60",
                AllowedValues: null,
                SecretRef: null,
                MinInt: 5,
                MaxInt: 300,
                Description: "Bounded timeout in seconds for best-effort inference warm-up requests (5–300)."),
            ["Provisioning:DefaultContextSize"] = new(
                "Provisioning:DefaultContextSize",
                "Provisioning",
                "int",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: "4096",
                AllowedValues: null,
                SecretRef: null,
                MinInt: 512,
                MaxInt: 131072,
                Description: "Default LLM context size for provisioned GPU instances (512–131072)."),
            ["Provisioning:DefaultGpuLayers"] = new(
                "Provisioning:DefaultGpuLayers",
                "Provisioning",
                "int",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: "-1",
                AllowedValues: null,
                SecretRef: null,
                MinInt: -1,
                MaxInt: 512,
                Description: "Default GPU layer offload count (-1 for automatic full offload, or 0–512)."),
            ["Provisioning:Cloudflare:TunnelHostname"] = new(
                "Provisioning:Cloudflare:TunnelHostname",
                "Cloudflare",
                "string",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: string.Empty,
                AllowedValues: null,
                SecretRef: null,
                MinInt: null,
                MaxInt: null,
                Description: "Public hostname bound to the Cloudflare Named Tunnel."),
            ["Provisioning:Cloudflare:TunnelToken"] = new(
                "Provisioning:Cloudflare:TunnelToken",
                "Cloudflare",
                "secret",
                IsSecret: true,
                RequiresRestart: true,
                DefaultValue: string.Empty,
                AllowedValues: null,
                SecretRef: "secret:config.cloudflare.tunnel_token",
                MinInt: null,
                MaxInt: null,
                Description: "Cloudflare Named Tunnel connector token (stored encrypted in ISecretStore)."),
            ["Smtp:Host"] = new(
                "Smtp:Host",
                "SMTP",
                "string",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: string.Empty,
                AllowedValues: null,
                SecretRef: null,
                MinInt: null,
                MaxInt: null,
                Description: "SMTP relay hostname (for example smtp.gmail.com)."),
            ["Smtp:Port"] = new(
                "Smtp:Port",
                "SMTP",
                "int",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: "587",
                AllowedValues: null,
                SecretRef: null,
                MinInt: 1,
                MaxInt: 65535,
                Description: "SMTP relay port (587 uses explicit StartTLS)."),
            ["Smtp:User"] = new(
                "Smtp:User",
                "SMTP",
                "string",
                IsSecret: false,
                RequiresRestart: false,
                DefaultValue: string.Empty,
                AllowedValues: null,
                SecretRef: null,
                MinInt: null,
                MaxInt: null,
                Description: "SMTP authentication username or sender account."),
            ["Smtp:Password"] = new(
                "Smtp:Password",
                "SMTP",
                "secret",
                IsSecret: true,
                RequiresRestart: false,
                DefaultValue: string.Empty,
                AllowedValues: null,
                SecretRef: "secret:config.smtp.password",
                MinInt: null,
                MaxInt: null,
                Description: "SMTP app password or credential (stored encrypted in ISecretStore)."),
            ["Logging:LogLevel:Default"] = new(
                "Logging:LogLevel:Default",
                "Logging",
                "enum",
                IsSecret: false,
                RequiresRestart: true,
                DefaultValue: "Information",
                AllowedValues: ["Trace", "Debug", "Information", "Warning", "Error", "Critical"],
                SecretRef: null,
                MinInt: null,
                MaxInt: null,
                Description: "Default minimum log level for server diagnostics."),
            ["Server:ShutdownTimeoutSeconds"] = new(
                "Server:ShutdownTimeoutSeconds",
                "Server",
                "int",
                IsSecret: false,
                RequiresRestart: true,
                DefaultValue: "30",
                AllowedValues: null,
                SecretRef: null,
                MinInt: 5,
                MaxInt: 300,
                Description: "Graceful HTTP host shutdown timeout in seconds (5–300).")
        };

    /// <inheritdoc />
    public async Task<ApplicationResult<AdminResetReport>> ExecuteResetAsync(
        string actorUserId,
        AdminResetRequest request,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Scopes is null || request.Scopes.Count == 0)
        {
            return ApplicationResult<AdminResetReport>.ValidationFailed(
                "At least one reset scope must be selected.",
                [new WorkflowValidationError("ADMIN_RESET_SCOPES_REQUIRED", "scopes", "Select at least one administrative reset scope.")]);
        }

        if (!request.DryRun && !request.ConfirmDestructive)
        {
            return ApplicationResult<AdminResetReport>.ValidationFailed(
                "Explicit destructive confirmation is required to execute an administrative reset.",
                [new WorkflowValidationError("ADMIN_RESET_CONFIRMATION_REQUIRED", "confirmDestructive", "Set confirmDestructive=true after reviewing the dry-run preview.")]);
        }

        var expandedScopes = ExpandScopes(request.Scopes);
        var now = timeProvider.GetUtcNow();
        var reports = new List<AdminResetScopeReport>(expandedScopes.Count);

        foreach (var scope in expandedScopes)
        {
            var report = await ProcessResetScopeAsync(scope, request.DryRun, now, cancellationToken);
            reports.Add(report);
        }

        if (!request.DryRun)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
        }

        var totalAffected = reports.Sum(static r => r.AffectedCount);
        var scopeNames = string.Join(", ", expandedScopes.Select(static s => s.ToString()));

        await auditRepository.AddAsync(
            new SecurityAuditEntry(
                Guid.NewGuid(),
                request.DryRun ? "admin.reset.preview" : "admin.reset.executed",
                actorUserId,
                scopeNames,
                true,
                request.DryRun
                    ? $"Dry-run preview evaluated {expandedScopes.Count} scope(s); {totalAffected} record(s) would be affected."
                    : $"Executed administrative reset across {expandedScopes.Count} scope(s); {totalAffected} record(s) affected. Encryption keys and SQLite database preserved.",
                ipAddress,
                now),
            cancellationToken);

        logger.LogInformation(
            "Root administrative reset {Mode} by {ActorUserId} for scopes [{Scopes}]: {TotalAffected} record(s).",
            request.DryRun ? "preview" : "execution",
            actorUserId,
            scopeNames,
            totalAffected);

        return ApplicationResult<AdminResetReport>.Success(new AdminResetReport(
            DryRun: request.DryRun,
            EncryptionKeysPreserved: true,
            DatabaseFilePreserved: true,
            TotalAffectedCount: totalAffected,
            ScopeReports: reports,
            EvaluatedAtUtc: now,
            SummaryMessage: request.DryRun
                ? $"Dry-run preview complete: {totalAffected} record(s) across {expandedScopes.Count} scope(s) would be affected. Encryption keys, SQLite database, and GGUF models are preserved."
                : $"Administrative reset complete: {totalAffected} record(s) across {expandedScopes.Count} scope(s) were reset. Encryption keys, SQLite database, Root account, and GGUF models remain intact."));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RuntimeConfigEntryDescriptor>> GetRuntimeConfigurationAsync(
        CancellationToken cancellationToken = default)
    {
        var overrides = await dbContext.RuntimeConfigurationOverrides
            .AsNoTracking()
            .ToDictionaryAsync(static e => e.Key, StringComparer.OrdinalIgnoreCase, cancellationToken);

        var descriptors = new List<RuntimeConfigEntryDescriptor>(Allowlist.Count);
        foreach (var spec in Allowlist.Values.OrderBy(static s => s.Category, StringComparer.Ordinal).ThenBy(static s => s.Key, StringComparer.Ordinal))
        {
            if (spec.IsSecret)
            {
                var configured = await IsSecretConfiguredAsync(spec, cancellationToken);
                descriptors.Add(new RuntimeConfigEntryDescriptor(
                    spec.Key,
                    spec.Category,
                    spec.ValueType,
                    IsSecret: true,
                    spec.RequiresRestart,
                    IsConfigured: configured,
                    CurrentValue: configured ? MaskedSecretPlaceholder : null,
                    spec.DefaultValue,
                    spec.AllowedValues,
                    spec.Description));
            }
            else
            {
                var effective = overrides.TryGetValue(spec.Key, out var persisted)
                    ? persisted.Value
                    : ReadLiveNonSecretValue(spec.Key);

                descriptors.Add(new RuntimeConfigEntryDescriptor(
                    spec.Key,
                    spec.Category,
                    spec.ValueType,
                    IsSecret: false,
                    spec.RequiresRestart,
                    IsConfigured: !string.IsNullOrWhiteSpace(effective),
                    CurrentValue: effective,
                    spec.DefaultValue,
                    spec.AllowedValues,
                    spec.Description));
            }
        }

        return descriptors;
    }

    /// <inheritdoc />
    public async Task<RuntimeConfigPreviewResult> PreviewRuntimeConfigurationAsync(
        IReadOnlyList<RuntimeConfigUpdateItem> updates,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        var changes = new List<RuntimeConfigChangePreview>();

        if (updates is null || updates.Count == 0)
        {
            errors.Add("At least one configuration update must be supplied.");
            return new RuntimeConfigPreviewResult(false, false, errors, changes);
        }

        var currentEntries = (await GetRuntimeConfigurationAsync(cancellationToken))
            .ToDictionary(static d => d.Key, StringComparer.OrdinalIgnoreCase);

        var requiresRestart = false;

        foreach (var item in updates)
        {
            if (string.IsNullOrWhiteSpace(item.Key) || !Allowlist.TryGetValue(item.Key.Trim(), out var spec))
            {
                errors.Add($"Configuration key '{item.Key}' is not allowlisted for runtime administration.");
                continue;
            }

            var validationError = ValidateConfigValue(spec, item.Value);
            if (validationError is not null)
            {
                errors.Add($"{spec.Key}: {validationError}");
                continue;
            }

            var existing = currentEntries[spec.Key];
            var prevDisplay = spec.IsSecret
                ? (existing.IsConfigured ? MaskedSecretPlaceholder : "(not set)")
                : (string.IsNullOrWhiteSpace(existing.CurrentValue) ? "(not set)" : existing.CurrentValue);

            var proposedDisplay = spec.IsSecret
                ? (string.IsNullOrWhiteSpace(item.Value) ? "(clear secret)" : "(replace secret — masked)")
                : (string.IsNullOrWhiteSpace(item.Value) ? "(clear / default)" : item.Value.Trim());

            if (spec.RequiresRestart)
            {
                requiresRestart = true;
            }

            changes.Add(new RuntimeConfigChangePreview(
                spec.Key,
                spec.Category,
                spec.IsSecret,
                spec.RequiresRestart,
                prevDisplay,
                proposedDisplay));
        }

        return new RuntimeConfigPreviewResult(
            IsValid: errors.Count == 0 && changes.Count > 0,
            RequiresRestart: requiresRestart,
            ValidationErrors: errors,
            Changes: changes);
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<RuntimeConfigApplyResult>> ApplyRuntimeConfigurationAsync(
        string actorUserId,
        IReadOnlyList<RuntimeConfigUpdateItem> updates,
        bool confirmApply,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (!confirmApply)
        {
            return ApplicationResult<RuntimeConfigApplyResult>.ValidationFailed(
                "Explicit confirmation is required before applying runtime configuration changes.",
                [new WorkflowValidationError("ADMIN_CONFIG_CONFIRM_REQUIRED", "confirmApply", "Review the configuration preview and set confirmApply=true.")]);
        }

        var preview = await PreviewRuntimeConfigurationAsync(updates, cancellationToken);
        if (!preview.IsValid)
        {
            return ApplicationResult<RuntimeConfigApplyResult>.ValidationFailed(
                "One or more runtime configuration updates failed validation.",
                preview.ValidationErrors
                    .Select(static err => new WorkflowValidationError("ADMIN_CONFIG_INVALID", "updates", err))
                    .ToArray());
        }

        var now = timeProvider.GetUtcNow();
        var updatedKeys = new List<string>(updates.Count);

        foreach (var item in updates)
        {
            var spec = Allowlist[item.Key.Trim()];
            var trimmedValue = string.IsNullOrWhiteSpace(item.Value) ? null : item.Value.Trim();

            if (spec.IsSecret)
            {
                if (trimmedValue is null)
                {
                    await secretStore.DeleteAsync(actorUserId, spec.SecretRef!, ipAddress, cancellationToken);
                }
                else
                {
                    var upsert = await secretStore.UpsertAsync(
                        actorUserId,
                        spec.SecretRef!,
                        trimmedValue,
                        provider: null,
                        category: spec.Category.ToLowerInvariant(),
                        description: $"Root runtime configuration secret for {spec.Key}",
                        overwriteExisting: true,
                        ipAddress: ipAddress,
                        cancellationToken: cancellationToken);

                    if (!upsert.IsSuccess)
                    {
                        return ApplicationResult<RuntimeConfigApplyResult>.RuntimeFailed(
                            upsert.ErrorMessage ?? $"Failed to persist encrypted secret for '{spec.Key}'.");
                    }
                }

                ApplyLiveSecretValue(spec.Key, trimmedValue);
            }
            else
            {
                var existing = await dbContext.RuntimeConfigurationOverrides
                    .SingleOrDefaultAsync(e => e.Key == spec.Key, cancellationToken);

                if (existing is null)
                {
                    dbContext.RuntimeConfigurationOverrides.Add(new RuntimeConfigOverrideEntity
                    {
                        Key = spec.Key,
                        Category = spec.Category,
                        Value = trimmedValue,
                        UpdatedByUserId = actorUserId,
                        UpdatedAtUtc = now
                    });
                }
                else
                {
                    existing.Value = trimmedValue;
                    existing.UpdatedByUserId = actorUserId;
                    existing.UpdatedAtUtc = now;
                }

                ApplyLiveNonSecretValue(spec.Key, trimmedValue);
            }

            updatedKeys.Add(spec.Key);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        await auditRepository.AddAsync(
            new SecurityAuditEntry(
                Guid.NewGuid(),
                "admin.config.updated",
                actorUserId,
                string.Join(", ", updatedKeys),
                true,
                $"Updated {updatedKeys.Count} allowlisted runtime configuration key(s). RequiresRestart={preview.RequiresRestart}.",
                ipAddress,
                now),
            cancellationToken);

        return ApplicationResult<RuntimeConfigApplyResult>.Success(new RuntimeConfigApplyResult(
            AppliedCount: updatedKeys.Count,
            RequiresRestart: preview.RequiresRestart,
            UpdatedKeys: updatedKeys,
            AppliedAtUtc: now,
            SummaryMessage: preview.RequiresRestart
                ? $"Applied {updatedKeys.Count} setting(s). At least one setting requires a safe server restart to take full effect."
                : $"Applied {updatedKeys.Count} setting(s) dynamically without requiring a server restart."));
    }

    /// <inheritdoc />
    public ServerRestartStatus GetRestartStatus()
    {
        var opts = supervisorOptions.Value;
        var configured = !string.IsNullOrWhiteSpace(opts.SupervisorUrl) &&
                         !string.IsNullOrWhiteSpace(opts.SupervisorToken) &&
                         Uri.TryCreate(opts.SupervisorUrl, UriKind.Absolute, out var uri) &&
                         (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback);

        var message = configured
            ? "Host-side restart supervisor is configured and ready to accept authenticated restart requests."
            : "Safe container restart supervisor is not configured. Configure AUTOMAI_SUPERVISOR_URL (HTTPS or loopback) and AUTOMAI_SUPERVISOR_TOKEN on the host deployment supervisor (never mount /var/run/docker.sock into the API container).";

        return new ServerRestartStatus(
            SupervisorConfigured: configured,
            RestartInProgress: _restartInProgress,
            LastRestartRequestedAtUtc: _lastRestartRequestedAtUtc,
            LastRestartOutcome: _lastRestartOutcome,
            DiagnosticMessage: message);
    }

    /// <inheritdoc />
    public async Task<ApplicationResult<ServerRestartResult>> RequestSafeRestartAsync(
        string actorUserId,
        bool confirmRestart,
        string? reason,
        string? ipAddress,
        CancellationToken cancellationToken = default)
    {
        if (!confirmRestart)
        {
            return ApplicationResult<ServerRestartResult>.ValidationFailed(
                "Explicit confirmation is required before requesting a server restart.",
                [new WorkflowValidationError("ADMIN_RESTART_CONFIRM_REQUIRED", "confirmRestart", "Set confirmRestart=true to confirm the restart operation.")]);
        }

        var status = GetRestartStatus();
        if (!status.SupervisorConfigured)
        {
            return ApplicationResult<ServerRestartResult>.ValidationFailed(
                status.DiagnosticMessage,
                [new WorkflowValidationError("SUPERVISOR_NOT_CONFIGURED", "supervisor", status.DiagnosticMessage)]);
        }

        if (!await RestartGate.WaitAsync(0, cancellationToken))
        {
            return ApplicationResult<ServerRestartResult>.Conflict(
                "A server restart request is already in progress. Wait for the active restart to complete before issuing another.");
        }

        var now = timeProvider.GetUtcNow();
        var correlationId = Guid.NewGuid().ToString("N");

        try
        {
            _restartInProgress = true;
            _lastRestartRequestedAtUtc = now;

            var opts = supervisorOptions.Value;
            var endpoint = new Uri(new Uri(opts.SupervisorUrl!.TrimEnd('/') + "/"), "restart");

            using var client = httpClientFactory.CreateClient("AutoMauiAdminSupervisor");
            client.Timeout = TimeSpan.FromSeconds(opts.RestartTimeoutSeconds);

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint);
            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", opts.SupervisorToken!.Trim());
            httpRequest.Headers.Add("X-AutoMAUI-Correlation-Id", correlationId);
            httpRequest.Headers.Add("X-AutoMAUI-Timestamp-Utc", now.ToString("O", CultureInfo.InvariantCulture));
            httpRequest.Content = JsonContent.Create(new
            {
                correlationId,
                actorUserId,
                reason = string.IsNullOrWhiteSpace(reason) ? "Root-initiated administrative restart" : reason.Trim(),
                requestedAtUtc = now
            });

            using var response = await client.SendAsync(httpRequest, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _lastRestartOutcome = $"Rejected ({(int)response.StatusCode})";
                return ApplicationResult<ServerRestartResult>.RuntimeFailed(
                    $"Host restart supervisor rejected the request with HTTP {(int)response.StatusCode}. Verify supervisor health and shared authentication token.");
            }

            _lastRestartOutcome = "Accepted";

            await auditRepository.AddAsync(
                new SecurityAuditEntry(
                    Guid.NewGuid(),
                    "admin.restart.requested",
                    actorUserId,
                    correlationId,
                    true,
                    $"Authenticated safe restart accepted by host supervisor. Reason: {(string.IsNullOrWhiteSpace(reason) ? "Not specified" : reason.Trim())}",
                    ipAddress,
                    now),
                cancellationToken);

            return ApplicationResult<ServerRestartResult>.Success(new ServerRestartResult(
                Accepted: true,
                Status: "Accepted",
                CorrelationId: correlationId,
                HealthVerified: false,
                RequestedAtUtc: now,
                DiagnosticMessage: "Restart request accepted by the host supervisor. Poll /health/ready until the restarted container reports healthy."));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _lastRestartOutcome = "Timeout";
            return ApplicationResult<ServerRestartResult>.RuntimeFailed(
                "Timed out waiting for the host restart supervisor to respond.");
        }
        catch (HttpRequestException ex)
        {
            _lastRestartOutcome = "Unreachable";
            logger.LogWarning(ex, "Host restart supervisor is unreachable for correlation {CorrelationId}.", correlationId);
            return ApplicationResult<ServerRestartResult>.RuntimeFailed(
                "Host restart supervisor is unreachable. Verify the host-side supervisor service is running.");
        }
        finally
        {
            _restartInProgress = false;
            RestartGate.Release();
        }
    }

    /// <summary>Expands <see cref="AdminResetScope.CompleteReset"/> into all operational scopes in deterministic order.</summary>
    private static IReadOnlyList<AdminResetScope> ExpandScopes(IReadOnlyList<AdminResetScope> requested)
    {
        if (requested.Contains(AdminResetScope.CompleteReset))
        {
            return
            [
                AdminResetScope.ProviderProfiles,
                AdminResetScope.ProviderSecrets,
                AdminResetScope.AuthSessions,
                AdminResetScope.ApiKeys,
                AdminResetScope.ProvisionedInstances,
                AdminResetScope.RuntimeConfiguration,
                AdminResetScope.WorkflowState
            ];
        }

        return requested.Distinct().OrderBy(static s => (int)s).ToArray();
    }

    /// <summary>Evaluates or executes a single administrative reset scope.</summary>
    private async Task<AdminResetScopeReport> ProcessResetScopeAsync(
        AdminResetScope scope,
        bool dryRun,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        switch (scope)
        {
            case AdminResetScope.ProviderProfiles:
            {
                var items = await dbContext.ProviderAccountProfiles.ToListAsync(cancellationToken);
                if (!dryRun && items.Count > 0)
                {
                    dbContext.ProviderAccountProfiles.RemoveRange(items);
                }

                return new AdminResetScopeReport(
                    scope,
                    items.Count,
                    "Removes configured multi-account provider profiles from SQLite.",
                    !dryRun);
            }

            case AdminResetScope.ProviderSecrets:
            {
                var items = await dbContext.EncryptedSecrets.ToListAsync(cancellationToken);
                if (!dryRun && items.Count > 0)
                {
                    dbContext.EncryptedSecrets.RemoveRange(items);
                }

                return new AdminResetScopeReport(
                    scope,
                    items.Count,
                    "Removes encrypted provider secrets while preserving the durable encryption key ring.",
                    !dryRun);
            }

            case AdminResetScope.AuthSessions:
            {
                var users = await userManager.Users.ToListAsync(cancellationToken);
                if (!dryRun)
                {
                    foreach (var user in users)
                    {
                        await userManager.UpdateSecurityStampAsync(user);
                    }
                }

                return new AdminResetScopeReport(
                    scope,
                    users.Count,
                    "Rotates Identity security stamps to invalidate active login sessions while preserving all user accounts including Root.",
                    !dryRun);
            }

            case AdminResetScope.ApiKeys:
            {
                var activeKeys = await dbContext.ApiKeys
                    .Where(static k => k.RevokedAtUtc == null)
                    .ToListAsync(cancellationToken);

                if (!dryRun)
                {
                    foreach (var key in activeKeys)
                    {
                        key.RevokedAtUtc = now;
                    }
                }

                return new AdminResetScopeReport(
                    scope,
                    activeKeys.Count,
                    "Revokes all active scoped API keys while preserving audit metadata.",
                    !dryRun);
            }

            case AdminResetScope.ProvisionedInstances:
            {
                var activeRecords = await dbContext.ProvisionedInferenceInstances
                    .Where(static i => !i.IsArchived)
                    .ToListAsync(cancellationToken);

                if (!dryRun)
                {
                    foreach (var record in activeRecords)
                    {
                        record.IsConnected = false;
                        record.IsArchived = true;
                        record.ArchivedAtUtc = now;
                        record.UpdatedAtUtc = now;
                    }
                }

                return new AdminResetScopeReport(
                    scope,
                    activeRecords.Count,
                    "Archives local GPU instance records and clears active connections without terminating remote cloud hosts.",
                    !dryRun);
            }

            case AdminResetScope.RuntimeConfiguration:
            {
                var overrides = await dbContext.RuntimeConfigurationOverrides.ToListAsync(cancellationToken);
                if (!dryRun && overrides.Count > 0)
                {
                    dbContext.RuntimeConfigurationOverrides.RemoveRange(overrides);
                }

                return new AdminResetScopeReport(
                    scope,
                    overrides.Count,
                    "Removes persisted allowlisted runtime configuration overrides, restoring baseline configuration.",
                    !dryRun);
            }

            case AdminResetScope.WorkflowState:
            {
                var executions = await dbContext.WorkflowExecutions.ToListAsync(cancellationToken);
                var revisions = await dbContext.WorkflowRevisions.ToListAsync(cancellationToken);
                var workflows = await dbContext.Workflows.ToListAsync(cancellationToken);
                var count = executions.Count + revisions.Count + workflows.Count;

                if (!dryRun)
                {
                    if (executions.Count > 0) dbContext.WorkflowExecutions.RemoveRange(executions);
                    if (revisions.Count > 0) dbContext.WorkflowRevisions.RemoveRange(revisions);
                    if (workflows.Count > 0) dbContext.Workflows.RemoveRange(workflows);
                }

                return new AdminResetScopeReport(
                    scope,
                    count,
                    "Removes persisted workflow definitions, revisions, and execution history records.",
                    !dryRun);
            }

            default:
                return new AdminResetScopeReport(scope, 0, "No-op scope.", !dryRun);
        }
    }

    /// <summary>Checks whether a secret runtime configuration key is currently set in the secret store or live options.</summary>
    private async Task<bool> IsSecretConfiguredAsync(AllowlistedConfigSpec spec, CancellationToken cancellationToken)
    {
        if (spec.SecretRef is not null && await secretStore.ExistsAsync(spec.SecretRef, cancellationToken))
        {
            return true;
        }

        return spec.Key switch
        {
            "Inference:ApiKey" => !string.IsNullOrWhiteSpace(inferenceOptions.Value.ApiKey),
            "Provisioning:Cloudflare:TunnelToken" => !string.IsNullOrWhiteSpace(provisioningOptions.Value.Cloudflare.TunnelToken),
            "Smtp:Password" => !string.IsNullOrWhiteSpace(smtpOptions.Value.Password),
            _ => false
        };
    }

    /// <summary>Reads the current effective non-secret value from live server options or configuration.</summary>
    private string? ReadLiveNonSecretValue(string key) => key switch
    {
        "Inference:Provider" => inferenceOptions.Value.Provider,
        "Inference:Endpoint" => inferenceOptions.Value.Endpoint,
        "Inference:ModelId" => inferenceOptions.Value.ModelId,
        "Inference:RequestTimeoutSeconds" => inferenceOptions.Value.RequestTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        "Inference:WarmUpTimeoutSeconds" => inferenceOptions.Value.WarmUpTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        "Provisioning:DefaultContextSize" => provisioningOptions.Value.DefaultContextSize.ToString(CultureInfo.InvariantCulture),
        "Provisioning:DefaultGpuLayers" => provisioningOptions.Value.DefaultGpuLayers.ToString(CultureInfo.InvariantCulture),
        "Provisioning:Cloudflare:TunnelHostname" => provisioningOptions.Value.Cloudflare.TunnelHostname,
        "Smtp:Host" => smtpOptions.Value.Host,
        "Smtp:Port" => smtpOptions.Value.Port.ToString(CultureInfo.InvariantCulture),
        "Smtp:User" => smtpOptions.Value.User,
        "Logging:LogLevel:Default" => configuration["Logging:LogLevel:Default"] ?? "Information",
        "Server:ShutdownTimeoutSeconds" => serverOptions.Value.ShutdownTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
        _ => configuration[key]
    };

    /// <summary>Applies a validated non-secret update to live in-process options when supported without restart.</summary>
    private void ApplyLiveNonSecretValue(string key, string? value)
    {
        switch (key)
        {
            case "Inference:Endpoint":
                inferenceOptions.Value.Endpoint = value;
                break;
            case "Inference:ModelId":
                inferenceOptions.Value.ModelId = value ?? "default";
                break;
            case "Inference:RequestTimeoutSeconds" when int.TryParse(value, out var reqSec):
                inferenceOptions.Value.RequestTimeoutSeconds = reqSec;
                break;
            case "Inference:WarmUpTimeoutSeconds" when int.TryParse(value, out var warmSec):
                inferenceOptions.Value.WarmUpTimeoutSeconds = warmSec;
                break;
            case "Provisioning:DefaultContextSize" when int.TryParse(value, out var ctx):
                provisioningOptions.Value.DefaultContextSize = ctx;
                break;
            case "Provisioning:DefaultGpuLayers" when int.TryParse(value, out var layers):
                provisioningOptions.Value.DefaultGpuLayers = layers;
                break;
            case "Provisioning:Cloudflare:TunnelHostname":
                provisioningOptions.Value.Cloudflare.TunnelHostname = value;
                break;
            case "Smtp:Host":
                smtpOptions.Value.Host = value;
                break;
            case "Smtp:Port" when int.TryParse(value, out var port):
                smtpOptions.Value.Port = port;
                break;
            case "Smtp:User":
                smtpOptions.Value.User = value;
                break;
        }
    }

    /// <summary>Applies a rotated secret update to live in-process options without logging or exposing the value.</summary>
    private void ApplyLiveSecretValue(string key, string? value)
    {
        switch (key)
        {
            case "Inference:ApiKey":
                inferenceOptions.Value.ApiKey = value;
                break;
            case "Provisioning:Cloudflare:TunnelToken":
                provisioningOptions.Value.Cloudflare.TunnelToken = value;
                break;
            case "Smtp:Password":
                smtpOptions.Value.Password = value;
                break;
        }
    }

    /// <summary>Validates a proposed value against the allowlisted key specification.</summary>
    private static string? ValidateConfigValue(AllowlistedConfigSpec spec, string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return null;
        }

        var value = rawValue.Trim();
        switch (spec.ValueType)
        {
            case "int":
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                {
                    return "Must be a valid integer.";
                }

                if (spec.MinInt.HasValue && parsed < spec.MinInt.Value)
                {
                    return $"Must be >= {spec.MinInt.Value}.";
                }

                if (spec.MaxInt.HasValue && parsed > spec.MaxInt.Value)
                {
                    return $"Must be <= {spec.MaxInt.Value}.";
                }

                return null;

            case "enum":
                if (spec.AllowedValues is not null &&
                    !spec.AllowedValues.Contains(value, StringComparer.OrdinalIgnoreCase))
                {
                    return $"Must be one of: {string.Join(", ", spec.AllowedValues)}.";
                }

                return null;

            case "uri":
                if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                    (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                {
                    return "Must be an absolute HTTP or HTTPS URI.";
                }

                return null;

            default:
                if (value.Length > 2048)
                {
                    return "Value exceeds the maximum allowed length of 2048 characters.";
                }

                return null;
        }
    }

    /// <summary>Internal descriptor of an allowlisted runtime configuration key.</summary>
    private sealed record AllowlistedConfigSpec(
        string Key,
        string Category,
        string ValueType,
        bool IsSecret,
        bool RequiresRestart,
        string DefaultValue,
        IReadOnlyList<string>? AllowedValues,
        string? SecretRef,
        int? MinInt,
        int? MaxInt,
        string Description);
}
