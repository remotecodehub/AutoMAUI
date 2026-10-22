namespace AutoPackages.Abstractions.Context;

/// <summary>
/// Service-facing variable and configuration store for reading and writing typed execution values.
/// </summary>
public interface IServiceVariables
{
    /// <summary>
    /// Attempts to retrieve a typed variable value by name.
    /// </summary>
    /// <typeparam name="T">The expected type.</typeparam>
    /// <param name="name">The variable name.</param>
    /// <param name="value">The variable value if found and convertible.</param>
    /// <returns><c>true</c> if the variable exists and is convertible; otherwise, <c>false</c>.</returns>
    bool TryGet<T>(string name, out T? value);

    /// <summary>
    /// Retrieves a typed variable value by name, or returns the default value if not found.
    /// </summary>
    /// <typeparam name="T">The expected type.</typeparam>
    /// <param name="name">The variable name.</param>
    /// <returns>The typed value, or default(T).</returns>
    T? Get<T>(string name);

    /// <summary>
    /// Sets a variable value by name for downstream nodes or steps.
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <param name="name">The variable name.</param>
    /// <param name="value">The value to store.</param>
    void Set<T>(string name, T? value);

    /// <summary>
    /// Gets a read-only snapshot of all currently declared variables.
    /// </summary>
    IReadOnlyDictionary<string, object?> GetAll();
}

