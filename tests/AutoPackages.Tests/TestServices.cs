using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Context;

namespace AutoPackages.Tests;

/// <summary>
/// Fully valid sample service implementation for unit test packages.
/// </summary>
[AutoSharpService("valid-test-service", DisplayName = "Valid Test Service", Description = "A valid test service for package validation.", Version = "1.0.0", Capabilities = new[] { "test-cap" })]
[AutoSharpCapability("test-cap", DisplayName = "Test Capability", Description = "Capability for testing.")]
public class SampleValidTestService : IAutoSharpService
{
    [AutoSharpProperty("timeout", DisplayName = "Timeout Seconds", Description = "Configurable timeout.")]
    public int Timeout { get; set; } = 30;

    [AutoSharpAction("process", DisplayName = "Process Item", Description = "Processes an input item.", RequiredCapabilities = new[] { "test-cap" })]
    [return: AutoSharpOutput("result", DisplayName = "Processed Result")]
    public string ProcessItem(
        [AutoSharpParameter("item-name", DisplayName = "Item Name", Description = "The name of the item to process.", IsRequired = true)] string itemName,
        [AutoSharpParameter("retries", DisplayName = "Max Retries", IsRequired = false, DefaultValue = 3)] int retries = 3,
        IServiceExecutionContext? context = null)
    {
        return $"Processed: {itemName} (retries: {retries})";
    }
}

/// <summary>
/// Service with a static constructor and instance constructor designed to verify that
/// static metadata inspection and validation NEVER execute plugin code.
/// </summary>
[AutoSharpService("safety-test-service", DisplayName = "Safety Test Service", Version = "1.0.0")]
public class SampleSafetyTestService : IAutoSharpService
{
    public static bool StaticConstructorWasInvoked { get; set; } = false;
    public static bool InstanceConstructorWasInvoked { get; set; } = false;

    static SampleSafetyTestService()
    {
        StaticConstructorWasInvoked = true;
    }

    public SampleSafetyTestService()
    {
        InstanceConstructorWasInvoked = true;
    }

    [AutoSharpAction("ping", DisplayName = "Ping")]
    [return: AutoSharpOutput("pong")]
    public string Ping() => "pong";
}

