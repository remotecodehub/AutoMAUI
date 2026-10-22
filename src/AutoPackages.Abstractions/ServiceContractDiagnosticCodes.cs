namespace AutoPackages.Abstractions;

/// <summary>
/// Stable diagnostic error and warning codes for service contract metadata validation.
/// </summary>
public static class ServiceContractDiagnosticCodes
{
    /// <summary>
    /// Service identifier is missing, null, or empty.
    /// </summary>
    public const string MissingServiceId = "SVC001";

    /// <summary>
    /// Service identifier has an invalid format.
    /// </summary>
    public const string InvalidServiceId = "SVC002";

    /// <summary>
    /// Contract version is missing, null, or empty.
    /// </summary>
    public const string MissingContractVersion = "SVC003";

    /// <summary>
    /// Contract version is not supported by the runtime or SDK.
    /// </summary>
    public const string UnsupportedContractVersion = "SVC004";

    /// <summary>
    /// Capability identifier is missing, null, or empty.
    /// </summary>
    public const string MissingCapabilityId = "SVC005";

    /// <summary>
    /// Capability identifier has an invalid format.
    /// </summary>
    public const string InvalidCapabilityId = "SVC006";

    /// <summary>
    /// Duplicate capability identifier declared on service.
    /// </summary>
    public const string DuplicateCapabilityId = "SVC007";

    /// <summary>
    /// Action identifier is missing, null, or empty.
    /// </summary>
    public const string MissingActionId = "SVC010";

    /// <summary>
    /// Action identifier has an invalid format.
    /// </summary>
    public const string InvalidActionId = "SVC011";

    /// <summary>
    /// Duplicate action identifier in service.
    /// </summary>
    public const string DuplicateActionId = "SVC012";

    /// <summary>
    /// Parameter name is missing, null, or empty.
    /// </summary>
    public const string MissingParameterName = "SVC020";

    /// <summary>
    /// Parameter name has an invalid format.
    /// </summary>
    public const string InvalidParameterName = "SVC021";

    /// <summary>
    /// Duplicate parameter name within an action.
    /// </summary>
    public const string DuplicateParameterName = "SVC022";

    /// <summary>
    /// Action output identifier is missing, null, or empty.
    /// </summary>
    public const string MissingOutputId = "SVC030";

    /// <summary>
    /// Action output identifier has an invalid format.
    /// </summary>
    public const string InvalidOutputId = "SVC031";

    /// <summary>
    /// Property identifier is missing, null, or empty.
    /// </summary>
    public const string MissingPropertyId = "SVC040";

    /// <summary>
    /// Property identifier has an invalid format.
    /// </summary>
    public const string InvalidPropertyId = "SVC041";

    /// <summary>
    /// Duplicate property identifier in service.
    /// </summary>
    public const string DuplicatePropertyId = "SVC042";

    /// <summary>
    /// Public type identifier is missing, null, or empty.
    /// </summary>
    public const string MissingTypeIdentifier = "SVC050";

    /// <summary>
    /// Public type identifier is not recognized by the service contract.
    /// </summary>
    public const string UnsupportedTypeIdentifier = "SVC051";
}

