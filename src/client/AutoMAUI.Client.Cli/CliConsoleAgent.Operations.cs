using AutoMAUI.Client.Core.Api.Contracts;

namespace AutoMAUI.Client.Cli;

/// <summary>
/// Implements authentication, setup readiness, API keys, provider profiles, provisioning,
/// instance operations, and model status commands for <see cref="CliConsoleAgent"/>.
/// Never accepts secrets via CLI arguments and enforces interactive confirmation for mutating/billable operations.
/// </summary>
public sealed partial class CliConsoleAgent
{
    /// <summary>Handles <c>auth ...</c> commands.</summary>
    private async Task<int> HandleAuthCommandAsync(string[] tokens, bool isInteractive, CancellationToken cancellationToken)
    {
        if (authClient is null || authSession is null)
        {
            await output.WriteLineAsync("Error: Authentication client is not configured.");
            return 1;
        }

        if (tokens.Length < 2)
        {
            await output.WriteLineAsync("Usage: auth <login|me|change-password|2fa>");
            return 1;
        }

        switch (tokens[1].ToLowerInvariant())
        {
            case "login":
                if (tokens.Length > 2)
                {
                    await output.WriteLineAsync("Error: Do not pass credentials as command-line arguments. Run 'auth login' interactively.");
                    return 1;
                }

                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'auth login' requires interactive secret entry and is rejected in --command non-interactive mode.");
                    return 1;
                }

                var email = await PromptLineAsync("Email: ", cancellationToken);
                var password = await PromptLineAsync("Password: ", cancellationToken);
                if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
                {
                    await output.WriteLineAsync("Error: Email and password are required.");
                    return 1;
                }

                var loginResult = await authClient.LoginAsync(new LoginRequest(email.Trim(), password), cancellationToken);
                if (!loginResult.IsSuccess || loginResult.Value is null)
                {
                    await output.WriteLineAsync($"Error: {loginResult.Error?.UserMessage ?? "Login failed."}");
                    return 1;
                }

                AuthTokenResult? issuedToken = loginResult.Value.Token;
                if (loginResult.Value.RequiresTwoFactor)
                {
                    await output.WriteLineAsync("Two-factor verification required. Check your email for the one-time code.");
                    var code = await PromptLineAsync("2FA Code: ", cancellationToken);
                    var tfaResult = await authClient.ConfirmTwoFactorLoginAsync(
                        new ConfirmTwoFactorLoginRequest(loginResult.Value.TwoFactorChallengeToken ?? string.Empty, code.Trim()),
                        cancellationToken);

                    if (!tfaResult.IsSuccess || tfaResult.Value is null)
                    {
                        await output.WriteLineAsync($"Error: {tfaResult.Error?.UserMessage ?? "2FA verification failed."}");
                        return 1;
                    }

                    issuedToken = tfaResult.Value;
                }

                if (issuedToken is null)
                {
                    await output.WriteLineAsync("Error: Server did not issue a token.");
                    return 1;
                }

                await authSession.SetTokenAsync(issuedToken, cancellationToken);
                await output.WriteLineAsync($"Signed in as {issuedToken.Email} (Roles: {string.Join(", ", issuedToken.Roles)})");
                if (issuedToken.MustChangePassword)
                {
                    await output.WriteLineAsync("WARNING: MustChangePassword is set. Run 'auth change-password' now.");
                }

                return 0;

            case "me":
                var me = await authClient.GetMeAsync(cancellationToken);
                if (!me.IsSuccess || me.Value is null)
                {
                    await output.WriteLineAsync($"Error: {me.Error?.UserMessage ?? "Unable to load profile."}");
                    return 1;
                }

                authSession.SetCurrentUser(me.Value);
                await output.WriteLineAsync(
                    $"User: {me.Value.Email} | Roles: {string.Join(", ", me.Value.Roles)} | 2FA: {(me.Value.TwoFactorEnabled ? "Enabled" : "Disabled")} | MustChangePassword: {me.Value.MustChangePassword}");
                return 0;

            case "change-password":
                if (tokens.Length > 2)
                {
                    await output.WriteLineAsync("Error: Do not pass passwords as command-line arguments. Run 'auth change-password' interactively.");
                    return 1;
                }

                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'auth change-password' requires interactive secret entry.");
                    return 1;
                }

