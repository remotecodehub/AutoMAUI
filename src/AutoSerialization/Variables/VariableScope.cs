namespace AutoSerialization;

/// <summary>
/// Defines the canonical visibility and resolution scopes supported for automation variables and configuration (Issue #4).
/// </summary>
public enum VariableScope
{
    /// <summary>
    /// Host environment configuration binding declared in <c>index.json</c> (<c>environment</c>).
    /// Read-only and available for the entire automation run.
    /// </summary>
    Environment = 0,

    /// <summary>
    /// Package-wide automation variable declared in <c>index.json</c> (<c>variables</c>).
    /// Visible across all entrypoints, graphs, and scripts in the automation run.
    /// </summary>
    Package = 1,

    /// <summary>
    /// Workflow-scoped variable declared at the root of a <c>graph.json</c> or <c>script.json</c> document.
    /// Visible throughout the execution of that workflow document and unavailable once the workflow completes.
    /// </summary>
    Workflow = 2,

    /// <summary>
    /// Block- or iteration-scoped variable (such as a loop's <c>itemVariable</c> or <c>indexVariable</c>).
    /// Visible only within the owning control-flow block/iteration and unavailable once the block exits.
    /// </summary>
    Local = 3
}

/// <summary>
/// Defines the lifecycle duration of a variable value during an automation execution.
/// </summary>
public enum VariableLifetime
{
    /// <summary>
    /// Value lives for the entire automation package run (applies to <see cref="VariableScope.Environment"/> and <see cref="VariableScope.Package"/>).
    /// </summary>
    Run = 0,

    /// <summary>
    /// Value lives for the execution of a single workflow document (<c>graph.json</c> or <c>script.json</c>)
    /// and ceases to be available when the workflow finishes (applies to <see cref="VariableScope.Workflow"/>).
    /// </summary>
    Workflow = 1,

    /// <summary>
    /// Value lives only for the duration of a lexical control-flow block or loop iteration
    /// and ceases to be available immediately when the block/loop exits (applies to <see cref="VariableScope.Local"/>).
    /// </summary>
    Block = 2
}

/// <summary>
/// Canonical string constants and resolution rules for <see cref="VariableScope"/> and <see cref="VariableLifetime"/>.
/// </summary>
public static class VariableScopes
{
    public const string Environment = "environment";
    public const string Package = "package";
    public const string Global = "global";
    public const string Workflow = "workflow";
    public const string Script = "script";
    public const string Graph = "graph";
    public const string Local = "local";
    public const string Node = "node";
    public const string Iteration = "iteration";
    public const string Block = "block";

    /// <summary>
    /// Converts a <see cref="VariableScope"/> to its canonical serialized string representation.
    /// </summary>
    public static string ToCanonicalString(VariableScope scope) => scope switch
    {
        VariableScope.Environment => Environment,
        VariableScope.Package => Package,
        VariableScope.Workflow => Workflow,
        VariableScope.Local => Local,
        _ => Package
    };

    /// <summary>
    /// Returns the deterministic <see cref="VariableLifetime"/> associated with a <see cref="VariableScope"/>.
    /// </summary>
    public static VariableLifetime GetLifetime(VariableScope scope) => scope switch
    {
        VariableScope.Environment => VariableLifetime.Run,
        VariableScope.Package => VariableLifetime.Run,
        VariableScope.Workflow => VariableLifetime.Workflow,
        VariableScope.Local => VariableLifetime.Block,
        _ => VariableLifetime.Run
    };

    /// <summary>
    /// Attempts to parse a serialized scope string into a <see cref="VariableScope"/>.
    /// If <paramref name="scopeText"/> is null or empty, returns <paramref name="defaultScope"/>.
    /// </summary>
    public static bool TryParse(string? scopeText, VariableScope defaultScope, out VariableScope scope)
    {
        if (string.IsNullOrWhiteSpace(scopeText))
        {
            scope = defaultScope;
            return true;
        }

        switch (scopeText.Trim().ToLowerInvariant())
        {
            case Environment:
            case "env":
                scope = VariableScope.Environment;
                return true;

            case Package:
            case Global:
            case "manifest":
                scope = VariableScope.Package;
                return true;

            case Workflow:
            case Script:
            case Graph:
                scope = VariableScope.Workflow;
                return true;

            case Local:
            case Node:
            case Iteration:
            case Block:
                scope = VariableScope.Local;
                return true;

            default:
                scope = defaultScope;
                return false;
        }
    }

    /// <summary>
    /// Determines whether a variable declared with <paramref name="declaredScope"/> is valid when declared inside <paramref name="containerScope"/>.
    /// </summary>
    public static bool IsScopeValidForContainer(VariableScope declaredScope, VariableScope containerScope) =>
        containerScope switch
        {
            VariableScope.Environment => declaredScope == VariableScope.Environment,
            VariableScope.Package => declaredScope == VariableScope.Package,
            VariableScope.Workflow => declaredScope is VariableScope.Workflow or VariableScope.Local,
            VariableScope.Local => declaredScope == VariableScope.Local,
            _ => false
        };

    /// <summary>
    /// Determines whether a variable in <paramref name="declarationScope"/> is visible from <paramref name="accessScope"/>.
    /// Inner scopes can read outer scopes (<c>Local</c> -> <c>Workflow</c> -> <c>Package</c> -> <c>Environment</c>),
    /// whereas outer scopes cannot read inner scopes.
    /// </summary>
    public static bool IsVisibleFrom(VariableScope declarationScope, VariableScope accessScope) =>
        (int)declarationScope <= (int)accessScope;
}

