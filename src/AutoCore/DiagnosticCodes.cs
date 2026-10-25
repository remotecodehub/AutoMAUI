namespace AutoCore;

/// <summary>
/// Stable diagnostic error and warning codes for automation package operations.
/// </summary>
public static class DiagnosticCodes
{
    // Archive structure
    public const string ArchiveNotFound = "PKG001";
    public const string ArchiveUnreadable = "PKG002";
    public const string ArchiveEmpty = "PKG003";

    // Manifest structure and format versioning
    public const string MissingIndexJson = "PKG010";
    public const string InvalidIndexJson = "PKG011";
    public const string InvalidIndexJsonShape = "PKG012";
    public const string MissingFormatVersion = "PKG013";
    public const string UnsupportedFormatVersion = "PKG014";
    public const string UnsupportedFutureFormatVersion = UnsupportedFormatVersion;
    public const string InvalidFormatVersion = "PKG015";
    public const string UnsupportedOlderFormatVersion = "PKG016";
    public const string UnsupportedIntermediateFormatVersion = "PKG017";
    public const string InvalidFormatVersionConfiguration = "PKG018";

    // Manifest identity and metadata
    public const string MissingPackageIdentity = "PKG050";
    public const string InvalidPackageIdentity = "PKG051";
    public const string MissingPackageVersion = "PKG052";
    public const string InvalidPackageVersion = "PKG053";

    // Entrypoint declarations
    public const string MissingEntrypoint = "PKG055";
    public const string InvalidEntrypoint = "PKG056";
    public const string UnsupportedEntrypointKind = "PKG057";
    public const string InvalidEntrypointPath = "PKG058";
    public const string EntrypointNotFound = "PKG059";

    // Dependencies
    public const string InvalidDependency = "PKG060";
    public const string InvalidDependencyVersion = "PKG061";
    public const string DuplicateDependency = "PKG062";
    public const string ConflictingDependency = "PKG063";
    public const string InvalidDependencySource = "PKG064";
    public const string SdkReferencedAsServiceDependency = "PKG065";

    // Execution settings
    public const string InvalidExecutionSettings = "PKG070";

    // Variables and environment
    public const string InvalidVariableDeclaration = "PKG072";
    public const string DuplicateVariableDeclaration = "PKG073";
    public const string InvalidEnvironmentDeclaration = "PKG074";
    public const string DuplicateEnvironmentDeclaration = "PKG075";

    // Secrets (Issue #2 & Issue #5)
    public const string InvalidSecretDeclaration = "PKG080";
    public const string DuplicateSecretDeclaration = "PKG081";
    public const string SecretValueNotAllowed = "PKG082";
    public const string SecretNotFound = "SEC001";
    public const string SecretProviderUnavailable = "SEC002";
    public const string SecretAuthenticationFailed = "SEC003";
    public const string InvalidSecretReference = "SEC004";
    public const string SecretProviderConfigurationInvalid = "SEC005";
    public const string SecretResolutionFailed = "SEC006";
    public const string SecretProviderNotFound = "SEC007";
    public const string RequiredSecretMissing = "SEC008";

    // Assets
    public const string InvalidAssetDeclaration = "PKG085";
    public const string InvalidAssetPath = "PKG086";
    public const string DuplicateAssetDeclaration = "PKG087";
    public const string AssetNotFound = "PKG088";

    // Path safety and normalization
    public const string UnsafePathAbsolute = "PKG020";
    public const string UnsafePathTraversal = "PKG021";
    public const string UnsafePathDriveQualified = "PKG022";
    public const string UnsafePathUnc = "PKG023";
    public const string UnsafePathInvalidSegment = "PKG024";
    public const string DuplicateEntryPath = "PKG025";
    public const string FileDirectoryConflict = "PKG026";

    // Resource safety limits
    public const string MaxEntryCountExceeded = "PKG030";
    public const string MaxTotalUncompressedSizeExceeded = "PKG031";
    public const string MaxSingleFileSizeExceeded = "PKG032";
    public const string MaxDecompressionRatioExceeded = "PKG033";

    // Extraction safety
    public const string ExtractionDestinationEscaped = "PKG040";
    public const string ExtractionConflict = "PKG041";
    public const string ExtractionFailed = "PKG042";

    // Graph document and node diagnostics (Issue #9)
    public const string InvalidGraphJson = "GRP001";
    public const string EmptyGraphDocument = "GRP002";
    public const string InvalidGraphDocumentShape = "GRP003";
    public const string MissingGraphFormatVersion = "GRP004";
    public const string UnsupportedGraphFormatVersion = "GRP005";
    public const string InvalidGraphFormatVersion = "GRP006";
    public const string MissingGraphIdentity = "GRP007";
    public const string InvalidGraphIdentity = "GRP008";
    public const string MissingGraphNodes = "GRP009";
    public const string MissingGraphNodeIdentity = "GRP010";
    public const string InvalidGraphNodeIdentity = "GRP011";
    public const string DuplicateGraphNodeIdentity = "GRP012";
    public const string MissingGraphNodeKind = "GRP013";
    public const string InvalidGraphNodeKind = "GRP014";
    public const string MissingRequiredGraphNodeProperty = "GRP015";
    public const string SelfReferencingGraphNode = "GRP016";
    public const string InvalidGraphEntrypoint = "GRP017";
    public const string MissingEdgeSource = "GRP020";
    public const string MissingEdgeTarget = "GRP021";
    public const string EdgeSourceNotFound = "GRP022";
    public const string EdgeTargetNotFound = "GRP023";
    public const string InvalidEdgePort = "GRP024";
    public const string DuplicateEdge = "GRP025";
    public const string InconsistentGraphControlFlow = "GRP030";
    public const string GraphNodeReferenceNotFound = "GRP031";
    public const string InvalidGraphServiceReference = "GRP032";

