using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Metadata;

namespace AutoPackages.Abstractions.Tests;

public class ServiceContractValidatorTests
{
    private static ServiceDescriptor CreateValidDescriptor()
    {
        return new ServiceDescriptor(
            Id: "valid-service",
            DisplayName: "Valid Service",
            Description: "A valid test service descriptor.",
            Version: "1.0.0",
            ContractVersion: ServiceContractVersion.Current,
            Capabilities: new[] { new CapabilityDescriptor("text-processing", "Text Processing") },
            Actions: new[]
            {
                new ActionDescriptor(
                    Id: "to-upper",
                    DisplayName: "To Upper",
                    Parameters: new[] { new ParameterDescriptor("text", PublicTypeDescriptor.String()) },
                    Output: new OutputDescriptor("result", PublicTypeDescriptor.String()))
            },
            Properties: new[]
            {
                new PropertyDescriptor("timeout-seconds", PublicTypeDescriptor.Integer(), "Timeout Seconds")
            });
    }

    [Fact]
    public void Validate_ValidDescriptor_Succeeds()
    {
        var descriptor = CreateValidDescriptor();
        var result = ServiceContractValidator.Validate(descriptor);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Validate_NullDescriptor_ReturnsMissingServiceIdError()
    {
        var result = ServiceContractValidator.Validate(null);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingServiceId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_EmptyServiceId_ReturnsError(string serviceId)
    {
        var descriptor = CreateValidDescriptor() with { Id = serviceId };
        var result = ServiceContractValidator.Validate(descriptor);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingServiceId);
    }

    [Theory]
    [InlineData("service with spaces")]
    [InlineData("service/slash")]
    [InlineData("service@special!")]
    public void Validate_InvalidServiceId_ReturnsError(string serviceId)
    {
        var descriptor = CreateValidDescriptor() with { Id = serviceId };
        var result = ServiceContractValidator.Validate(descriptor);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.InvalidServiceId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_MissingContractVersion_ReturnsError(string version)
    {
        var descriptor = CreateValidDescriptor() with { ContractVersion = version };
        var result = ServiceContractValidator.Validate(descriptor);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingContractVersion);
    }

    [Theory]
    [InlineData("9.9")]
    [InlineData("unsupported")]
    public void Validate_UnsupportedContractVersion_ReturnsError(string version)
    {
        var descriptor = CreateValidDescriptor() with { ContractVersion = version };
        var result = ServiceContractValidator.Validate(descriptor);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.UnsupportedContractVersion);
    }

    [Fact]
    public void Validate_DuplicateCapabilityId_ReturnsError()
    {
        var descriptor = CreateValidDescriptor() with
        {
            Capabilities = new[]
            {
                new CapabilityDescriptor("cap1"),
                new CapabilityDescriptor("cap1")
            }
        };

        var result = ServiceContractValidator.Validate(descriptor);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.DuplicateCapabilityId);
    }

    [Fact]
    public void Validate_DuplicateActionId_ReturnsError()
    {
        var descriptor = CreateValidDescriptor() with
        {
            Actions = new[]
            {
                new ActionDescriptor("action1"),
                new ActionDescriptor("action1")
            }
        };

        var result = ServiceContractValidator.Validate(descriptor);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.DuplicateActionId);
    }

    [Fact]
    public void Validate_DuplicateParameterName_ReturnsError()
    {
        var descriptor = CreateValidDescriptor() with
        {
            Actions = new[]
            {
                new ActionDescriptor(
                    "action1",
                    Parameters: new[]
                    {
                        new ParameterDescriptor("param1", PublicTypeDescriptor.String()),
                        new ParameterDescriptor("param1", PublicTypeDescriptor.Integer())
                    })
            }
        };

        var result = ServiceContractValidator.Validate(descriptor);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.DuplicateParameterName);
    }

    [Fact]
    public void Validate_DuplicatePropertyId_ReturnsError()
    {
        var descriptor = CreateValidDescriptor() with
        {
            Properties = new[]
            {
                new PropertyDescriptor("prop1", PublicTypeDescriptor.String()),
                new PropertyDescriptor("prop1", PublicTypeDescriptor.Integer())
            }
        };

        var result = ServiceContractValidator.Validate(descriptor);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.DuplicatePropertyId);
    }

    [Fact]
    public void Validate_UnsupportedTypeIdentifier_ReturnsError()
    {
        var descriptor = CreateValidDescriptor() with
        {
            Actions = new[]
            {
                new ActionDescriptor(
                    "action1",
                    Parameters: new[]
                    {
                        new ParameterDescriptor("param1", new PublicTypeDescriptor("unsupported-custom-type"))
                    })
            }
        };

        var result = ServiceContractValidator.Validate(descriptor);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ServiceContractDiagnosticCodes.UnsupportedTypeIdentifier);
    }
}

