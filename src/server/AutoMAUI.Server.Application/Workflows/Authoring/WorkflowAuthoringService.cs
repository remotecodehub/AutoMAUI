using System.Text.Json;
using AutoMAUI.Server.Application.Common;
using AutoMAUI.Server.Application.Inference;
using AutoMAUI.Server.Application.Manifests;
using AutoMAUI.Server.Application.Manifests.Contracts;
using AutoMAUI.Server.Application.Manifests.Ports;
using AutoMAUI.Server.Application.Workflows.Activities;
using AutoMAUI.Server.Application.Workflows.Contracts;
using AutoMAUI.Server.Domain.Manifests;
using AutoMAUI.Server.Domain.Workflows;

namespace AutoMAUI.Server.Application.Workflows.Authoring;

/// <summary>
/// Coordinates manual workflow authoring, live authoring catalog assembly, LLM-assisted natural-language
/// workflow proposals, independent server validation, and explicit caller approval before persistence.
/// </summary>
/// <param name="workflowService">The canonical workflow CRUD and revision persistence service.</param>
/// <param name="activityCatalog">The built-in Elsa activity catalog.</param>
/// <param name="manifestRepository">The custom action manifest registry repository.</param>
/// <param name="ownerContext">The current ownership/tenant scope context.</param>
/// <param name="manifestActionValidator">The unified built-in and custom-manifest step validator.</param>
/// <param name="inferenceService">The optional inference facade used only for LLM-assisted proposals.</param>
/// <param name="timeProvider">The time provider supplying UTC timestamps.</param>
public sealed class WorkflowAuthoringService(
    IWorkflowService workflowService,
    IActivityCatalog activityCatalog,
    IManifestRegistryRepository manifestRepository,
    IManifestOwnerContext ownerContext,
    IManifestActionWorkflowValidator manifestActionValidator,
    IInferenceService inferenceService,
    TimeProvider timeProvider) : IWorkflowAuthoringService
{
    /// <summary>
    /// Maximum allowed character length for a natural-language proposal prompt.
    /// </summary>
    public const int MaxUserPromptLength = 4000;

    /// <summary>
    /// Default maximum number of steps requested in an LLM proposal.
    /// </summary>
    public const int DefaultMaxProposalSteps = 10;

    /// <summary>
    /// Hard upper bound on steps requested in a single LLM proposal.
    /// </summary>
    public const int MaxAllowedProposalSteps = 25;

    /// <summary>
    /// Strict JSON parser options for untrusted LLM responses.
    /// </summary>
    private static readonly JsonDocumentOptions StrictProposalJsonOptions = new()
    {
        MaxDepth = 24,
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow
    };

    /// <summary>
    /// Permitted top-level JSON properties in an LLM-generated proposal object.
    /// </summary>
    private static readonly HashSet<string> AllowedProposalRootProperties = new(StringComparer.Ordinal)
    {
        "name",
        "description",
        "rationale",
        "steps"
    };

    /// <summary>
    /// Permitted properties in each step object of an LLM-generated proposal.
    /// </summary>
    private static readonly HashSet<string> AllowedProposalStepProperties = new(StringComparer.Ordinal)
    {
        "id",
        "activityType",
        "name",
        "manifestId",
        "manifestVersion",
        "parameters"
    };

    /// <summary>
    /// Capabilities strictly excluded from the authoring catalog.
    /// </summary>
    private static readonly HashSet<string> ProhibitedCapabilities = new(StringComparer.OrdinalIgnoreCase)
    {
        "arbitrary-code-execution",
        "unrestricted-shell",
        "unrestricted-filesystem",
        "unrestricted-network",
        "direct-database-access"
    };

    /// <summary>
    /// Builds the live authoring catalog from supported built-in Elsa activities and registered, active,
    /// non-deprecated custom action manifests in the current ownership scope.
    /// </summary>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The live <see cref="WorkflowAuthoringCatalog"/>.</returns>
    public async Task<WorkflowAuthoringCatalog> GetAuthoringCatalogAsync(CancellationToken cancellationToken = default)
    {
        var ownerScope = CustomActionManifestRegistration.NormalizeOwnerScope(ownerContext.GetCurrentOwnerScope());

        var builtIn = activityCatalog.GetAll()
            .Where(static entry => entry.SupportStatus == ActivitySupportStatus.Executable)
            .OrderBy(static entry => entry.ActivityType, StringComparer.Ordinal)
            .Select(MapBuiltInEntry)
            .ToArray();

        var activeManifests = await manifestRepository.ListAsync(
            new ListManifestsQuery(
                Page: 1,
                PageSize: 100,
                Status: ManifestLifecycleStatus.Active,
                IncludeRemoved: false),
            ownerScope,
            cancellationToken);

        var customActions = new List<WorkflowAuthoringActionMetadata>();
        foreach (var registration in activeManifests.Items)
        {
            var latest = registration.LatestVersion;
            if (latest.Deprecation?.IsDeprecated == true)
            {
                continue;
            }

            foreach (var action in latest.Actions)
            {
                if (action.Deprecation?.IsDeprecated == true)
                {
                    continue;
                }

                if (action.Capabilities.Any(cap => ProhibitedCapabilities.Contains(cap)))
                {
                    continue;
                }

                customActions.Add(new WorkflowAuthoringActionMetadata(
                    ActivityType: action.Id,
                    DisplayName: action.DisplayName,
                    Description: action.Description,
                    Source: "CustomManifest",
                    ManifestId: registration.ManifestId,
                    ManifestVersion: latest.Version,
                    IntegrationFamily: action.IntegrationFamily,
                    ExecutionTarget: action.ExecutionTarget,
                    IsExecutableOnServer: false,
                    Inputs: action.Inputs
                        .Select(static p => new WorkflowAuthoringParameterMetadata(
                            p.Name,
                            p.Type,
                            p.Required,
                            p.Description,
                            p.DefaultValueJson,
                            p.AllowedValuesJson,
                            p.Sensitive,
                            p.NumericConstraints is null ? null : new WorkflowAuthoringNumericConstraints(p.NumericConstraints.Minimum, p.NumericConstraints.Maximum, p.NumericConstraints.ExclusiveMinimum, p.NumericConstraints.ExclusiveMaximum, p.NumericConstraints.MultipleOf),
                            p.StringConstraints is null ? null : new WorkflowAuthoringStringConstraints(p.StringConstraints.MinLength, p.StringConstraints.MaxLength, p.StringConstraints.Format, p.StringConstraints.Prefix, p.StringConstraints.Suffix, p.StringConstraints.Regex)))
                        .ToArray(),
                    Outputs: action.Outputs
                        .Select(static o => new WorkflowAuthoringOutputMetadata(o.Name, o.Type, o.Description, o.Nullable))
                        .ToArray(),
                    Capabilities: action.Capabilities,
                    Category: action.Category,
                    IsDeprecated: action.Deprecation?.IsDeprecated ?? false,
                    Package: new WorkflowAuthoringPackageMetadata(latest.Package.PackageId, latest.Package.Version, latest.Package.DistributionType, latest.Package.Runtime, latest.Package.ExecutionTarget, latest.Package.SupportedPlatforms,
                        latest.Dependencies.Select(static d => new WorkflowAuthoringDependencyMetadata(d.Id, d.VersionRange, d.Required)).ToArray(), latest.Package.Sha256),
                    MinimumServerVersion: latest.Compatibility.MinServerVersion,
                    MaximumServerVersion: latest.Compatibility.MaxServerVersion,
                    RequiredServerApiVersion: latest.Compatibility.RequiredServerApiVersion,
                    CompatiblePlatforms: latest.Compatibility.SupportedPlatforms));
            }
        }

        return new WorkflowAuthoringCatalog(
            timeProvider.GetUtcNow(),
            ownerScope,
            builtIn,
            customActions
                .OrderBy(static a => a.ActivityType, StringComparer.Ordinal)
                .ToArray());
    }

    /// <summary>
    /// Validates a candidate workflow definition against both domain invariants and the unified
    /// built-in/custom-manifest step validator without persisting any changes.
    /// </summary>
    /// <param name="command">The candidate workflow definition.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>The combined <see cref="WorkflowValidationResult"/>.</returns>
    public async Task<WorkflowValidationResult> ValidateDefinitionAsync(
        ValidateWorkflowCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var steps = MapSteps(command.Steps);
        var errors = new List<WorkflowValidationError>();

        var domainResult = WorkflowDomainValidator.ValidateDefinition(command.Name, command.Description, steps);
        if (!domainResult.IsValid)
        {
            errors.AddRange(domainResult.Errors);
        }

        var nonNullSteps = steps.Where(static s => s is not null).ToArray();
        if (nonNullSteps.Length > 0 && nonNullSteps.Length == steps.Count)
        {
            var actionResult = await manifestActionValidator.ValidateStepsAsync(
                nonNullSteps,
                requireExecutionReadiness: false,
                cancellationToken);
            if (!actionResult.IsValid)
            {
                errors.AddRange(actionResult.Errors);
            }
        }

        return errors.Count == 0
            ? WorkflowValidationResult.Valid()
            : WorkflowValidationResult.Invalid(errors);
    }

    /// <summary>
    /// Validates a manually authored workflow definition through the unified validation pipeline and persists it as revision 1.
    /// </summary>
    /// <param name="command">The workflow creation command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the created workflow or validation/conflict diagnostics.</returns>
    public async Task<ApplicationResult<WorkflowDefinition>> CreateManualAsync(
        CreateWorkflowCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var validation = await ValidateDefinitionAsync(
            new ValidateWorkflowCommand(command.Name, command.Description, command.Steps),
            cancellationToken);

        if (!validation.IsValid)
        {
            return ApplicationResult<WorkflowDefinition>.ValidationFailed(
                "Workflow definition failed authoring validation.",
                validation.Errors);
        }

        return await workflowService.CreateAsync(command, cancellationToken);
    }

    /// <summary>
    /// Validates a manually authored workflow update through the unified validation pipeline and persists a new immutable revision.
    /// </summary>
    /// <param name="command">The workflow update command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the updated workflow or validation/conflict/not-found diagnostics.</returns>
    public async Task<ApplicationResult<WorkflowDefinition>> UpdateManualAsync(
        UpdateWorkflowCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var validation = await ValidateDefinitionAsync(
            new ValidateWorkflowCommand(command.Name, command.Description, command.Steps),
            cancellationToken);

        if (!validation.IsValid)
        {
            return ApplicationResult<WorkflowDefinition>.ValidationFailed(
                "Workflow update failed authoring validation.",
                validation.Errors);
        }

        return await workflowService.UpdateAsync(command, cancellationToken);
    }

    /// <summary>
    /// Generates a structured, independently validated workflow proposal draft from natural language.
    /// Never persists or executes the proposed workflow.
    /// </summary>
    /// <param name="command">The natural-language proposal generation command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>A <see cref="GenerateWorkflowProposalOutcome"/> containing the draft or safe failure diagnostics.</returns>
    public async Task<GenerateWorkflowProposalOutcome> GenerateProposalAsync(
        GenerateWorkflowProposalCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var requestErrors = ValidateProposalRequest(command);
        if (requestErrors.Count > 0)
        {
            return GenerateWorkflowProposalOutcome.RequestInvalid(
                "Workflow proposal request is invalid.",
                requestErrors);
        }

        var maxSteps = command.MaxSteps ?? DefaultMaxProposalSteps;
        var catalog = await GetAuthoringCatalogAsync(cancellationToken);

        var systemPrompt = WorkflowProposalPromptBuilder.BuildSystemPrompt(
            catalog,
            maxSteps,
            command.PreferredWorkflowName);
        var userPrompt = WorkflowProposalPromptBuilder.BuildUserPrompt(command.Prompt);

        var inferenceRequest = new StructuredGenerationRequest(
            SystemPrompt: systemPrompt,
            UserPrompt: userPrompt,
            SchemaName: "automaui_workflow_proposal_v1",
            RequiredJsonProperties: ["name", "steps"]);

        var generation = await inferenceService.GenerateStructuredAsync(inferenceRequest, cancellationToken);
        if (!generation.IsSuccess || string.IsNullOrWhiteSpace(generation.RawJson))
        {
            return GenerateWorkflowProposalOutcome.InferenceFailed(
                generation.ErrorKind ?? InferenceErrorKind.ProviderFailure,
                generation.SafeErrorMessage ?? "Inference provider could not generate a workflow proposal.");
        }

        var parseOutcome = ParseUntrustedProposalJson(generation.RawJson, maxSteps);
        if (parseOutcome.FatalError is not null)
        {
            return GenerateWorkflowProposalOutcome.InferenceFailed(
                InferenceErrorKind.InvalidResponse,
                parseOutcome.FatalError,
                parseOutcome.SchemaErrors);
        }

        var validationErrors = new List<WorkflowValidationError>(parseOutcome.SchemaErrors);
        var unifiedValidation = await ValidateDefinitionAsync(
            new ValidateWorkflowCommand(parseOutcome.Name, parseOutcome.Description, parseOutcome.Steps),
            cancellationToken);

        if (!unifiedValidation.IsValid)
        {
            validationErrors.AddRange(unifiedValidation.Errors);
        }

        var referencedManifests = ResolveReferencedManifests(parseOutcome.Steps, catalog);

        var finalValidation = validationErrors.Count == 0
            ? WorkflowValidationResult.Valid()
            : WorkflowValidationResult.Invalid(validationErrors);

        var draft = new WorkflowProposalDraft(
            ProposalId: Guid.NewGuid(),
            GeneratedAtUtc: timeProvider.GetUtcNow(),
            ModelId: generation.ModelId,
            Name: parseOutcome.Name,
            Description: parseOutcome.Description,
            Rationale: parseOutcome.Rationale,
            Steps: parseOutcome.Steps,
            ReferencedManifests: referencedManifests,
            Validation: finalValidation,
            RequiresExplicitApproval: true,
            IsPersisted: false,
            IsExecuted: false);

        return GenerateWorkflowProposalOutcome.Generated(draft);
    }

    /// <summary>
    /// Re-validates a draft proposal against the current activity catalog and manifest registry,
    /// and persists it through <see cref="IWorkflowService"/> only when explicitly approved.
    /// </summary>
    /// <param name="command">The explicit proposal approval command.</param>
    /// <param name="cancellationToken">A token that cancels the operation.</param>
    /// <returns>An <see cref="ApplicationResult{T}"/> containing the persisted workflow or failure diagnostics.</returns>
    public async Task<ApplicationResult<WorkflowDefinition>> ApproveProposalAsync(
        ApproveWorkflowProposalCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!command.Approved)
        {
            return ApplicationResult<WorkflowDefinition>.ValidationFailed(
                "Explicit caller approval is required before persisting a workflow proposal.",
                [
                    new WorkflowValidationError(
                        "proposal.approval.required",
                        "approved",
                        "Set 'approved' to true to explicitly approve persisting this workflow proposal.")
                ]);
        }

        var validation = await ValidateDefinitionAsync(
            new ValidateWorkflowCommand(command.Name, command.Description, command.Steps),
            cancellationToken);

        if (!validation.IsValid)
        {
            return ApplicationResult<WorkflowDefinition>.ValidationFailed(
                "Workflow proposal failed re-validation against current server contracts and manifest registry.",
                validation.Errors);
        }

        if (command.TargetWorkflowId.HasValue)
        {
            return await workflowService.UpdateAsync(
                new UpdateWorkflowCommand(
                    command.TargetWorkflowId.Value,
                    command.Name,
                    command.Description,
                    command.TargetStatus,
                    command.Steps,
                    command.ExpectedRevisionNumber),
                cancellationToken);
        }

        return await workflowService.CreateAsync(
            new CreateWorkflowCommand(command.Name, command.Description, command.Steps),
            cancellationToken);
    }

    /// <summary>
    /// Validates caller-supplied proposal generation request bounds before invoking inference.
    /// </summary>
    /// <param name="command">The generation command.</param>
    /// <returns>Any request validation errors.</returns>
    private static List<WorkflowValidationError> ValidateProposalRequest(GenerateWorkflowProposalCommand command)
    {
        var errors = new List<WorkflowValidationError>();

        if (string.IsNullOrWhiteSpace(command.Prompt))
        {
            errors.Add(new WorkflowValidationError(
                "proposal.prompt.required",
                "prompt",
                "Natural-language workflow prompt is required."));
        }
        else if (command.Prompt.Trim().Length > MaxUserPromptLength)
        {
            errors.Add(new WorkflowValidationError(
                "proposal.prompt.too_long",
                "prompt",
                $"Natural-language prompt must not exceed {MaxUserPromptLength} characters."));
        }

        if (command.PreferredWorkflowName is not null &&
            command.PreferredWorkflowName.Trim().Length > WorkflowDomainValidator.MaxNameLength)
        {
            errors.Add(new WorkflowValidationError(
                "proposal.name.too_long",
                "preferredWorkflowName",
                $"Preferred workflow name must not exceed {WorkflowDomainValidator.MaxNameLength} characters."));
        }

        if (command.MaxSteps.HasValue &&
            (command.MaxSteps.Value < 1 || command.MaxSteps.Value > MaxAllowedProposalSteps))
        {
            errors.Add(new WorkflowValidationError(
                "proposal.max_steps.invalid",
                "maxSteps",
                $"maxSteps must be between 1 and {MaxAllowedProposalSteps}."));
        }

        return errors;
    }

    /// <summary>
    /// Parses untrusted LLM JSON output strictly, rejecting schema violations and unexpected injection properties.
    /// </summary>
    /// <param name="rawJson">The raw JSON string returned by the inference provider.</param>
    /// <param name="maxSteps">The maximum allowed steps for this proposal.</param>
    /// <returns>The parsed proposal fields and any schema diagnostics.</returns>
    private static ParsedProposalPayload ParseUntrustedProposalJson(string rawJson, int maxSteps)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawJson, StrictProposalJsonOptions);
        }
        catch (JsonException)
        {
            return ParsedProposalPayload.Fatal("Model output was not valid JSON.");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ParsedProposalPayload.Fatal("Model output root must be a JSON object.");
            }

            var schemaErrors = new List<WorkflowValidationError>();

            foreach (var prop in root.EnumerateObject())
            {
                if (!AllowedProposalRootProperties.Contains(prop.Name))
                {
                    schemaErrors.Add(new WorkflowValidationError(
                        "proposal.schema.unknown_property",
                        prop.Name,
                        $"Model output included unexpected or prohibited property '{prop.Name}'."));
                }
            }

            if (!root.TryGetProperty("name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String)
            {
                return ParsedProposalPayload.Fatal("Model output must include a string 'name' property.", schemaErrors);
            }

            var name = nameEl.GetString() ?? string.Empty;
            var description = root.TryGetProperty("description", out var descEl) && descEl.ValueKind == JsonValueKind.String
                ? descEl.GetString() ?? string.Empty
                : string.Empty;
            var rationale = root.TryGetProperty("rationale", out var ratEl) && ratEl.ValueKind == JsonValueKind.String
                ? ratEl.GetString()
                : null;

            if (!root.TryGetProperty("steps", out var stepsEl) || stepsEl.ValueKind != JsonValueKind.Array)
            {
                return ParsedProposalPayload.Fatal("Model output must include a 'steps' array.", schemaErrors);
            }

            var stepCount = stepsEl.GetArrayLength();
            if (stepCount > maxSteps)
            {
                schemaErrors.Add(new WorkflowValidationError(
                    "proposal.steps.too_many",
                    "steps",
                    $"Model proposed {stepCount} steps, exceeding the allowed maximum of {maxSteps}."));
            }

            var steps = new List<WorkflowStepInput>(Math.Min(stepCount, WorkflowDomainValidator.MaxStepCount));
            var index = 0;
            foreach (var stepEl in stepsEl.EnumerateArray())
            {
                var prefix = $"steps[{index}]";
                if (stepEl.ValueKind != JsonValueKind.Object)
                {
                    schemaErrors.Add(new WorkflowValidationError(
                        "proposal.step.invalid_type",
                        prefix,
                        "Each proposed step must be a JSON object."));
                    index++;
                    continue;
                }

                foreach (var stepProp in stepEl.EnumerateObject())
                {
                    if (!AllowedProposalStepProperties.Contains(stepProp.Name))
                    {
                        schemaErrors.Add(new WorkflowValidationError(
                            "proposal.step.unknown_property",
                            $"{prefix}.{stepProp.Name}",
                            $"Proposed step included unexpected or prohibited property '{stepProp.Name}'."));
                    }
                }

                var stepId = stepEl.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                    ? idEl.GetString() ?? string.Empty
                    : string.Empty;
                var activityType = stepEl.TryGetProperty("activityType", out var actEl) && actEl.ValueKind == JsonValueKind.String
                    ? actEl.GetString() ?? string.Empty
                    : string.Empty;
                var stepName = stepEl.TryGetProperty("name", out var sNameEl) && sNameEl.ValueKind == JsonValueKind.String
                    ? sNameEl.GetString() ?? string.Empty
                    : string.Empty;

                var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
                if (stepEl.TryGetProperty("parameters", out var paramsEl))
                {
                    if (paramsEl.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var param in paramsEl.EnumerateObject())
                        {
                            parameters[param.Name] = param.Value.ValueKind == JsonValueKind.String
                                ? param.Value.GetString() ?? string.Empty
                                : param.Value.GetRawText();
                        }
                    }
                    else if (paramsEl.ValueKind != JsonValueKind.Null)
                    {
                        schemaErrors.Add(new WorkflowValidationError(
                            "proposal.step.parameters.invalid_type",
                            $"{prefix}.parameters",
                            "Proposed step 'parameters' must be a JSON object."));
                    }
                }

                if (stepEl.TryGetProperty("manifestId", out var midEl) &&
                    midEl.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(midEl.GetString()))
                {
                    parameters["manifestId"] = midEl.GetString()!.Trim();
                }

                if (stepEl.TryGetProperty("manifestVersion", out var mverEl) &&
                    mverEl.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(mverEl.GetString()))
                {
                    parameters["manifestVersion"] = mverEl.GetString()!.Trim();
                }

                steps.Add(new WorkflowStepInput(stepId, activityType, stepName, parameters));
                index++;
            }

            return new ParsedProposalPayload(name, description, rationale, steps, schemaErrors, FatalError: null);
        }
    }

    /// <summary>
    /// Collects distinct custom manifest references resolved from the proposed steps against the active catalog.
    /// </summary>
    /// <param name="steps">The proposed workflow steps.</param>
    /// <param name="catalog">The live authoring catalog.</param>
    /// <returns>A deduplicated list of manifest references.</returns>
    private static IReadOnlyList<WorkflowProposalManifestReference> ResolveReferencedManifests(
        IReadOnlyList<WorkflowStepInput> steps,
        WorkflowAuthoringCatalog catalog)
    {
        var customByActionId = catalog.CustomActions
            .ToDictionary(static a => a.ActivityType, StringComparer.OrdinalIgnoreCase);

        var references = new List<WorkflowProposalManifestReference>();
        var seen = new HashSet<(string, string)>();

        foreach (var step in steps)
        {
            if (customByActionId.TryGetValue(step.ActivityType, out var actionMeta) &&
                actionMeta.ManifestId is not null &&
                actionMeta.ManifestVersion is not null)
            {
                var version = step.Parameters is not null &&
                              step.Parameters.TryGetValue("manifestVersion", out var explicitVersion) &&
                              !string.IsNullOrWhiteSpace(explicitVersion)
                    ? explicitVersion.Trim()
                    : actionMeta.ManifestVersion;

                var key = (actionMeta.ManifestId, version);
                if (seen.Add(key))
                {
                    references.Add(new WorkflowProposalManifestReference(actionMeta.ManifestId, version));
                }
            }
            else if (step.Parameters is not null &&
                     step.Parameters.TryGetValue("manifestId", out var explicitManifestId) &&
                     !string.IsNullOrWhiteSpace(explicitManifestId))
            {
                var version = step.Parameters.TryGetValue("manifestVersion", out var explicitVer) &&
                              !string.IsNullOrWhiteSpace(explicitVer)
                    ? explicitVer.Trim()
                    : "unspecified";
                var key = (explicitManifestId.Trim(), version);
                if (seen.Add(key))
                {
                    references.Add(new WorkflowProposalManifestReference(explicitManifestId.Trim(), version));
                }
            }
        }

        return references;
    }

    /// <summary>
    /// Maps a built-in <see cref="ActivityCatalogEntry"/> into a <see cref="WorkflowAuthoringActionMetadata"/> descriptor.
    /// </summary>
    /// <param name="entry">The built-in activity catalog entry.</param>
    /// <returns>The authoring action metadata.</returns>
    private static WorkflowAuthoringActionMetadata MapBuiltInEntry(ActivityCatalogEntry entry)
    {
        var requiredSet = new HashSet<string>(entry.RequiredParameters, StringComparer.Ordinal);
        var inputs = entry.AllowedParameters
            .Select(paramName => new WorkflowAuthoringParameterMetadata(
                Name: paramName,
                Type: "string",
                Required: requiredSet.Contains(paramName),
                Description: $"Parameter '{paramName}' for built-in Elsa activity '{entry.ActivityType}'.",
                DefaultValueJson: null,
                AllowedValuesJson: [],
                Sensitive: false))
            .ToArray();

        return new WorkflowAuthoringActionMetadata(
            ActivityType: entry.ActivityType,
            DisplayName: entry.DisplayName,
            Description: $"Built-in Elsa activity '{entry.DisplayName}'.",
            Source: "BuiltIn",
            ManifestId: null,
            ManifestVersion: null,
            IntegrationFamily: string.Equals(entry.ActivityType, "http.request", StringComparison.OrdinalIgnoreCase) ? "http-rest" : null,
            ExecutionTarget: "server-hosted",
            IsExecutableOnServer: entry.SupportStatus == ActivitySupportStatus.Executable,
            Inputs: inputs,
            Outputs: [],
            Capabilities: []);
    }

    /// <summary>
    /// Maps application step inputs into immutable domain <see cref="WorkflowStep"/> objects.
    /// </summary>
    /// <param name="inputs">The step inputs.</param>
    /// <returns>A read-only list of domain steps.</returns>
    private static IReadOnlyList<WorkflowStep> MapSteps(IReadOnlyList<WorkflowStepInput>? inputs)
    {
        if (inputs is null)
        {
            return [];
        }

        var mapped = new List<WorkflowStep>(inputs.Count);
        foreach (var input in inputs)
        {
            if (input is null)
            {
                mapped.Add(null!);
                continue;
            }

            mapped.Add(new WorkflowStep(input.Id, input.ActivityType, input.Name, input.Parameters));
        }

        return mapped;
    }

    /// <summary>
    /// Internal carrier for parsed untrusted LLM proposal JSON.
    /// </summary>
    private sealed record ParsedProposalPayload(
        string Name,
        string Description,
        string? Rationale,
        IReadOnlyList<WorkflowStepInput> Steps,
        IReadOnlyList<WorkflowValidationError> SchemaErrors,
        string? FatalError)
    {
        /// <summary>
        /// Creates a fatal parse failure payload.
        /// </summary>
        /// <param name="error">The safe fatal error message.</param>
        /// <param name="schemaErrors">Optional schema errors collected before aborting.</param>
        /// <returns>A fatal <see cref="ParsedProposalPayload"/>.</returns>
        public static ParsedProposalPayload Fatal(string error, IReadOnlyList<WorkflowValidationError>? schemaErrors = null)
        {
            return new ParsedProposalPayload(string.Empty, string.Empty, null, [], schemaErrors ?? [], error);
        }
    }
}
