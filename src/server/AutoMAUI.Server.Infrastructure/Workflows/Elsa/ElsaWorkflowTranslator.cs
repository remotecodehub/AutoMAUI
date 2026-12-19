using System.Text.Json;
using AutoMAUI.Server.Application.Workflows.Activities;
using AutoMAUI.Server.Domain.Workflows;
using Elsa.Workflows;
using Elsa.Workflows.Activities;
using Elsa.Workflows.Models;

namespace AutoMAUI.Server.Infrastructure.Workflows.Elsa;

/// <summary>
/// Translates validated immutable AutoMAUI <see cref="WorkflowRevision"/> snapshots into Elsa <see cref="Workflow"/> graphs.
/// </summary>
/// <param name="activityCatalog">The activity catalog enforcing supported activity identifiers and arguments.</param>
/// <param name="activityOverrides">Optional internal factory overrides used by deterministic integration tests.</param>
internal sealed class ElsaWorkflowTranslator(
    IActivityCatalog activityCatalog,
    IReadOnlyDictionary<string, Func<WorkflowStep, IActivity>>? activityOverrides = null)
{
    /// <summary>
    /// Translates a validated immutable <see cref="WorkflowRevision"/> into an executable Elsa <see cref="Workflow"/>.
    /// </summary>
    /// <param name="revision">The immutable workflow revision to translate.</param>
    /// <returns>An Elsa <see cref="Workflow"/> preserving step order and revision correlation.</returns>
    public Workflow Translate(WorkflowRevision revision)
    {
        ArgumentNullException.ThrowIfNull(revision);

        var domainValidation = WorkflowDomainValidator.ValidateDefinition(
            revision.Name,
            revision.Description,
            revision.Steps);
        if (!domainValidation.IsValid)
        {
            throw new WorkflowDomainException(
                "Cannot translate an invalid workflow revision.",
                domainValidation.Errors);
        }

        var catalogValidation = activityCatalog.ValidateStepsForExecution(revision.Steps);
        if (!catalogValidation.IsValid)
        {
            throw new WorkflowDomainException(
                "Workflow revision contains unsupported or invalid activities.",
                catalogValidation.Errors);
        }

        var activities = new List<IActivity>(revision.Steps.Count);
        foreach (var step in revision.Steps)
        {
            activities.Add(TranslateStep(step));
        }

        var identity = new WorkflowIdentity(
            DefinitionId: revision.WorkflowId.ToString(),
            Version: revision.RevisionNumber,
            Id: revision.Id.ToString());

        var metadata = new WorkflowMetadata(
            Name: revision.Name,
            Description: revision.Description);

        var sequence = new Sequence
        {
            Id = $"sequence-rev-{revision.RevisionNumber}",
            Activities = activities
        };

        return new Workflow
        {
            Identity = identity,
            WorkflowMetadata = metadata,
            Root = sequence
        };
    }

    /// <summary>
    /// Translates a single validated declarative <see cref="WorkflowStep"/> into its corresponding Elsa <see cref="IActivity"/>.
    /// </summary>
    /// <param name="step">The declarative workflow step.</param>
    /// <returns>The translated Elsa activity.</returns>
    private IActivity TranslateStep(WorkflowStep step)
    {
        if (activityOverrides is not null &&
            activityOverrides.TryGetValue(step.ActivityType, out var customFactory))
        {
            return customFactory(step);
        }

        return step.ActivityType.ToLowerInvariant() switch
        {
            "core.noop" => new CoreNoopActivity
            {
                Id = step.Id,
                Name = step.Name,
                Label = step.Parameters.GetValueOrDefault("label")
            },
            "core.log" => new CoreLogActivity
            {
                Id = step.Id,
                Name = step.Name,
                StepId = step.Id,
                Message = step.Parameters.GetValueOrDefault("message") ?? string.Empty,
                Level = step.Parameters.GetValueOrDefault("level")
            },
            "http.request" => CreateHttpRequestActivity(step),
            "delay" => new DelayActivity
            {
                Id = step.Id,
                Name = step.Name,
                StepId = step.Id,
                DurationMs = int.Parse(step.Parameters["durationMs"].Trim())
            },
            "data.transform" => new DataTransformActivity
            {
                Id = step.Id,
                Name = step.Name,
                StepId = step.Id,
                Operation = step.Parameters["operation"].Trim(),
                Input = step.Parameters.GetValueOrDefault("input"),
                Left = step.Parameters.GetValueOrDefault("left"),
                Right = step.Parameters.GetValueOrDefault("right"),
                Separator = step.Parameters.GetValueOrDefault("separator"),
                Template = step.Parameters.GetValueOrDefault("template"),
                ValuesJson = step.Parameters.GetValueOrDefault("values"),
                PropertyPath = step.Parameters.GetValueOrDefault("propertyPath"),
                OutputKey = step.Parameters.GetValueOrDefault("outputKey")
            },
            _ => throw new WorkflowDomainException(
                $"Activity type '{step.ActivityType}' cannot be translated to an executable Elsa activity.")
        };
    }

    /// <summary>
    /// Constructs a configured <see cref="HttpRequestActivity"/> from a validated workflow step.
    /// </summary>
    /// <param name="step">The validated <c>http.request</c> workflow step.</param>
    /// <returns>The translated <see cref="HttpRequestActivity"/>.</returns>
    private static HttpRequestActivity CreateHttpRequestActivity(WorkflowStep step)
    {
        IReadOnlyDictionary<string, string> headers = new Dictionary<string, string>(StringComparer.Ordinal);
        if (step.Parameters.TryGetValue("headers", out var headersJson) && !string.IsNullOrWhiteSpace(headersJson))
        {
            headers = JsonSerializer.Deserialize<Dictionary<string, string>>(headersJson)
                ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }

        int? timeoutSeconds = null;
        if (step.Parameters.TryGetValue("timeoutSeconds", out var rawTimeout) && !string.IsNullOrWhiteSpace(rawTimeout))
        {
            timeoutSeconds = int.Parse(rawTimeout.Trim());
        }

        return new HttpRequestActivity
        {
            Id = step.Id,
            Name = step.Name,
            StepId = step.Id,
            Method = step.Parameters["method"].Trim().ToUpperInvariant(),
            Url = step.Parameters["url"].Trim(),
            RequestHeaders = headers,
            RequestBody = step.Parameters.GetValueOrDefault("body"),
            TimeoutSeconds = timeoutSeconds,
            OutputKey = step.Parameters.GetValueOrDefault("outputKey")
        };
    }
}
