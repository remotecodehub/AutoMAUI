using AutoPackages.Abstractions;
using AutoPackages.Abstractions.Context;
using AutoPackages.Abstractions.Metadata;
using Xunit;

namespace AutoPackages.Abstractions.Tests;

public class ServiceContractComprehensiveCoverageTests
{
    [Fact]
    public void Attributes_BothParameterlessAndParameterizedConstructors_SetAllProperties()
    {
        var svcEmpty = new AutoSharpServiceAttribute
        {
            ServiceId = "svc-1",
            DisplayName = "Svc 1",
            Description = "Desc",
            Version = "1.0.0",
            ContractVersion = "1.0",
            Capabilities = new[] { "cap-a" }
        };
        var svcParam = new AutoSharpServiceAttribute("svc-2");
        Assert.Equal("svc-1", svcEmpty.ServiceId);
        Assert.Equal("Svc 1", svcEmpty.DisplayName);
        Assert.Equal("Desc", svcEmpty.Description);
        Assert.Equal("1.0.0", svcEmpty.Version);
        Assert.Equal("1.0", svcEmpty.ContractVersion);
        Assert.Single(svcEmpty.Capabilities!);
        Assert.Equal("svc-2", svcParam.ServiceId);

        var actEmpty = new AutoSharpActionAttribute
        {
            Id = "act-1",
            DisplayName = "Act 1",
            Description = "Act Desc",
            RequiredCapabilities = new[] { "cap-a" }
        };
        var actParam = new AutoSharpActionAttribute("act-2");
        Assert.Equal("act-1", actEmpty.Id);
        Assert.Equal("Act 1", actEmpty.DisplayName);
        Assert.Equal("Act Desc", actEmpty.Description);
        Assert.Single(actEmpty.RequiredCapabilities!);
        Assert.Equal("act-2", actParam.Id);

        var paramEmpty = new AutoSharpParameterAttribute
        {
            Name = "p-1",
            DisplayName = "P 1",
            Description = "P Desc",
            IsRequired = false,
            DefaultValue = "def"
        };
        var paramNamed = new AutoSharpParameterAttribute("p-2");
        Assert.Equal("p-1", paramEmpty.Name);
        Assert.Equal("P 1", paramEmpty.DisplayName);
        Assert.Equal("P Desc", paramEmpty.Description);
        Assert.False(paramEmpty.IsRequired);
        Assert.Equal("def", paramEmpty.DefaultValue);
        Assert.Equal("p-2", paramNamed.Name);

        var outEmpty = new AutoSharpOutputAttribute
        {
            Id = "out-1",
            DisplayName = "Out 1",
            Description = "Out Desc"
        };
        var outParam = new AutoSharpOutputAttribute("out-2");
        Assert.Equal("out-1", outEmpty.Id);
        Assert.Equal("Out 1", outEmpty.DisplayName);
        Assert.Equal("Out Desc", outEmpty.Description);
        Assert.Equal("out-2", outParam.Id);

        var propEmpty = new AutoSharpPropertyAttribute
        {
            Id = "prop-1",
            DisplayName = "Prop 1",
            Description = "Prop Desc",
            IsRequired = true,
            DefaultValue = 123
        };
        var propParam = new AutoSharpPropertyAttribute("prop-2");
        Assert.Equal("prop-1", propEmpty.Id);
        Assert.Equal("Prop 1", propEmpty.DisplayName);
        Assert.Equal("Prop Desc", propEmpty.Description);
        Assert.True(propEmpty.IsRequired);
        Assert.Equal(123, propEmpty.DefaultValue);
        Assert.Equal("prop-2", propParam.Id);
    }

