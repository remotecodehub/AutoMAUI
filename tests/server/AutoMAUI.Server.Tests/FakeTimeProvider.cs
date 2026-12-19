namespace AutoMAUI.Server.Tests;

/// <summary>
/// Deterministic <see cref="TimeProvider"/> test double with a controllable UTC clock.
/// </summary>
/// <param name="initialUtc">The initial UTC timestamp.</param>
internal sealed class FakeTimeProvider(DateTimeOffset initialUtc) : TimeProvider
{
    /// <summary>
    /// Current simulated UTC timestamp.
    /// </summary>
    private DateTimeOffset _currentUtc = initialUtc;

    /// <summary>
    /// Returns the current simulated UTC timestamp.
    /// </summary>
    /// <returns>The simulated UTC <see cref="DateTimeOffset"/>.</returns>
    public override DateTimeOffset GetUtcNow() => _currentUtc;

    /// <summary>
    /// Advances the simulated clock by the specified duration.
    /// </summary>
    /// <param name="delta">The time span to advance.</param>
    public void Advance(TimeSpan delta) => _currentUtc = _currentUtc.Add(delta);
}
