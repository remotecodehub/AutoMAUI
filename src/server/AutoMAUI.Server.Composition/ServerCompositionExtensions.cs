using AutoMAUI.Server.Application.Configuration;
using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Workflows;
using AutoMAUI.Server.Application.Workflows.Authoring;
using AutoMAUI.Server.Application.Workflows.Executions;
using AutoMAUI.Server.Infrastructure.Inference;
using AutoMAUI.Server.Infrastructure.Manifests;
using AutoMAUI.Server.Infrastructure.Models;
using AutoMAUI.Server.Infrastructure.Persistence;
using AutoMAUI.Server.Infrastructure.Provisioning;
using AutoMAUI.Server.Infrastructure.Workflows.Elsa;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AutoMAUI.Server.Composition;

/// <summary>
/// Centralizes dependency injection registration for the AutoMAUI server.
/// </summary>
public static class ServerCompositionExtensions
{
    /// <summary>
    /// Registers AutoMAUI server application services, persistence adapters, Elsa execution services, and validated options.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="configuration">The application configuration root.</param>
    /// <returns>The configured <see cref="IServiceCollection"/> instance.</returns>
    public static IServiceCollection AddAutoMauiServer(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<ServerOptions>()
            .Bind(configuration.GetSection(ServerOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<WorkflowExecutionOptions>()
            .Bind(configuration.GetSection(WorkflowExecutionOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<HttpActivityOptions>()
            .Bind(configuration.GetSection(HttpActivityOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<DelayActivityOptions>()
            .Bind(configuration.GetSection(DelayActivityOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<DataTransformActivityOptions>()
            .Bind(configuration.GetSection(DataTransformActivityOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<InferenceOptions>()
            .Bind(configuration.GetSection(InferenceOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<ManifestRegistryOptions>()
            .Bind(configuration.GetSection(ManifestRegistryOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<ProvisioningOptions>()
            .Bind(configuration.GetSection(ProvisioningOptions.SectionName))
            .PostConfigure(opts => ApplyProvisioningEnvironmentFallbacks(opts, configuration))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<ModelStorageOptions>()
            .Bind(configuration.GetSection(ModelStorageOptions.SectionName))
            .PostConfigure(opts => ApplyModelStorageEnvironmentFallbacks(opts, configuration))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IWorkflowService, WorkflowService>();
        services.AddScoped<IWorkflowExecutionService, WorkflowExecutionService>();
        services.AddScoped<IWorkflowAuthoringService, WorkflowAuthoringService>();
        services.AddScoped<IManifestRegistryService, ManifestRegistryService>();
        services.AddAutoMauiPersistence();
        services.AddAutoMauiElsaExecution();
        services.AddAutoMauiInference();
        services.AddAutoMauiManifestRegistry();
        services.AddAutoMauiProvisioning();
        services.AddAutoMauiModelManagement();

        return services;
    }

    /// <summary>
    /// Applies standard Stage 09.01 flat environment variable fallbacks into <see cref="ProvisioningOptions"/>
    /// without overwriting explicit hierarchical configuration values.
    /// </summary>
    private static void ApplyProvisioningEnvironmentFallbacks(ProvisioningOptions opts, IConfiguration config)
    {
        opts.HuggingFaceToken ??= config["HF_TOKEN"];
        opts.InferenceApiKey ??= config["AUTOMAI_INFERENCE_API_KEY"];
        if (!string.IsNullOrWhiteSpace(config["HF_REPO_ID"])) opts.DefaultModelRepoId = config["HF_REPO_ID"]!;
        if (!string.IsNullOrWhiteSpace(config["HF_FILENAME"])) opts.DefaultModelFilename = config["HF_FILENAME"]!;
        if (!string.IsNullOrWhiteSpace(config["HF_REVISION"])) opts.DefaultModelRevision = config["HF_REVISION"];

        opts.Cloudflare.TunnelToken ??= config["CLOUDFLARE_TUNNEL_TOKEN"];
        opts.Cloudflare.TunnelName ??= config["CLOUDFLARE_TUNNEL_NAME"];
        opts.Cloudflare.TunnelHostname ??= config["CLOUDFLARE_TUNNEL_HOSTNAME"];

        opts.Colab.ApiKey ??= config["AUTOMAI_COLAB_API_KEY"];
        opts.Colab.AuthBase64 ??= config["AUTOMAI_COLAB_AUTH_B64"];
        opts.Colab.Endpoint ??= config["AUTOMAI_COLAB_ENDPOINT"];

        opts.RunPod.ApiKey ??= config["RUNPOD_API_KEY"];
        opts.VastAi.ApiKey ??= config["VASTAI_API_KEY"];
        opts.LambdaCloud.ApiKey ??= config["LAMBDA_API_KEY"];

        opts.Kaggle.ApiToken ??= config["KAGGLE_API_TOKEN"];
        opts.Kaggle.Username ??= config["KAGGLE_USERNAME"];
        if (!string.IsNullOrWhiteSpace(config["AUTOMAI_KAGGLE_KERNEL"])) opts.Kaggle.KernelSlug = config["AUTOMAI_KAGGLE_KERNEL"];
        if (!string.IsNullOrWhiteSpace(config["AUTOMAI_KAGGLE_ACCELERATOR"])) opts.Kaggle.DefaultAccelerator = config["AUTOMAI_KAGGLE_ACCELERATOR"]!;
        if (int.TryParse(config["AUTOMAI_KAGGLE_EXECUTION_TIMEOUT_SECONDS"], out var kaggleTimeout) && kaggleTimeout is >= 30 and <= 3600)
        {
            opts.Kaggle.ExecutionTimeoutSeconds = kaggleTimeout;
        }
    }

    /// <summary>
    /// Applies flat environment variable fallbacks into <see cref="ModelStorageOptions"/>
    /// without overwriting explicit hierarchical configuration values.
    /// </summary>
    private static void ApplyModelStorageEnvironmentFallbacks(ModelStorageOptions opts, IConfiguration config)
    {
        if (!string.IsNullOrWhiteSpace(config["AUTOMAI_MODELS_DIR"]))
        {
            opts.ModelsDirectory = config["AUTOMAI_MODELS_DIR"]!;
        }

        opts.ModelPath ??= config["AUTOMAI_MODEL_PATH"];
        opts.RepositoryId ??= config["HF_REPO_ID"];
        opts.Filename ??= config["HF_FILENAME"];

        if (!string.IsNullOrWhiteSpace(config["HF_REVISION"]))
        {
            opts.Revision = config["HF_REVISION"]!;
        }
    }
}
