using AutoMAUI.Client.Cli;
using AutoMAUI.Client.Cli.Services;
using AutoMAUI.Client.Core.Api.Clients;
using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.DependencyInjection;
using AutoMAUI.Client.Core.Services;
using Microsoft.Extensions.DependencyInjection;

var parsed = CliArguments.Parse(args);
if (!parsed.IsValid)
{
    Console.Error.WriteLine($"Error: {parsed.ErrorMessage}");
    return 1;
}

if (parsed.ShowHelp)
{
    Console.WriteLine(CliArguments.GetHelpText());
    return 0;
}

using var shutdownCts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdownCts.Cancel();
};

if (parsed.IsBridgeMode)
{
    await using var bridge = CliBrowserBridgeServer.Create(parsed);
    await bridge.StartAsync(shutdownCts.Token);

    Console.WriteLine($"AutoMAUI CLI Browser Bridge listening on: {bridge.BoundUrl}");
    Console.WriteLine($"Forwarding allowlisted workflow operations to: {bridge.ServerEndpoint}");
    Console.WriteLine($"Session pairing token (paste into browser, never share): {bridge.SessionToken}");
    Console.WriteLine("Press Ctrl+C to stop the bridge.");

    try
    {
        await Task.Delay(Timeout.Infinite, shutdownCts.Token);
    }
    catch (OperationCanceledException)
    {
        // Graceful shutdown requested.
    }

    await bridge.StopAsync();
    return 0;
}

var services = new ServiceCollection();
services.AddSingleton<ISecretStore, ConsoleOsSecretStore>();
services.AddSingleton<ISecretPreferences, ConsoleSecretPreferences>();
services.AddAutoMauiClientCore(
    hostKind: ClientHostKind.Cli,
    configureApi: options => options.BaseAddress = parsed.ServerEndpoint);

await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();

var agent = new CliConsoleAgent(
    scope.ServiceProvider.GetRequiredService<ServerApiOptions>(),
    scope.ServiceProvider.GetRequiredService<IServerConnectivityService>(),
    scope.ServiceProvider.GetRequiredService<IWorkflowsApiClient>(),
    scope.ServiceProvider.GetRequiredService<IWorkflowAuthoringApiClient>(),
    scope.ServiceProvider.GetRequiredService<IWorkflowExecutionsApiClient>(),
    scope.ServiceProvider.GetRequiredService<IInferenceApiClient>(),
    Console.Out,
    Console.In,
    scope.ServiceProvider.GetRequiredService<IAuthApiClient>(),
    scope.ServiceProvider.GetRequiredService<IAuthSessionService>(),
    scope.ServiceProvider.GetRequiredService<ISetupApiClient>(),
    scope.ServiceProvider.GetRequiredService<IApiKeysApiClient>(),
    scope.ServiceProvider.GetRequiredService<IProviderProfilesApiClient>(),
    scope.ServiceProvider.GetRequiredService<IProvisioningApiClient>(),
    scope.ServiceProvider.GetRequiredService<IModelsApiClient>());

return string.IsNullOrWhiteSpace(parsed.SingleCommand)
    ? await agent.RunInteractiveAsync(shutdownCts.Token)
    : await agent.ExecuteCommandAsync(parsed.SingleCommand, isInteractive: false, shutdownCts.Token);
