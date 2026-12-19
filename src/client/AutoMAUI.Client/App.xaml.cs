namespace AutoMAUI.Client;

/// <summary>
/// Represents the .NET MAUI application entry point and window lifecycle host.
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Initializes a new instance of the <see cref="App"/> class.
    /// </summary>
    public App()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override Window CreateWindow(IActivationState? activationState)
    {
        return new Window(new MainPage())
        {
            Title = "AutoMAUI"
        };
    }
}
