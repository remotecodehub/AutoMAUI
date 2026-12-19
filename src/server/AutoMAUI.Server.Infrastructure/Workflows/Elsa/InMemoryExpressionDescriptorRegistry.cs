using System.Collections.Concurrent;
using Elsa.Expressions.Contracts;
using Elsa.Expressions.Models;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Minimal thread-safe <see cref="IExpressionDescriptorRegistry"/> for deterministic Elsa core execution.
/// </summary>
internal sealed class InMemoryExpressionDescriptorRegistry : IExpressionDescriptorRegistry
{
    /// <summary>
    /// Registered expression descriptors keyed by case-insensitive expression type name.
    /// </summary>
    private readonly ConcurrentDictionary<string, ExpressionDescriptor> _descriptors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Adds or replaces an expression descriptor in the registry.
    /// </summary>
    /// <param name="descriptor">The expression descriptor to register.</param>
    public void Add(ExpressionDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        _descriptors[descriptor.Type] = descriptor;
    }

    /// <summary>
    /// Adds or replaces multiple expression descriptors in the registry.
    /// </summary>
    /// <param name="descriptors">The expression descriptors to register.</param>
    public void AddRange(IEnumerable<ExpressionDescriptor> descriptors)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        foreach (var descriptor in descriptors)
        {
            Add(descriptor);
        }
    }

    /// <summary>
    /// Returns all registered expression descriptors.
    /// </summary>
    /// <returns>All registered <see cref="ExpressionDescriptor"/> entries.</returns>
    public IEnumerable<ExpressionDescriptor> ListAll() => _descriptors.Values.ToArray();

    /// <summary>
    /// Finds the first expression descriptor matching the supplied predicate.
    /// </summary>
    /// <param name="predicate">The match predicate.</param>
    /// <returns>The first matching descriptor, or <see langword="null"/>.</returns>
    public ExpressionDescriptor? Find(Func<ExpressionDescriptor, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return _descriptors.Values.FirstOrDefault(predicate);
    }

    /// <summary>
    /// Finds an expression descriptor by its type identifier.
    /// </summary>
    /// <param name="type">The expression type identifier.</param>
    /// <returns>The matching descriptor, or <see langword="null"/>.</returns>
    public ExpressionDescriptor? Find(string type)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            return null;
        }

        return _descriptors.GetValueOrDefault(type);
    }
}