    [Fact]
    public void ServiceContractDiagnostic_And_ServiceContractValidationResult_CoverAllMethodsAndBranches()
    {
        var diagWithTarget = new ServiceContractDiagnostic("SC001", "Error message", DiagnosticSeverity.Error, "my-target");
        var diagWithoutTarget = new ServiceContractDiagnostic("SC002", "Warn message", DiagnosticSeverity.Warning);

        Assert.Contains("[my-target]", diagWithTarget.ToString());
        Assert.DoesNotContain("[", diagWithoutTarget.ToString());

        var success = ServiceContractValidationResult.Success();
        Assert.True(success.IsValid);
        Assert.Empty(success.Diagnostics);

        var failSingle = ServiceContractValidationResult.Failure("SC001", "Single failure", "tgt");
        Assert.False(failSingle.IsValid);
        Assert.Single(failSingle.Errors);

        var failList = ServiceContractValidationResult.Failure(new[] { diagWithTarget, diagWithoutTarget });
        Assert.False(failList.IsValid);
        Assert.Single(failList.Errors);
        Assert.Single(failList.Warnings);

        var mutable = new ServiceContractValidationResult();
        mutable.AddInfo("SC999", "Info msg", "info-tgt");
        mutable.AddWarning("SC998", "Warn msg", "warn-tgt");
        Assert.True(mutable.IsValid);
        Assert.Single(mutable.Infos);
        Assert.Single(mutable.Warnings);
        Assert.Empty(mutable.Errors);

        mutable.AddDiagnostic(diagWithTarget);
        Assert.False(mutable.IsValid);
        Assert.Single(mutable.Errors);

        Assert.Throws<ArgumentNullException>(() => mutable.AddDiagnostic(null!));
    }