                var currentPwd = await PromptLineAsync("Current Password: ", cancellationToken);
                var newPwd = await PromptLineAsync("New Password: ", cancellationToken);
                var changeRes = await authClient.ChangePasswordAsync(new ChangePasswordRequest(currentPwd, newPwd), cancellationToken);
                if (!changeRes.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {changeRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync("Password changed successfully.");
                return 0;

            case "2fa":
                return await HandleTwoFactorCommandAsync(tokens, isInteractive, cancellationToken);

            default:
                await output.WriteLineAsync($"Unknown auth subcommand '{tokens[1]}'.");
                return 1;
        }
    }

    /// <summary>Handles <c>auth 2fa &lt;request|confirm|disable&gt;</c>.</summary>
    private async Task<int> HandleTwoFactorCommandAsync(string[] tokens, bool isInteractive, CancellationToken cancellationToken)
    {
        if (tokens.Length < 3)
        {
            await output.WriteLineAsync("Usage: auth 2fa <request|confirm|disable>");
            return 1;
        }

        switch (tokens[2].ToLowerInvariant())
        {
            case "request":
                var reqRes = await authClient!.RequestTwoFactorActivationAsync(cancellationToken);
                if (!reqRes.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {reqRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync(reqRes.Value?.Message ?? "Two-factor activation code sent.");
                return 0;

            case "confirm":
                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'auth 2fa confirm' requires interactive OTP entry.");
                    return 1;
                }

                var code = await PromptLineAsync("Activation Code: ", cancellationToken);
                var confirmRes = await authClient!.ConfirmTwoFactorActivationAsync(new ConfirmTwoFactorActivationRequest(code.Trim()), cancellationToken);
                if (!confirmRes.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {confirmRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync("Two-factor authentication enabled.");
                return 0;

            case "disable":
                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'auth 2fa disable' requires interactive password entry and confirmation.");
                    return 1;
                }

                var pwd = await PromptLineAsync("Current Password: ", cancellationToken);
                if (!await ConfirmActionAsync("Disable email two-factor authentication? (y/N): ", cancellationToken))
                {
                    await output.WriteLineAsync("Canceled.");
                    return 0;
                }

                var disableRes = await authClient!.DisableTwoFactorAsync(new DisableTwoFactorRequest(pwd), cancellationToken);
                if (!disableRes.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {disableRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync("Two-factor authentication disabled.");
                return 0;

            default:
                await output.WriteLineAsync("Usage: auth 2fa <request|confirm|disable>");
                return 1;
        }
    }

    /// <summary>Handles <c>setup status</c>.</summary>
    private async Task<int> HandleSetupCommandAsync(string[] tokens, CancellationToken cancellationToken)
    {
        if (setupClient is null)
        {
            await output.WriteLineAsync("Error: Setup status client is not configured.");
            return 1;
        }

        if (tokens.Length < 2 || !string.Equals(tokens[1], "status", StringComparison.OrdinalIgnoreCase))
        {
            await output.WriteLineAsync("Usage: setup status");
            return 1;
        }

        var res = await setupClient.GetStatusAsync(cancellationToken);
        if (!res.IsSuccess || res.Value is null)
        {
            await output.WriteLineAsync($"Error: {res.Error?.UserMessage}");
            return 1;
        }

        var report = res.Value;
        await output.WriteLineAsync(
            $"Environment: {report.EnvironmentName} | Operational: {report.IsBaselineOperational} | Completed: {report.CompletedCount}/{report.TotalStages} (Required: {report.RequiredCompletedCount}/{report.RequiredTotalCount})");
        foreach (var stage in report.Stages)
        {
            await output.WriteLineAsync($"  [{stage.StageNumber:00}] {stage.Status,-10} {(stage.Required ? "(Required)" : "(Optional)")} {stage.Title} — {stage.Details}");
        }

        return 0;
    }

    /// <summary>Handles <c>apikey &lt;list|create|revoke&gt;</c>.</summary>
    private async Task<int> HandleApiKeyCommandAsync(string[] tokens, bool isInteractive, CancellationToken cancellationToken)
    {
        if (apiKeysClient is null)
        {
            await output.WriteLineAsync("Error: API keys client is not configured.");
            return 1;
        }

        if (tokens.Length < 2)
        {
            await output.WriteLineAsync("Usage: apikey <list|create|revoke>");
            return 1;
        }

        switch (tokens[1].ToLowerInvariant())
        {
            case "list":
                var listRes = await apiKeysClient.ListAsync(cancellationToken);
                if (!listRes.IsSuccess || listRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {listRes.Error?.UserMessage}");
                    return 1;
                }

                if (listRes.Value.Items.Count == 0)
                {
                    await output.WriteLineAsync("No API keys found.");
                    return 0;
                }

                foreach (var k in listRes.Value.Items)
                {
                    await output.WriteLineAsync($"{k.Id:D} | {k.Name} | {k.KeyPrefix} | Active: {k.IsActive} | Scopes: {string.Join(",", k.Scopes)}");
                }

                return 0;

            case "create":
                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'apikey create' requires interactive confirmation.");
                    return 1;
                }

                var name = await PromptLineAsync("Key Name: ", cancellationToken);
                var scopesRaw = await PromptLineAsync("Scopes (comma-separated): ", cancellationToken);
                var scopes = scopesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (string.IsNullOrWhiteSpace(name) || scopes.Length == 0)
                {
                    await output.WriteLineAsync("Error: Name and at least one scope are required.");
                    return 1;
                }

                if (!await ConfirmActionAsync($"Create API key '{name.Trim()}'? (y/N): ", cancellationToken))
                {
                    await output.WriteLineAsync("Canceled.");
                    return 0;
                }

                var createRes = await apiKeysClient.CreateAsync(new CreateApiKeyRequest(name.Trim(), scopes), cancellationToken);
                if (!createRes.IsSuccess || createRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {createRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Created API key {createRes.Value.Metadata.Id:D} ({createRes.Value.Metadata.KeyPrefix}).");
                await output.WriteLineAsync($"ONE-TIME PLAINTEXT KEY (copy now, never shown again): {createRes.Value.PlaintextKey}");
                return 0;

            case "revoke":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var keyId))
                {
                    await output.WriteLineAsync("Usage: apikey revoke <key-guid>");
                    return 1;
                }

                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'apikey revoke' requires interactive confirmation.");
                    return 1;
                }

                if (!await ConfirmActionAsync($"Revoke API key {keyId:D}? (y/N): ", cancellationToken))
                {
                    await output.WriteLineAsync("Canceled.");
                    return 0;
                }

                var revokeRes = await apiKeysClient.RevokeAsync(keyId, cancellationToken);
                if (!revokeRes.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {revokeRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Revoked API key {keyId:D}.");
                return 0;

            default:
                await output.WriteLineAsync("Usage: apikey <list|create|revoke>");
                return 1;
        }
    }

    /// <summary>Handles <c>profiles &lt;list|get|create|update|validate|set-default|delete&gt;</c>.</summary>
    private async Task<int> HandleProfilesCommandAsync(string[] tokens, bool isInteractive, CancellationToken cancellationToken)
    {
        if (profilesClient is null)
        {
            await output.WriteLineAsync("Error: Provider profiles client is not configured.");
            return 1;
        }

        if (tokens.Length < 2)
        {
            await output.WriteLineAsync("Usage: profiles <list|get|create|update|validate|set-default|delete>");
            return 1;
        }

        switch (tokens[1].ToLowerInvariant())
        {
            case "list":
                ComputeProviderKind? filter = null;
                if (tokens.Length >= 3)
                {
                    if (!Enum.TryParse<ComputeProviderKind>(tokens[2], ignoreCase: true, out var parsedProvider))
                    {
                        await output.WriteLineAsync($"Invalid provider '{tokens[2]}'.");
                        return 1;
                    }

                    filter = parsedProvider;
                }

                var listRes = await profilesClient.ListAsync(filter, cancellationToken);
                if (!listRes.IsSuccess || listRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {listRes.Error?.UserMessage}");
                    return 1;
                }

                if (listRes.Value.Items.Count == 0)
                {
                    await output.WriteLineAsync("No provider profiles configured.");
                    return 0;
                }

                foreach (var p in listRes.Value.Items)
                {
                    await output.WriteLineAsync(
                        $"{p.Id:D} | {p.Provider} | {p.DisplayName} | Account: {p.AccountIdentifier ?? "-"} | SecretRef: {p.SecretReference} | Enabled: {p.IsEnabled} | Default: {p.IsDefault}");
                }

                return 0;

            case "get":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var getId))
                {
                    await output.WriteLineAsync("Usage: profiles get <profile-guid>");
                    return 1;
                }

                var getRes = await profilesClient.GetAsync(getId, cancellationToken);
                if (!getRes.IsSuccess || getRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {getRes.Error?.UserMessage}");
                    return 1;
                }

                var prof = getRes.Value;
                await output.WriteLineAsync($"Profile {prof.Id:D}: {prof.DisplayName} ({prof.Provider})");
                await output.WriteLineAsync($"  Account: {prof.AccountIdentifier ?? "-"} | Enabled: {prof.IsEnabled} | Default: {prof.IsDefault}");
                await output.WriteLineAsync($"  SecretReference: {prof.SecretReference} | Metadata: {prof.NonSecretConfigJson}");
                return 0;

            case "create":
                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'profiles create' requires interactive input and confirmation.");
                    return 1;
                }

                var providerInput = await PromptLineAsync("Provider (GoogleColab|RunPod|VastAi|LambdaCloud): ", cancellationToken);
                if (!Enum.TryParse<ComputeProviderKind>(providerInput.Trim(), ignoreCase: true, out var providerKind))
                {
                    await output.WriteLineAsync($"Invalid provider '{providerInput}'.");
                    return 1;
                }

                var name = await PromptLineAsync("Profile Name: ", cancellationToken);
                var label = await PromptLineAsync("Account Label (optional, non-secret): ", cancellationToken);
                var secretRef = await PromptLineAsync("External Secret Reference Key (e.g. env:AUTOMAI_COLAB_AUTH_B64): ", cancellationToken);
                var metadata = await PromptLineAsync("Metadata JSON (default {}): ", cancellationToken);
                var isDefault = string.Equals((await PromptLineAsync("Set as default? (y/N): ", cancellationToken)).Trim(), "y", StringComparison.OrdinalIgnoreCase);

                var createRes = await profilesClient.CreateAsync(
                    new CreateProviderProfileRequest(
                        providerKind,
                        name.Trim(),
                        string.IsNullOrWhiteSpace(label) ? null : label.Trim(),
                        secretRef.Trim(),
                        string.IsNullOrWhiteSpace(metadata) ? "{}" : metadata.Trim(),
                        isDefault,
                        IsEnabled: true),
                    cancellationToken);

                if (!createRes.IsSuccess || createRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {createRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Created profile {createRes.Value.Id:D} ({createRes.Value.DisplayName}).");
                return 0;

            case "update":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var updateId))
                {
                    await output.WriteLineAsync("Usage: profiles update <profile-guid>");
                    return 1;
                }

                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'profiles update' requires interactive input.");
                    return 1;
                }

                var uName = await PromptLineAsync("New Profile Name: ", cancellationToken);
                var uLabel = await PromptLineAsync("Account Label (optional): ", cancellationToken);
                var uSecretRef = await PromptLineAsync("External Secret Reference Key: ", cancellationToken);
                var uMetadata = await PromptLineAsync("Metadata JSON (default {}): ", cancellationToken);
                var uEnabled = !string.Equals((await PromptLineAsync("Enabled? (Y/n): ", cancellationToken)).Trim(), "n", StringComparison.OrdinalIgnoreCase);
                var uDefault = string.Equals((await PromptLineAsync("Set as default? (y/N): ", cancellationToken)).Trim(), "y", StringComparison.OrdinalIgnoreCase);

                var updateRes = await profilesClient.UpdateAsync(
                    updateId,
                    new UpdateProviderProfileRequest(
                        uName.Trim(),
                        string.IsNullOrWhiteSpace(uLabel) ? null : uLabel.Trim(),
                        uSecretRef.Trim(),
                        string.IsNullOrWhiteSpace(uMetadata) ? "{}" : uMetadata.Trim(),
                        uDefault,
                        uEnabled),
                    cancellationToken);

                if (!updateRes.IsSuccess || updateRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {updateRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Updated profile {updateRes.Value.Id:D} ({updateRes.Value.DisplayName}).");
                return 0;

            case "validate":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var validateId))
                {
                    await output.WriteLineAsync("Usage: profiles validate <profile-guid>");
                    return 1;
                }

                var valRes = await profilesClient.ValidateAsync(validateId, verifyWithProvider: false, cancellationToken);
                if (!valRes.IsSuccess || valRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {valRes.Error?.UserMessage}");
                    return 1;
                }

                var vr = valRes.Value;
                await output.WriteLineAsync(
                    $"Profile {vr.Name} ({vr.Provider}) | Valid: {vr.IsValid} | SecretPresent: {vr.SecretReferencePresent} | {vr.DiagnosticMessage}");
                return vr.IsValid ? 0 : 1;

            case "set-default":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var defaultId))
                {
                    await output.WriteLineAsync("Usage: profiles set-default <profile-guid>");
                    return 1;
                }

                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'profiles set-default' requires interactive confirmation.");
                    return 1;
                }

                if (!await ConfirmActionAsync($"Set profile {defaultId:D} as default? (y/N): ", cancellationToken))
                {
                    await output.WriteLineAsync("Canceled.");
                    return 0;
                }

                var defRes = await profilesClient.SetDefaultAsync(defaultId, cancellationToken);
                if (!defRes.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {defRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Profile {defaultId:D} is now the default for {defRes.Value!.Provider}.");
                return 0;

            case "delete":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var deleteId))
                {
                    await output.WriteLineAsync("Usage: profiles delete <profile-guid>");
                    return 1;
                }

                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'profiles delete' requires interactive confirmation.");
                    return 1;
                }

                if (!await ConfirmActionAsync($"Delete provider profile {deleteId:D}? (y/N): ", cancellationToken))
                {
                    await output.WriteLineAsync("Canceled.");
                    return 0;
                }

                var delRes = await profilesClient.DeleteAsync(deleteId, cancellationToken);
                if (!delRes.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {delRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Deleted profile {deleteId:D}.");
                return 0;

            default:
                await output.WriteLineAsync("Usage: profiles <list|get|create|update|validate|set-default|delete>");
                return 1;
        }
    }

    /// <summary>Handles <c>providers list</c>.</summary>
    private async Task<int> HandleProvidersCommandAsync(string[] tokens, CancellationToken cancellationToken)
    {
        if (provisioningClient is null)
        {
            await output.WriteLineAsync("Error: Provisioning client is not configured.");
            return 1;
        }

        if (tokens.Length < 2 || !string.Equals(tokens[1], "list", StringComparison.OrdinalIgnoreCase))
        {
            await output.WriteLineAsync("Usage: providers list");
            return 1;
        }

        var res = await provisioningClient.ListProvidersAsync(cancellationToken);
        if (!res.IsSuccess || res.Value is null)
        {
            await output.WriteLineAsync($"Error: {res.Error?.UserMessage}");
            return 1;
        }

        foreach (var p in res.Value)
        {
            await output.WriteLineAsync(
                $"{p.Provider} ({p.DisplayName}) | Billing: {p.BillingTier} | Model: {p.ExecutionModel} | LiveEndpoint: {p.SupportsLiveInferenceEndpoint}");
        }

        return 0;
    }

    /// <summary>Handles interactive <c>provision</c> with explicit profile selection and confirmation.</summary>
    private async Task<int> HandleProvisionCommandAsync(string[] tokens, bool isInteractive, CancellationToken cancellationToken)
    {
        if (provisioningClient is null)
        {
            await output.WriteLineAsync("Error: Provisioning client is not configured.");
            return 1;
        }

        if (!isInteractive)
        {
            await output.WriteLineAsync("Error: 'provision' requires interactive confirmation and explicit profile selection.");
            return 1;
        }

        var providerInput = await PromptLineAsync("Provider (GoogleColab|RunPod|VastAi|LambdaCloud) [GoogleColab]: ", cancellationToken);
        var provider = string.IsNullOrWhiteSpace(providerInput)
            ? ComputeProviderKind.GoogleColab
            : Enum.TryParse<ComputeProviderKind>(providerInput.Trim(), ignoreCase: true, out var parsed)
                ? parsed
                : (ComputeProviderKind?)null;

        if (!provider.HasValue)
        {
            await output.WriteLineAsync($"Invalid provider '{providerInput}'.");
            return 1;
        }

        var profileIdInput = await PromptLineAsync("Provider Profile GUID (required for GoogleColab): ", cancellationToken);
        Guid? profileId = null;
        if (!string.IsNullOrWhiteSpace(profileIdInput))
        {
            if (!Guid.TryParse(profileIdInput.Trim(), out var parsedProfileId))
            {
                await output.WriteLineAsync("Error: Invalid profile GUID.");
                return 1;
            }

            profileId = parsedProfileId;
        }

        if (provider.Value == ComputeProviderKind.GoogleColab && !profileId.HasValue)
        {
            await output.WriteLineAsync("Error: Google Colab provisioning requires an explicitly selected profile GUID.");
            return 1;
        }

        var repoId = await PromptLineAsync("Model Repo ID (optional): ", cancellationToken);
        var filename = await PromptLineAsync("Model Filename (optional): ", cancellationToken);
        string? colabSession = null;
        if (provider.Value == ComputeProviderKind.GoogleColab)
        {
            colabSession = await PromptLineAsync("Colab Session Name (optional): ", cancellationToken);
        }

        if (!await ConfirmActionAsync($"Confirm provisioning on {provider.Value} (Profile: {profileId?.ToString("D") ?? "none"})? (y/N): ", cancellationToken))
        {
            await output.WriteLineAsync("Canceled.");
            return 0;
        }

        var res = await provisioningClient.ProvisionAsync(new ProvisionInferenceRequest
        {
            Provider = provider.Value,
            ProviderProfileId = profileId,
            ModelRepoId = string.IsNullOrWhiteSpace(repoId) ? null : repoId.Trim(),
            ModelFilename = string.IsNullOrWhiteSpace(filename) ? null : filename.Trim(),
            ColabSessionName = string.IsNullOrWhiteSpace(colabSession) ? null : colabSession.Trim()
        }, cancellationToken);

        if (!res.IsSuccess || res.Value is null)
        {
            await output.WriteLineAsync($"Error: {res.Error?.UserMessage}");
            return 1;
        }

        await output.WriteLineAsync(
            $"Provisioned instance {res.Value.Id:D} | Provider: {res.Value.Provider} | State: {res.Value.State} | Endpoint: {res.Value.InferenceEndpoint ?? "None/Pending"}");
        return 0;
    }

    /// <summary>Handles <c>instances &lt;list|get|colab|health|refresh|retry|terminate&gt;</c>.</summary>
    private async Task<int> HandleInstancesCommandAsync(string[] tokens, bool isInteractive, CancellationToken cancellationToken)
    {
        if (provisioningClient is null)
        {
            await output.WriteLineAsync("Error: Provisioning client is not configured.");
            return 1;
        }

        if (tokens.Length < 2)
        {
            await output.WriteLineAsync("Usage: instances <list|get|colab|health|refresh|retry|terminate>");
            return 1;
        }

        switch (tokens[1].ToLowerInvariant())
        {
            case "list":
                var listRes = await provisioningClient.ListInstancesAsync(includeArchived: false, cancellationToken);
                if (!listRes.IsSuccess || listRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {listRes.Error?.UserMessage}");
                    return 1;
                }

                if (listRes.Value.Count == 0)
                {
                    await output.WriteLineAsync("No provisioned instances found.");
                    return 0;
                }

                foreach (var inst in listRes.Value)
                {
                    await output.WriteLineAsync(
                        $"{inst.Id:D} | {inst.Provider} | {inst.State} | Profile: {inst.ProviderProfileId?.ToString("D") ?? "-"} | Endpoint: {inst.InferenceEndpoint ?? "-"}");
                }

                return 0;

            case "get":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var getId))
                {
                    await output.WriteLineAsync("Usage: instances get <instance-guid>");
                    return 1;
                }

                var getRes = await provisioningClient.GetInstanceAsync(getId, cancellationToken);
                if (!getRes.IsSuccess || getRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {getRes.Error?.UserMessage}");
                    return 1;
                }

                var i = getRes.Value;
                await output.WriteLineAsync($"Instance {i.Id:D} | {i.Provider} | State: {i.State} | LiveEndpointSupported: {i.SupportsLiveInferenceEndpoint}");
                await output.WriteLineAsync($"  Model: {i.ModelFilename} | Endpoint: {i.InferenceEndpoint ?? "None"} | Error: {i.LastErrorMessage ?? "None"}");
                return 0;

            case "colab":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var colabId))
                {
                    await output.WriteLineAsync("Usage: instances colab <instance-guid>");
                    return 1;
                }

                var colabRes = await provisioningClient.GetColabStatusAsync(colabId, cancellationToken);
                if (!colabRes.IsSuccess || colabRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {colabRes.Error?.UserMessage}");
                    return 1;
                }

                var c = colabRes.Value;
                await output.WriteLineAsync(
                    $"Colab {c.InstanceId:D} | Reachable: {c.IsReachable} | State: {c.State} | Endpoint: {c.InferenceEndpoint ?? "None"} | {c.DiagnosticMessage ?? c.NotebookExecutionStatus ?? "-"}");
                return 0;

            case "health":
                if (tokens.Length >= 3)
                {
                    if (!Guid.TryParse(tokens[2], out var hId))
                    {
                        await output.WriteLineAsync("Usage: instances health [instance-guid]");
                        return 1;
                    }

                    var hRes = await provisioningClient.CheckInstanceHealthAsync(hId, cancellationToken);
                    if (!hRes.IsSuccess || hRes.Value is null)
                    {
                        await output.WriteLineAsync($"Error: {hRes.Error?.UserMessage}");
                        return 1;
                    }

                    await output.WriteLineAsync(
                        $"Instance {hRes.Value.InstanceId:D} | State: {hRes.Value.OperationalState} | /v1/models: {hRes.Value.ModelsEndpointSucceeded} | SmokeTest: {hRes.Value.SmokeTestSucceeded}");
                    return 0;
                }

                var aggRes = await provisioningClient.CheckHealthAsync(cancellationToken);
                if (!aggRes.IsSuccess || aggRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {aggRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Aggregate Health: {aggRes.Value.AggregateStatus} ({aggRes.Value.HealthyCount}/{aggRes.Value.TotalCheckedCount} healthy)");
                return 0;

            case "refresh":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var refId))
                {
                    await output.WriteLineAsync("Usage: instances refresh <instance-guid>");
                    return 1;
                }

                var refRes = await provisioningClient.RefreshEndpointAsync(refId, cancellationToken);
                if (!refRes.IsSuccess || refRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {refRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Refreshed {refRes.Value.Id:D} | State: {refRes.Value.State} | Endpoint: {refRes.Value.InferenceEndpoint ?? "None"}");
                return 0;

            case "retry":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var retryId))
                {
                    await output.WriteLineAsync("Usage: instances retry <instance-guid>");
                    return 1;
                }

                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'instances retry' requires interactive confirmation.");
                    return 1;
                }

                if (!await ConfirmActionAsync($"Retry failed instance {retryId:D}? (y/N): ", cancellationToken))
                {
                    await output.WriteLineAsync("Canceled.");
                    return 0;
                }

                var retryRes = await provisioningClient.RetryAsync(retryId, cancellationToken);
                if (!retryRes.IsSuccess || retryRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {retryRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Retry initiated for {retryRes.Value.Id:D} | State: {retryRes.Value.State}");
                return 0;

            case "terminate":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var termId))
                {
                    await output.WriteLineAsync("Usage: instances terminate <instance-guid>");
                    return 1;
                }

                if (!isInteractive)
                {
                    await output.WriteLineAsync("Error: 'instances terminate' requires interactive confirmation.");
                    return 1;
                }

                if (!await ConfirmActionAsync($"Terminate instance {termId:D}? (y/N): ", cancellationToken))
                {
                    await output.WriteLineAsync("Canceled.");
                    return 0;
                }

                var termRes = await provisioningClient.TerminateAsync(termId, cancellationToken);
                if (!termRes.IsSuccess || termRes.Value is null)
                {
                    await output.WriteLineAsync($"Error: {termRes.Error?.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Terminated {termRes.Value.Id:D} | State: {termRes.Value.State}");
                return 0;

            default:
                await output.WriteLineAsync("Usage: instances <list|get|colab|health|refresh|retry|terminate>");
                return 1;
        }
    }

    /// <summary>Handles <c>models status</c>.</summary>
    private async Task<int> HandleModelsCommandAsync(string[] tokens, CancellationToken cancellationToken)
    {
        if (modelsClient is null)
        {
            await output.WriteLineAsync("Error: Models client is not configured.");
            return 1;
        }

        if (tokens.Length < 2 || !string.Equals(tokens[1], "status", StringComparison.OrdinalIgnoreCase))
        {
            await output.WriteLineAsync("Usage: models status");
            return 1;
        }

        var res = await modelsClient.GetStatusAsync(cancellationToken);
        if (!res.IsSuccess || res.Value is null)
        {
            await output.WriteLineAsync($"Error: {res.Error?.UserMessage}");
            return 1;
        }

        var m = res.Value;
        await output.WriteLineAsync(
            $"Model State: {m.State} | Repo: {m.RepositoryId ?? "None"} | File: {m.Filename ?? "None"} | Available: {m.IsAvailable} | HF Token: {m.HasHuggingFaceToken}");
        await output.WriteLineAsync($"  {m.SafeMessage}");
        return 0;
    }

    /// <summary>Prompts for a single input line interactively.</summary>
    private async Task<string> PromptLineAsync(string prompt, CancellationToken cancellationToken)
    {
        await output.WriteAsync(prompt);
        return await input.ReadLineAsync(cancellationToken) ?? string.Empty;
    }

    /// <summary>Prompts for an explicit <c>y</c>/<c>yes</c> confirmation.</summary>
    private async Task<bool> ConfirmActionAsync(string prompt, CancellationToken cancellationToken)
    {
        var answer = (await PromptLineAsync(prompt, cancellationToken)).Trim();
        return string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase);
    }
}
