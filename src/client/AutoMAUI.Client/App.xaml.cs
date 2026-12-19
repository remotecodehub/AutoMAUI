using AutoMAUI.Client.Shared.Services;

namespace AutoMAUI.Client;

/// <summary>
/// Represents the .NET MAUI application entry point and window lifecycle host.
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Shared inference readiness orchestrator triggered once on startup without blocking rendering.
    /// </summary>
    private readonly IInferenceReadinessService _inferenceReadiness;

    /// <summary>
    /// Initializes a new instance of the <see cref="App"/> class.
    /// </summary>
    /// <param name="inferenceReadiness">The shared inference readiness orchestration service.</param>
    public App(IInferenceReadinessService inferenceReadiness)
    {
        ArgumentNullException.ThrowIfNull(inferenceReadiness);
        _inferenceReadiness = inferenceReadiness;
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override Window CreateWindow(IActivationState? activationState)
    {
        // Trigger one best-effort, non-blocking inference warm-up on startup (idempotent across window/resume events).
        _inferenceReadiness.StartBackgroundWarmUp();

        return new Window(new MainPage())
        {
            Title = "AutoMAUI"
        };
    }
}
