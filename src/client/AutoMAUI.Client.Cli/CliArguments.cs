using AutoMAUI.Client.Core.Api.Configuration;

namespace AutoMAUI.Client.Cli;

/// <summary>
/// Represents parsed and validated command-line options for <c>AutoMAUI.Client.Cli</c>.
/// Rejects secret-bearing command-line switches to prevent credential exposure in process listings.
/// </summary>
public sealed class CliArguments
{
    /// <summary>Default development Server API base address following the repository rule.</summary>
    public const string DefaultDevelopmentServerEndpoint = "http://192.168.3.2:5055/";

    /// <summary>Default trusted browser origins allowed to connect to the local CLI bridge.</summary>
    public static readonly IReadOnlyList<string> DefaultTrustedOrigins =
    [
        "http://localhost:5280",
        "https://localhost:7175"
    ];

    /// <summary>Forbidden CLI switches that must never accept secrets via process arguments.</summary>
    private static readonly string[] ForbiddenSecretSwitches =
    [
        "--api-key",
        "--secret",
        "--token",
        "--password",
        "--hf-token",
        "--admin-key"
    ];

    /// <summary>Gets a value indicating whether help text was requested.</summary>
    public bool ShowHelp { get; init; }

    /// <summary>Gets a value indicating whether Mode A (local browser HTTP bridge) was requested.</summary>
    public bool IsBridgeMode { get; init; }

    /// <summary>Gets the target AutoMAUI Server HTTP endpoint.</summary>
    public string ServerEndpoint { get; init; } = DefaultDevelopmentServerEndpoint;

    /// <summary>Gets the requested local loopback port for bridge mode (<c>0</c> selects an available port).</summary>
    public int BridgePort { get; init; }

    /// <summary>Gets the explicit allowlist of trusted browser origins permitted by bridge CORS.</summary>
    public IReadOnlyList<string> TrustedOrigins { get; init; } = DefaultTrustedOrigins;

    /// <summary>Gets an optional single non-interactive console command to execute and exit.</summary>
    public string? SingleCommand { get; init; }

    /// <summary>Gets the validation error message when parsing fails, or <see langword="null"/> when valid.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Gets a value indicating whether argument parsing succeeded.</summary>
    public bool IsValid => string.IsNullOrWhiteSpace(ErrorMessage);

    /// <summary>
    /// Parses command-line arguments into a validated <see cref="CliArguments"/> instance.
    /// </summary>
    /// <param name="args">The raw command-line arguments.</param>
    /// <returns>The parsed <see cref="CliArguments"/>.</returns>
    public static CliArguments Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var showHelp = false;
        var isBridgeMode = false;
        var serverEndpoint = Environment.GetEnvironmentVariable("AUTOMAUICLIENT_SERVERAPI_BASEADDRESS")
                             ?? DefaultDevelopmentServerEndpoint;
        var bridgePort = 0;
        var origins = new List<string>();
        string? singleCommand = null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (ForbiddenSecretSwitches.Any(s => arg.StartsWith(s, StringComparison.OrdinalIgnoreCase)))
            {
                return new CliArguments
                {
                    ErrorMessage = $"Passing secrets via CLI argument '{arg}' is prohibited. Use environment variables or secure storage instead."
                };
            }

            switch (arg)
            {
                case "-h":
                case "--help":
                    showHelp = true;
                    break;

                case "--bridge":
                    if (i + 1 >= args.Length || args[i + 1].StartsWith('-'))
                    {
                        return new CliArguments
                        {
                            ErrorMessage = "Missing <http_endpoint> argument after --bridge."
                        };
                    }

                    isBridgeMode = true;
                    serverEndpoint = args[++i];
                    break;

                case "--server":
                    if (i + 1 >= args.Length || args[i + 1].StartsWith('-'))
                    {
                        return new CliArguments
                        {
                            ErrorMessage = "Missing <http_endpoint> argument after --server."
                        };
                    }

                    serverEndpoint = args[++i];
                    break;

                case "--port":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out bridgePort) || bridgePort < 0 || bridgePort > 65535)
                    {
                        return new CliArguments
                        {
                            ErrorMessage = "Invalid --port value. Specify a TCP port between 0 and 65535."
                        };
                    }

                    break;

                case "--origin":
                    if (i + 1 >= args.Length || !Uri.TryCreate(args[i + 1], UriKind.Absolute, out var originUri) ||
                        (originUri.Scheme != Uri.UriSchemeHttp && originUri.Scheme != Uri.UriSchemeHttps))
                    {
                        return new CliArguments
                        {
                            ErrorMessage = "Invalid --origin value. Specify an explicit HTTP/HTTPS origin (no wildcards)."
                        };
                    }

                    origins.Add(originUri.GetLeftPart(UriPartial.Authority));
                    i++;
                    break;

                case "-c":
                case "--command":
                    if (i + 1 >= args.Length)
                    {
                        return new CliArguments
                        {
                            ErrorMessage = "Missing command string after --command."
                        };
                    }

                    singleCommand = args[++i];
                    break;

                default:
                    return new CliArguments
                    {
                        ErrorMessage = $"Unrecognized argument '{arg}'. Use --help to view supported options."
                    };
            }
        }

        if (!showHelp)
        {
            var optionsCheck = new ServerApiOptions { BaseAddress = serverEndpoint };
            if (!optionsCheck.TryGetValidatedBaseUri(out var normalized, out var urlError))
            {
                return new CliArguments
                {
                    ErrorMessage = urlError ?? "Invalid Server API base address."
                };
            }

            serverEndpoint = normalized!.AbsoluteUri;
        }

        return new CliArguments
        {
            ShowHelp = showHelp,
            IsBridgeMode = isBridgeMode,
            ServerEndpoint = serverEndpoint,
            BridgePort = bridgePort,
            TrustedOrigins = origins.Count > 0 ? origins : DefaultTrustedOrigins,
            SingleCommand = singleCommand
        };
    }

    /// <summary>
    /// Returns the formatted CLI help text documenting both execution modes and security rules.
    /// </summary>
    public static string GetHelpText() =>
        """
        AutoMAUI.Client.Cli — Shared Core CLI & Browser Bridge

        USAGE:
          AutoMAUI.Client.Cli [OPTIONS]

        MODES:
          Mode A (Browser Bridge):
            --bridge <http_endpoint>    Start a loopback-only HTTP bridge forwarding allowlisted
                                        workflow operations to the AutoMAUI Server API.
            --port <0-65535>            Optional local loopback port (default: 0 = auto-select).
            --origin <url>              Optional trusted browser origin (repeatable; defaults to
                                        http://localhost:5280 and https://localhost:7175).

          Mode B (Console Workflow Agent, default when --bridge is omitted):
            --server <http_endpoint>    AutoMAUI Server API base URL
                                        (default: AUTOMAUICLIENT_SERVERAPI_BASEADDRESS or http://192.168.3.2:5055/).
            -c, --command <cmd>         Execute a single non-interactive command and exit.

          General:
            -h, --help                  Display this help message.

        SECURITY:
          Never pass API keys, tokens, or passwords via command-line arguments.
          Bridge mode binds exclusively to loopback (127.0.0.1) and requires a session pairing token.
        """;
}
