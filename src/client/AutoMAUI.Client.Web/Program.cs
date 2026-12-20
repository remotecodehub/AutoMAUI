using AutoMAUI.Client.Core.Api.Configuration;
using AutoMAUI.Client.Core.Services;
using AutoMAUI.Client.Shared;
using AutoMAUI.Client.Shared.DependencyInjection;
using AutoMAUI.Client.Shared.Services;
using AutoMAUI.Client.Web.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var serverApiSection = builder.Configuration.GetSection(ServerApiOptions.SectionName);
var configuredBaseAddress = serverApiSection[nameof(ServerApiOptions.BaseAddress)];

// In production WebAssembly deployments without an explicit cross-origin URL,
// default to the hosting origin to stay compatible with browser same-origin / CORS rules.
var effectiveBaseAddress = string.IsNullOrWhiteSpace(configuredBaseAddress)
    ? builder.HostEnvironment.BaseAddress
    : configuredBaseAddress;

var requestTimeoutSeconds = int.TryParse(
    serverApiSection[nameof(ServerApiOptions.RequestTimeoutSeconds)],
    out var parsedRequestTimeout)
    ? parsedRequestTimeout
    : ServerApiOptions.DefaultRequestTimeoutSeconds;

var healthCheckTimeoutSeconds = int.TryParse(
    serverApiSection[nameof(ServerApiOptions.HealthCheckTimeoutSeconds)],
    out var parsedHealthTimeout)
    ? parsedHealthTimeout
    : ServerApiOptions.DefaultHealthCheckTimeoutSeconds;

builder.Services.AddSingleton<IFormFactor, FormFactor>();
builder.Services.AddSingleton<ISecretStore>(new InMemorySecretStore(isSupported: false));
builder.Services.AddSingleton<ISecretPreferences, WasmSecretPreferences>();
builder.Services.AddAutoMauiClientShared(
    configure: options =>
    {
        options.HostName = "WebAssembly";
    },
    configureApi: apiOptions =>
    {
        apiOptions.BaseAddress = effectiveBaseAddress;
        apiOptions.RequestTimeoutSeconds = requestTimeoutSeconds;
        apiOptions.HealthCheckTimeoutSeconds = healthCheckTimeoutSeconds;
    },
    hostKind: ClientHostKind.WebAssembly);

var host = builder.Build();

// Trigger one best-effort, non-blocking inference warm-up on startup without delaying first render.
host.Services.GetRequiredService<IInferenceReadinessService>().StartBackgroundWarmUp();

await host.RunAsync();
