using Android.App;
using Android.Runtime;

namespace AutoMAUI.Client;

/// <summary>
/// Android application entry point for the AutoMAUI .NET MAUI host.
/// </summary>
#if DEBUG
[Application(UsesCleartextTraffic = true)]
#else
[Application]
#endif
public class MainApplication : MauiApplication
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MainApplication"/> class.
    /// </summary>
    /// <param name="handle">The native JNI handle.</param>
    /// <param name="ownership">The JNI handle ownership mode.</param>
    public MainApplication(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    /// <inheritdoc />
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
