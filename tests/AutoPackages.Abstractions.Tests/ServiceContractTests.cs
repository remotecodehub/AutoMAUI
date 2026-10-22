using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Context;
using AutoPackages.Abstractions.Metadata;

namespace AutoPackages.Abstractions.Tests;

public class ServiceContractTests
{
    [AutoSharpService("sample-calculator", DisplayName = "Calculator Service", Description = "Performs mathematical operations", Version = "1.0.0", Capabilities = new[] { "math-basic" })]
    [AutoSharpCapability("math-basic", DisplayName = "Basic Math", Description = "Arithmetic actions")]
    public class SampleCalculatorService : IAutoSharpService
    {
        [AutoSharpProperty("precision", DisplayName = "Decimal Precision", Description = "Decimal digits to retain")]
        public int Precision { get; set; } = 2;

        [AutoSharpAction("add", DisplayName = "Add Numbers", Description = "Computes the sum of two integers")]
        [return: AutoSharpOutput("sum", DisplayName = "Sum Result", Description = "The arithmetic sum")]
        public int Add(
            [AutoSharpParameter("a", DisplayName = "First Number")] int a,
            [AutoSharpParameter("b", DisplayName = "Second Number")] int b,
            IServiceExecutionContext? context = null,
            CancellationToken cancellationToken = default)
        {
            context?.Logger.LogInfo($"Adding {a} + {b}");
            return a + b;
        }

        [AutoSharpAction("clear-cache", DisplayName = "Clear Cache")]
        public void ClearCache()
        {
        }
    }

    public class UndecoratedService : IAutoSharpService
    {
        public void SomeMethod() { }
    }

    [Fact]
    public void Extractor_ExtractsFullMetadata_FromDecoratedClass()
    {
        var descriptor = ServiceMetadataExtractor.ExtractFromType(typeof(SampleCalculatorService));

        Assert.NotNull(descriptor);
        Assert.Equal("sample-calculator", descriptor.Id);
        Assert.Equal("Calculator Service", descriptor.DisplayName);
        Assert.Equal("Performs mathematical operations", descriptor.Description);
        Assert.Equal("1.0.0", descriptor.Version);
        Assert.Equal("1.0", descriptor.ContractVersion);

        // Capabilities
        Assert.NotNull(descriptor.Capabilities);
        Assert.Contains(descriptor.Capabilities, c => c.Id == "math-basic");

        // Properties
        Assert.NotNull(descriptor.Properties);
        var prop = Assert.Single(descriptor.Properties);
        Assert.Equal("precision", prop.Id);
        Assert.Equal("int", prop.Type.TypeIdentifier);
        Assert.False(prop.IsReadOnly);

        // Actions
        Assert.NotNull(descriptor.Actions);
        Assert.Equal(2, descriptor.Actions.Count);

        var addAction = descriptor.Actions.First(a => a.Id == "add");
        Assert.Equal("Add Numbers", addAction.DisplayName);

        // Parameters - context and cancellation token must be omitted from action input ports
        Assert.NotNull(addAction.Parameters);
        Assert.Equal(2, addAction.Parameters.Count);
        Assert.Equal("a", addAction.Parameters[0].Name);
        Assert.Equal("int", addAction.Parameters[0].Type.TypeIdentifier);
        Assert.Equal("b", addAction.Parameters[1].Name);
        Assert.Equal("int", addAction.Parameters[1].Type.TypeIdentifier);

        // Output
        Assert.NotNull(addAction.Output);
        Assert.Equal("sum", addAction.Output.Id);
        Assert.Equal("int", addAction.Output.Type.TypeIdentifier);

        // Void action
        var clearAction = descriptor.Actions.First(a => a.Id == "clear-cache");
        Assert.Null(clearAction.Output);
        Assert.Empty(clearAction.Parameters ?? Array.Empty<ParameterDescriptor>());
    }

    [Fact]
    public void Extractor_ReturnsNull_ForUndecoratedClass()
    {
        var descriptor = ServiceMetadataExtractor.ExtractFromType(typeof(UndecoratedService));
        Assert.Null(descriptor);
    }
}

