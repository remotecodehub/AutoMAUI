using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Api.Contracts;
using AutoMAUI.Client.Core.Services;

namespace AutoMAUI.Client.Cli;

/// <summary>
/// Standalone console workflow management agent (Mode B) delegating all operations to <c>AutoMAUI.Client.Core</c>.
/// </summary>
public sealed partial class CliConsoleAgent(
    ServerApiOptions apiOptions,
    IServerConnectivityService connectivityService,
    IWorkflowsApiClient workflowsClient,
    IWorkflowAuthoringApiClient authoringClient,
    IWorkflowExecutionsApiClient executionsClient,
    IInferenceApiClient inferenceClient,
    TextWriter output,
    TextReader input,
    IAuthApiClient? authClient = null,
    IAuthSessionService? authSession = null,
    ISetupApiClient? setupClient = null,
    IApiKeysApiClient? apiKeysClient = null,
    IProviderProfilesApiClient? profilesClient = null,
    IProvisioningApiClient? provisioningClient = null,
    IModelsApiClient? modelsClient = null)
{
    /// <summary>
    /// Runs the interactive REPL loop until the user enters <c>exit</c>/<c>quit</c> or cancellation is requested.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the interactive session.</param>
    /// <returns>Process exit code (<c>0</c> on normal exit).</returns>
    public async Task<int> RunInteractiveAsync(CancellationToken cancellationToken = default)
    {
        await output.WriteLineAsync($"AutoMAUI CLI Workflow Agent (Server: {apiOptions.GetSafeDisplayAddress()})");
        await output.WriteLineAsync("Type 'help' for available commands, or 'exit' to quit.");

        while (!cancellationToken.IsCancellationRequested)
        {
            await output.WriteAsync("automaui> ");
            var line = await input.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                break;
            }

            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (string.Equals(trimmed, "exit", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(trimmed, "quit", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            await ExecuteCommandAsync(trimmed, isInteractive: true, cancellationToken);
        }

        return 0;
    }

    /// <summary>
    /// Executes a single console agent command and writes structured, secret-free output.
    /// </summary>
    /// <param name="commandLine">The command text to execute.</param>
    /// <param name="isInteractive">Whether confirmation prompts are enabled for mutating/execution actions.</param>
    /// <param name="cancellationToken">A token that cancels the command.</param>
    /// <returns>Exit code (<c>0</c> on success, non-zero on validation or API error).</returns>
    public async Task<int> ExecuteCommandAsync(
        string commandLine,
        bool isInteractive = false,
        CancellationToken cancellationToken = default)
    {
        var tokens = commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return 0;
        }

        var verb = tokens[0].ToLowerInvariant();
        switch (verb)
        {
            case "help":
                await output.WriteLineAsync(
                    """
                    Commands:
                      help                                  Show available commands
                      server [url]                          Display or update the target Server API URL
                      health                                Check /health/live and /health/ready
                      auth login                            Sign in interactively (never pass secrets as CLI args)
                      auth me                               Inspect current authenticated user
                      auth change-password                  Change password interactively
                      auth 2fa <request|confirm|disable>    Manage email two-factor authentication
                      setup status                          Inspect Server progressive setup checklist
                      apikey list                           List scoped API keys
                      apikey create                         Create a scoped API key interactively
                      apikey revoke <id>                    Revoke an API key (requires confirmation)
                      profiles list [provider]              List compute provider profiles
                      profiles get <id>                     Inspect a provider profile
                      profiles create                       Create a provider profile interactively
                      profiles update <id>                  Update a provider profile interactively
                      profiles validate <id>                Validate a profile and secret reference presence
                      profiles set-default <id>             Set a profile as default (requires confirmation)
                      profiles delete <id>                  Delete a profile (requires confirmation)
                      providers list                        List registered compute providers and capabilities
                      provision                             Provision a Colab/GPU instance interactively
                      instances list                        List tracked inference instances
                      instances get <id>                    Inspect an inference instance
                      instances colab <id>                  Inspect Google Colab notebook status
                      instances health [id]                 Run aggregate or per-instance health check
                      instances refresh <id>                Refresh endpoint metadata
                      instances retry <id>                  Retry a failed instance (requires confirmation)
                      instances terminate <id>              Terminate an instance (requires confirmation)
                      models status                         Inspect server GGUF model status
                      inference                             Check /api/inference/status
                      chat <prompt>                         Send a model-testing chat prompt via Server
                      workflows list                        List persisted workflow definitions
                      workflows get <id>                    Inspect workflow details and latest steps
                      workflows catalog                     List live Server Elsa authoring activities
                      workflows validate <name> <activity>  Validate a candidate workflow definition
                      workflows create <name> <activity>    Create a new workflow definition
                      workflows run <id>                    Start a workflow execution
                      executions get <id>                   Inspect workflow execution status
                      executions cancel <id>                Cancel a workflow execution
                      exit                                  Quit interactive mode
                    """);
                return 0;

            case "auth":
                return await HandleAuthCommandAsync(tokens, isInteractive, cancellationToken);

            case "setup":
                return await HandleSetupCommandAsync(tokens, cancellationToken);

            case "apikey":
                return await HandleApiKeyCommandAsync(tokens, isInteractive, cancellationToken);

            case "profiles":
                return await HandleProfilesCommandAsync(tokens, isInteractive, cancellationToken);

            case "providers":
                return await HandleProvidersCommandAsync(tokens, cancellationToken);

            case "provision":
                return await HandleProvisionCommandAsync(tokens, isInteractive, cancellationToken);

            case "instances":
                return await HandleInstancesCommandAsync(tokens, isInteractive, cancellationToken);

            case "models":
                return await HandleModelsCommandAsync(tokens, cancellationToken);

            case "server":
                return await HandleServerCommandAsync(tokens);

            case "health":
                var health = await connectivityService.CheckConnectivityAsync(cancellationToken);
                await output.WriteLineAsync($"State: {health.State} | Server: {health.ConfiguredAddress}");
                await output.WriteLineAsync(health.StatusSummary);
                return health.State == ServerConnectivityState.Connected ? 0 : 1;

            case "inference":
                var inf = await inferenceClient.GetStatusAsync(cancellationToken);
                if (!inf.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {inf.Error!.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Provider: {inf.Value!.ProviderName} | State: {inf.Value.State} | Model: {inf.Value.ModelId ?? "None"}");
                return 0;

            case "chat":
                if (tokens.Length < 2)
                {
                    await output.WriteLineAsync("Usage: chat <prompt>");
                    return 1;
                }

                var prompt = commandLine[(commandLine.IndexOf(' ') + 1)..].Trim();
                var chatResult = await inferenceClient.ChatAsync(new InferenceChatRequest { Prompt = prompt }, cancellationToken);
                if (!chatResult.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {chatResult.Error!.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"[{chatResult.Value!.ModelId ?? chatResult.Value.ProviderName} · {chatResult.Value.LatencyMilliseconds:0.#} ms]");
                await output.WriteLineAsync(chatResult.Value.Reply);
                return 0;

            case "workflows":
                return await HandleWorkflowsCommandAsync(tokens, isInteractive, cancellationToken);

            case "executions":
                return await HandleExecutionsCommandAsync(tokens, cancellationToken);

            default:
                await output.WriteLineAsync($"Unknown command '{tokens[0]}'. Type 'help' for supported commands.");
                return 1;
        }
    }

    /// <summary>Handles <c>server [url]</c>.</summary>
    private async Task<int> HandleServerCommandAsync(string[] tokens)
    {
        if (tokens.Length == 1)
        {
            await output.WriteLineAsync($"Configured server: {apiOptions.GetSafeDisplayAddress()}");
            return 0;
        }

        var candidate = new ServerApiOptions { BaseAddress = tokens[1] };
        if (!candidate.TryGetValidatedBaseUri(out var uri, out var error))
        {
            await output.WriteLineAsync($"Invalid server URL: {error}");
            return 1;
        }

        apiOptions.BaseAddress = uri!.AbsoluteUri;
        await output.WriteLineAsync($"Server updated to: {apiOptions.GetSafeDisplayAddress()}");
        return 0;
    }

    /// <summary>Handles <c>workflows ...</c> subcommands.</summary>
    private async Task<int> HandleWorkflowsCommandAsync(
        string[] tokens,
        bool isInteractive,
        CancellationToken cancellationToken)
    {
        if (tokens.Length < 2)
        {
            await output.WriteLineAsync("Usage: workflows <list|get|catalog|validate|create|run>");
            return 1;
        }

        switch (tokens[1].ToLowerInvariant())
        {
            case "list":
                var list = await workflowsClient.ListAsync(cancellationToken);
                if (!list.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {list.Error!.UserMessage}");
                    return 1;
                }

                if (list.Value!.Count == 0)
                {
                    await output.WriteLineAsync("No workflows found.");
                    return 0;
                }

                foreach (var wf in list.Value)
                {
                    await output.WriteLineAsync($"{wf.Id:D} | {wf.Name} | {wf.Status} | Rev {wf.CurrentRevisionNumber}");
                }

                return 0;

            case "get":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var workflowId))
                {
                    await output.WriteLineAsync("Usage: workflows get <workflow-guid>");
                    return 1;
                }

                var detail = await workflowsClient.GetByIdAsync(workflowId, cancellationToken);
                if (!detail.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {detail.Error!.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"{detail.Value!.Name} ({detail.Value.Status}, Rev {detail.Value.CurrentRevisionNumber})");
                foreach (var step in detail.Value.LatestRevision.Steps)
                {
                    await output.WriteLineAsync($"  - {step.Id}: {step.ActivityType} ({step.Name})");
                }

                return 0;

            case "catalog":
                var catalog = await authoringClient.GetCatalogAsync(cancellationToken);
                if (!catalog.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {catalog.Error!.UserMessage}");
                    return 1;
                }

                foreach (var act in catalog.Value!.BuiltInActivities.Concat(catalog.Value.CustomActions))
                {
                    await output.WriteLineAsync($"{act.ActivityType} | {act.DisplayName} | {act.Source}");
                }

                return 0;

            case "validate":
                if (tokens.Length < 4)
                {
                    await output.WriteLineAsync("Usage: workflows validate <name> <activityType>");
                    return 1;
                }

                var valResult = await authoringClient.ValidateAsync(new ValidateWorkflowRequest
                {
                    Name = tokens[2],
                    Steps = [new WorkflowStepDto { Id = "step-1", ActivityType = tokens[3], Name = tokens[3] }]
                }, cancellationToken);

                if (!valResult.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {valResult.Error!.UserMessage}");
                    return 1;
                }

                if (valResult.Value!.IsValid)
                {
                    await output.WriteLineAsync("Validation passed.");
                    return 0;
                }

                foreach (var err in valResult.Value.Errors)
                {
                    await output.WriteLineAsync($"  [{err.Code}] {err.Field}: {err.Message}");
                }

                return 1;

            case "create":
                if (tokens.Length < 4)
                {
                    await output.WriteLineAsync("Usage: workflows create <name> <activityType>");
                    return 1;
                }

                var created = await authoringClient.CreateAsync(new CreateWorkflowRequest
                {
                    Name = tokens[2],
                    Steps = [new WorkflowStepDto { Id = "step-1", ActivityType = tokens[3], Name = tokens[3] }]
                }, cancellationToken);

                if (!created.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {created.Error!.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Created workflow {created.Value!.Id:D} ('{created.Value.Name}', Rev {created.Value.CurrentRevisionNumber}).");
                return 0;

            case "run":
                if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var runId))
                {
                    await output.WriteLineAsync("Usage: workflows run <workflow-guid>");
                    return 1;
                }

                if (isInteractive)
                {
                    await output.WriteAsync($"Start execution of workflow {runId:D}? (y/N): ");
                    var confirm = await input.ReadLineAsync(cancellationToken);
                    if (!string.Equals(confirm?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
                    {
                        await output.WriteLineAsync("Execution canceled.");
                        return 0;
                    }
                }

                var exec = await executionsClient.StartLatestAsync(runId, cancellationToken);
                if (!exec.IsSuccess)
                {
                    await output.WriteLineAsync($"Error: {exec.Error!.UserMessage}");
                    return 1;
                }

                await output.WriteLineAsync($"Execution {exec.Value!.Id:D} started (Status: {exec.Value.Status}).");
                return 0;

            default:
                await output.WriteLineAsync($"Unknown workflows subcommand '{tokens[1]}'.");
                return 1;
        }
    }

    /// <summary>Handles <c>executions ...</c> subcommands.</summary>
    private async Task<int> HandleExecutionsCommandAsync(string[] tokens, CancellationToken cancellationToken)
    {
        if (tokens.Length < 3 || !Guid.TryParse(tokens[2], out var executionId))
        {
            await output.WriteLineAsync("Usage: executions <get|cancel> <execution-guid>");
            return 1;
        }

        if (string.Equals(tokens[1], "get", StringComparison.OrdinalIgnoreCase))
        {
            var res = await executionsClient.GetByIdAsync(executionId, cancellationToken);
            if (!res.IsSuccess)
            {
                await output.WriteLineAsync($"Error: {res.Error!.UserMessage}");
                return 1;
            }

            await output.WriteLineAsync($"Execution {res.Value!.Id:D} | Status: {res.Value.Status} | Rev {res.Value.RevisionNumber}");
            return 0;
        }

        if (string.Equals(tokens[1], "cancel", StringComparison.OrdinalIgnoreCase))
        {
            var res = await executionsClient.CancelAsync(executionId, cancellationToken);
            if (!res.IsSuccess)
            {
                await output.WriteLineAsync($"Error: {res.Error!.UserMessage}");
                return 1;
            }

            await output.WriteLineAsync($"Execution {res.Value!.Id:D} canceled (Status: {res.Value.Status}).");
            return 0;
        }

        await output.WriteLineAsync($"Unknown executions subcommand '{tokens[1]}'.");
        return 1;
    }
}