    // Script document and node diagnostics (Issue #3)
    public const string InvalidScriptJson = "SCR001";
    public const string EmptyScriptDocument = "SCR002";
    public const string InvalidScriptDocumentShape = "SCR003";
    public const string MissingScriptFormatVersion = "SCR004";
    public const string UnsupportedScriptFormatVersion = "SCR005";
    public const string InvalidScriptFormatVersion = "SCR006";
    public const string MissingScriptIdentity = "SCR007";
    public const string InvalidScriptIdentity = "SCR008";
    public const string MissingScriptNodes = "SCR009";
    public const string MissingNodeIdentity = "SCR010";
    public const string InvalidNodeIdentity = "SCR011";
    public const string DuplicateNodeIdentity = "SCR012";
    public const string MissingNodeKind = "SCR013";
    public const string InvalidNodeKind = "SCR014";
    public const string NodeReferenceNotFound = "SCR015";
    public const string CircularDependencyDetected = "SCR016";
    public const string InvalidExecutionOrder = "SCR017";
    public const string InconsistentControlFlow = "SCR018";
    public const string InvalidNodeParameter = "SCR019";
    public const string InvalidServiceReference = "SCR020";
    public const string InvalidScriptVariable = "SCR021";
    public const string DuplicateScriptVariable = "SCR022";
    public const string SelfReferencingNode = "SCR023";
    public const string InvalidScriptEntrypoint = "SCR024";
    public const string MissingRequiredNodeProperty = "SCR025";

    // Type system and graph type-checking diagnostics (Issue #10)
    public const string MissingTypeIdentifier = "TYP001";
    public const string InvalidTypeIdentifier = "TYP002";
    public const string UnknownType = "TYP003";
    public const string UnknownPluginType = "TYP004";
    public const string IncompatibleType = "TYP005";
    public const string IncompatibleNullability = "TYP006";
    public const string IncompatibleCollectionType = "TYP007";
    public const string IncompatibleCustomType = "TYP008";
    public const string UnsupportedTypeVersion = "TYP009";
    public const string MissingTypeMetadata = "TYP010";
    public const string InvalidTypeMetadata = "TYP011";
    public const string IncompatibleTypeSchema = "TYP012";
    public const string TypeRemoved = "TYP013";
    public const string TypePropertyRemoved = "TYP014";
    public const string TypePropertyAddedRequired = "TYP015";
    public const string TypePropertyTypeChanged = "TYP016";
    public const string TypePropertyNullabilityChanged = "TYP017";
    public const string InvalidPortTypeBinding = "TYP018";

    // Expression syntax, type-checking, serialization, and evaluation diagnostics (Issue #11)
    public const string EmptyExpression = "EXP001";
    public const string InvalidExpressionToken = "EXP002";
    public const string UnterminatedStringLiteral = "EXP003";
    public const string InvalidExpressionLiteral = "EXP004";
    public const string InvalidExpressionIdentifier = "EXP005";
    public const string UnknownExpressionOperator = "EXP006";
    public const string MissingClosingParenthesis = "EXP007";
    public const string UnexpectedClosingParenthesis = "EXP008";
    public const string IncompleteExpression = "EXP009";
    public const string UnexpectedExpressionToken = "EXP010";
    public const string UnresolvedExpressionReference = "EXP011";
    public const string UnknownVariableReference = "EXP012";
    public const string UnknownNodeReference = "EXP013";
    public const string UnknownOutputReference = "EXP014";
    public const string UnknownPropertyReference = "EXP015";
    public const string InvalidPropertyAccessTarget = "EXP016";
    public const string IncompatibleExpressionOperator = "EXP017";
    public const string IncompatibleExpressionOperands = "EXP018";
    public const string IncompatibleExpressionNullability = "EXP019";
    public const string UnsupportedExpressionConversion = "EXP020";
    public const string ExpressionDivisionByZero = "EXP021";
    public const string InvalidSemanticExpression = "EXP022";
    public const string EvaluationContextValueNotFound = "EXP023";
    public const string EvaluationNullReference = "EXP024";
    public const string EvaluationFailed = "EXP025";
    public const string InvalidSerializedExpression = "EXP026";

    // Variables and configuration diagnostics (Issue #4)
    public const string InvalidVariableIdentifier = "VAR001";
    public const string DuplicateVariableInScope = "VAR002";
    public const string InvalidVariableScope = "VAR003";
    public const string UnsupportedVariableType = "VAR004";
    public const string MissingRequiredVariableValue = "VAR005";
    public const string IncompatibleInitialValue = "VAR006";
    public const string InvalidEnvironmentVariableReference = "VAR007";
    public const string MissingRequiredEnvironmentVariable = "VAR008";
    public const string EnvironmentValueConversionFailed = "VAR009";
    public const string UnresolvedVariableReference = "VAR010";
    public const string InaccessibleVariableScope = "VAR011";
    public const string ReadOnlyVariableAssignment = "VAR012";
    public const string IncompatibleVariableAssignment = "VAR013";
    public const string InvalidInitialExpression = "VAR014";
    public const string CircularVariableInitialization = "VAR015";
    public const string ConflictingVariableDeclaration = "VAR016";
}


