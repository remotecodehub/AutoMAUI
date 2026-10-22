using AutoPackages.Abstractions;

namespace AutoPackages.Tests;

public class ServicePackageAssemblyInspectorTests
{
    private readonly ServicePackageAssemblyInspector _inspector = new();

    [Fact]
    public void Inspect_CurrentAssembly_DiscoversAllServiceDescriptors()
    {
        var assemblyBytes = ServicePackageTestHelper.GetCurrentAssemblyBytes();
        using var stream = new MemoryStream(assemblyBytes);

        var result = _inspector.Inspect(stream, "AutoPackages.Tests.dll");

        Assert.True(result.HasValidMetadata);
        Assert.True(result.ReferencesAutoPackagesAbstractions);
        Assert.True(result.FoundAnyServiceMarker);
        Assert.True(result.FoundServiceImplementation);
        Assert.NotEmpty(result.Services);

        var validService = result.Services.FirstOrDefault(s => s.Id == "valid-test-service");
        Assert.NotNull(validService);
        Assert.Equal("Valid Test Service", validService.DisplayName);
        Assert.Equal("1.0.0", validService.Version);
        Assert.Equal(ServiceContractVersion.Current, validService.ContractVersion);

        // Capabilities
        Assert.Contains(validService.Capabilities!, c => c.Id == "test-cap");

        // Action
        var processAction = validService.Actions!.FirstOrDefault(a => a.Id == "process");
        Assert.NotNull(processAction);
        Assert.Equal("Process Item", processAction.DisplayName);
        Assert.NotNull(processAction.Output);
        Assert.Equal("result", processAction.Output.Id);
        Assert.Equal("string", processAction.Output.Type.TypeIdentifier);

        // Parameters
        var itemParam = processAction.Parameters!.FirstOrDefault(p => p.Name == "item-name");
        Assert.NotNull(itemParam);
        Assert.True(itemParam.IsRequired);
        Assert.Equal("string", itemParam.Type.TypeIdentifier);

        var retriesParam = processAction.Parameters!.FirstOrDefault(p => p.Name == "retries");
        Assert.NotNull(retriesParam);
        Assert.False(retriesParam.IsRequired);
        Assert.Equal("int", retriesParam.Type.TypeIdentifier);

        // Context parameters omitted
        Assert.DoesNotContain(processAction.Parameters!, p => p.Type.TypeIdentifier.Contains("Context"));

        // Property
        var timeoutProp = validService.Properties!.FirstOrDefault(p => p.Id == "timeout");
        Assert.NotNull(timeoutProp);
        Assert.Equal("int", timeoutProp.Type.TypeIdentifier);
        Assert.False(timeoutProp.IsReadOnly);
    }

    [Fact]
    public void Inspect_OrdinaryAssembly_ReturnsNoServiceMarkers()
    {
        var assemblyBytes = ServicePackageTestHelper.GetOrdinaryAssemblyBytes();
        using var stream = new MemoryStream(assemblyBytes);

        var result = _inspector.Inspect(stream, "AutoCore.dll");

        Assert.True(result.HasValidMetadata);
        Assert.False(result.ReferencesAutoPackagesAbstractions);
        Assert.False(result.FoundAnyServiceMarker);
        Assert.False(result.FoundServiceImplementation);
        Assert.Empty(result.Services);
    }

    [Fact]
    public void Inspect_InvalidBytes_ReturnsInvalidMetadata()
    {
        using var stream = new MemoryStream(new byte[] { 1, 2, 3, 4 });
        var result = _inspector.Inspect(stream, "corrupt.dll");

        Assert.False(result.HasValidMetadata);
        Assert.Empty(result.Services);
    }
}