    [Fact]
    public void ServiceContractValidator_ValidatesAllErrorPathsAndBranches()
    {
        // Null descriptor
        var nullResult = ServiceContractValidator.Validate(null);
        Assert.False(nullResult.IsValid);
        Assert.Contains(nullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingServiceId);

        // Missing ServiceId and Missing ContractVersion
        var emptyResult = ServiceContractValidator.Validate(new ServiceDescriptor("", "Name", ContractVersion: ""));
        Assert.False(emptyResult.IsValid);
        Assert.Contains(emptyResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingServiceId);
        Assert.Contains(emptyResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingContractVersion);

        // Invalid ServiceId and Unsupported ContractVersion
        var invalidIdResult = ServiceContractValidator.Validate(new ServiceDescriptor("bad id!", "Name", ContractVersion: "99.9"));
        Assert.False(invalidIdResult.IsValid);
        Assert.Contains(invalidIdResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.InvalidServiceId);
        Assert.Contains(invalidIdResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.UnsupportedContractVersion);

        // Capabilities: null item, empty id, invalid id, duplicate id
        var capDescriptor = new ServiceDescriptor(
            "valid-svc",
            "Valid",
            ContractVersion: ServiceContractVersion.Current,
            Capabilities: new CapabilityDescriptor[]
            {
                null!,
                new(""),
                new("invalid cap!"),
                new("dup-cap"),
                new("DUP-CAP")
            },
            Actions: new ActionDescriptor[]
            {
                null!,
                new(""),
                new("invalid action!"),
                new(
                    "dup-action",
                    Parameters: new ParameterDescriptor[]
                    {
                        null!,
                        new("", PublicTypeDescriptor.FromClrType(typeof(string))),
                        new("invalid param!", PublicTypeDescriptor.FromClrType(typeof(string))),
                        new("dup-param", PublicTypeDescriptor.FromClrType(typeof(string))),
                        new("DUP-PARAM", null!),
                        new("unsupported-type-param", new PublicTypeDescriptor("unknown-primitive"))
                    },
                    Output: new OutputDescriptor("", null!)),
                new(
                    "DUP-ACTION",
                    Output: new OutputDescriptor("invalid output!", new PublicTypeDescriptor("unknown-output-type")))
            },
            Properties: new PropertyDescriptor[]
            {
                null!,
                new("", PublicTypeDescriptor.FromClrType(typeof(string))),
                new("invalid prop!", PublicTypeDescriptor.FromClrType(typeof(string))),
                new("dup-prop", null!),
                new("DUP-PROP", new PublicTypeDescriptor("unknown-prop-type"))
            });

        var fullResult = ServiceContractValidator.Validate(capDescriptor);
        Assert.False(fullResult.IsValid);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingCapabilityId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.InvalidCapabilityId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.DuplicateCapabilityId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingActionId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.InvalidActionId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.DuplicateActionId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingParameterName);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.InvalidParameterName);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.DuplicateParameterName);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingOutputId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.InvalidOutputId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingPropertyId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.InvalidPropertyId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.DuplicatePropertyId);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.MissingTypeIdentifier);
        Assert.Contains(fullResult.Errors, e => e.Code == ServiceContractDiagnosticCodes.UnsupportedTypeIdentifier);
    }

    [Fact]
    public void ServiceMetadataExtractor_CoversDefaultNamesOptionalAttributesAndPropertyAccessors()
    {
        Assert.Throws<ArgumentNullException>(() => ServiceMetadataExtractor.ExtractFromType(null!));
        Assert.Null(ServiceMetadataExtractor.ExtractFromType(typeof(UnmarkedClass)));

        var descriptor = ServiceMetadataExtractor.ExtractFromType(typeof(DefaultNamedAnnotatedService));
        Assert.NotNull(descriptor);
        Assert.Equal("default-named-annotated-service", descriptor!.Id);
        Assert.Equal("DefaultNamedAnnotatedService", descriptor.DisplayName);
        Assert.Contains(descriptor.Capabilities!, c => c.Id == "cap-one");
        Assert.Contains(descriptor.Capabilities!, c => c.Id == "cap-two");

        var voidAction = Assert.Single(descriptor.Actions!, a => a.Id == "do-work");
        Assert.Null(voidAction.Output);
        Assert.Single(voidAction.Parameters!);
        Assert.Equal("first-input", voidAction.Parameters![0].Name);
        Assert.False(voidAction.Parameters[0].IsRequired);
        Assert.Equal("hello", voidAction.Parameters[0].DefaultValue);

        var asyncAction = Assert.Single(descriptor.Actions!, a => a.Id == "custom-async");
        Assert.NotNull(asyncAction.Output);
        Assert.Equal("custom-out", asyncAction.Output!.Id);
        Assert.Equal("Custom Out", asyncAction.Output.DisplayName);

        var defaultOutAction = Assert.Single(descriptor.Actions!, a => a.Id == "compute-number");
        Assert.NotNull(defaultOutAction.Output);
        Assert.Equal("result", defaultOutAction.Output!.Id);
        Assert.Equal("Result", defaultOutAction.Output.DisplayName);

        var readWriteProp = Assert.Single(descriptor.Properties!, p => p.Id == "read-write-prop");
        Assert.False(readWriteProp.IsReadOnly);

        var readOnlyProp = Assert.Single(descriptor.Properties!, p => p.Id == "custom-read-only");
        Assert.True(readOnlyProp.IsReadOnly);
        Assert.Equal("Custom Read Only", readOnlyProp.DisplayName);

        var privateSetterProp = Assert.Single(descriptor.Properties!, p => p.Id == "private-setter-prop");
        Assert.True(privateSetterProp.IsReadOnly);
    }

    private sealed class UnmarkedClass
    {
    }

    [AutoSharpService(Capabilities = new[] { "cap-one", "cap-two", "" })]
    [AutoSharpCapability("cap-one", DisplayName = "Cap One", Description = "Desc", IsRequired = true)]
    private sealed class DefaultNamedAnnotatedService : IAutoSharpService
    {
        [AutoSharpProperty]
        public string ReadWriteProp { get; set; } = string.Empty;

        [AutoSharpProperty("custom-read-only", DisplayName = "Custom Read Only", Description = "RO", IsRequired = true, DefaultValue = "x")]
        public string ReadOnlyProp => "x";

        [AutoSharpProperty]
        public int PrivateSetterProp { get; private set; }

        public string UnmarkedProp { get; set; } = string.Empty;

        [AutoSharpAction]
        public Task DoWork(
            IServiceExecutionContext context,
            CancellationToken cancellationToken,
            string firstInput = "hello") => Task.CompletedTask;

        [AutoSharpAction("custom-async", DisplayName = "Custom Async", Description = "Desc", RequiredCapabilities = new[] { "cap-one" })]
        [return: AutoSharpOutput("custom-out", DisplayName = "Custom Out", Description = "Out Desc")]
        public Task<int> ExecuteAsync(
            [AutoSharpParameter("explicit-param", DisplayName = "Explicit Param", Description = "Desc", IsRequired = false, DefaultValue = 5)] int value) =>
            Task.FromResult(value);

        [AutoSharpAction]
        [AutoSharpOutput]
        public int ComputeNumber([AutoSharpParameter] int count) => count;

        public void UnmarkedHelper()
        {
        }
    }
}

