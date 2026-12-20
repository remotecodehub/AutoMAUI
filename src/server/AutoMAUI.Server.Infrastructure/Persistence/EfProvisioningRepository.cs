using AutoMAUI.Server.Application.Provisioning.Ports;
using AutoMAUI.Server.Domain.Provisioning;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core SQLite repository for tracking inference compute provisioning operations and instances.
/// </summary>
/// <param name="dbContext">The AutoMAUI database context.</param>
internal sealed class EfProvisioningRepository(AutoMauiDbContext dbContext) : IProvisioningRepository
{
    /// <summary>
    /// Retrieves a provisioning operation by identifier.
    /// </summary>
    public async Task<ProvisioningOperation?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await dbContext.ProvisionedInferenceInstances
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

        return entity is null ? null : MapToDomain(entity);
    }

    /// <summary>
    /// Lists all tracked provisioning operations ordered by most recently updated first.
    /// </summary>
    public async Task<IReadOnlyList<ProvisioningOperation>> ListAllAsync(CancellationToken cancellationToken = default)
    {
        var entities = await dbContext.ProvisionedInferenceInstances
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return entities
            .OrderByDescending(static e => e.UpdatedAtUtc)
            .Select(MapToDomain)
            .ToArray();
    }

    /// <summary>
    /// Lists all active (non-failed, non-terminated) provisioning operations.
    /// </summary>
    public async Task<IReadOnlyList<ProvisioningOperation>> ListActiveAsync(CancellationToken cancellationToken = default)
    {
        var failed = (int)ProvisioningLifecycleState.Failed;
        var terminated = (int)ProvisioningLifecycleState.Terminated;
        var completed = (int)ProvisioningLifecycleState.Completed;

        var entities = await dbContext.ProvisionedInferenceInstances
            .AsNoTracking()
            .Where(e => !e.IsArchived && e.State != failed && e.State != terminated && e.State != completed)
            .ToListAsync(cancellationToken);

        return entities
            .OrderByDescending(static e => e.UpdatedAtUtc)
            .Select(MapToDomain)
            .ToArray();
    }

    /// <summary>
    /// Finds an active operation for the same provider and model filename to prevent duplicate provisioning.
    /// </summary>
    public async Task<ProvisioningOperation?> FindActiveDuplicateAsync(
        ComputeProviderKind provider,
        string modelFilename,
        CancellationToken cancellationToken = default)
    {
        var providerInt = (int)provider;
        var failed = (int)ProvisioningLifecycleState.Failed;
        var terminated = (int)ProvisioningLifecycleState.Terminated;
        var completed = (int)ProvisioningLifecycleState.Completed;

        var entity = await dbContext.ProvisionedInferenceInstances
            .AsNoTracking()
            .FirstOrDefaultAsync(
                e => !e.IsArchived &&
                     e.Provider == providerInt &&
                     e.ModelFilename == modelFilename &&
                     e.State != failed &&
                     e.State != terminated &&
                     e.State != completed,
                cancellationToken);

        return entity is null ? null : MapToDomain(entity);
    }

    /// <summary>
    /// Persists a newly created provisioning operation.
    /// </summary>
    public async Task AddAsync(ProvisioningOperation operation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        dbContext.ProvisionedInferenceInstances.Add(MapToEntity(operation));
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Persists updated state, endpoint, health check, or termination metadata for an existing operation.
    /// </summary>
    public async Task UpdateAsync(ProvisioningOperation operation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var entity = await dbContext.ProvisionedInferenceInstances
            .SingleOrDefaultAsync(e => e.Id == operation.Id, cancellationToken);

        if (entity is null)
        {
            dbContext.ProvisionedInferenceInstances.Add(MapToEntity(operation));
        }
        else
        {
            entity.ProviderResourceId = operation.ProviderResourceId;
            entity.State = (int)operation.State;
            entity.InferenceEndpoint = operation.InferenceEndpoint;
            entity.TunnelEndpoint = operation.TunnelEndpoint;
            entity.NotebookSessionName = operation.NotebookSessionName;
            entity.NotebookExecutionStatus = operation.NotebookExecutionStatus;
            entity.UpdatedAtUtc = operation.UpdatedAtUtc;
            entity.LastHealthCheckAtUtc = operation.LastHealthCheckAtUtc;
            entity.LastErrorCode = operation.LastErrorCode;
            entity.LastErrorMessage = operation.LastErrorMessage;
            entity.TerminatedAtUtc = operation.TerminatedAtUtc;
            entity.IsStaleEndpoint = operation.IsStaleEndpoint;
            entity.NotebookUrl = operation.NotebookUrl;
            entity.ExecutionMode = operation.ExecutionMode;
            entity.DetectedAccelerator = operation.DetectedAccelerator;
            entity.OutputArtifactsSummary = operation.OutputArtifactsSummary;
            entity.CompletedAtUtc = operation.CompletedAtUtc;
            entity.IsConnected = operation.IsConnected;
            entity.IsArchived = operation.IsArchived;
            entity.ArchivedAtUtc = operation.ArchivedAtUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    /// <summary>
    /// Maps a persistence entity to the domain aggregate.
    /// </summary>
    private static ProvisioningOperation MapToDomain(ProvisionedInferenceInstanceEntity e)
    {
        return ProvisioningOperation.Rehydrate(
            e.Id,
            (ComputeProviderKind)e.Provider,
            e.ProviderResourceId,
            e.RuntimeRole,
            e.ModelRepoId,
            e.ModelFilename,
            e.ModelRevision,
            e.RequestedGpuType,
            e.RequestedGpuCount,
            e.RequestedVramGb,
            e.ContextSize,
            e.GpuLayers,
            (ProvisioningLifecycleState)e.State,
            e.InferenceEndpoint,
            (TunnelMode)e.TunnelMode,
            e.TunnelEndpoint,
            e.NotebookSessionName,
            e.NotebookExecutionStatus,
            e.CreatedAtUtc,
            e.UpdatedAtUtc,
            e.LastHealthCheckAtUtc,
            e.LastErrorCode,
            e.LastErrorMessage,
            e.TerminatedAtUtc,
            e.IsStaleEndpoint,
            e.NotebookUrl,
            e.ExecutionMode,
            e.DetectedAccelerator,
            e.OutputArtifactsSummary,
            e.CompletedAtUtc,
            e.ProviderProfileId,
            e.IsConnected,
            e.IsArchived,
            e.ArchivedAtUtc);
    }

    /// <summary>
    /// Maps a domain aggregate to a persistence entity.
    /// </summary>
    private static ProvisionedInferenceInstanceEntity MapToEntity(ProvisioningOperation op)
    {
        return new ProvisionedInferenceInstanceEntity
        {
            Id = op.Id,
            Provider = (int)op.Provider,
            ProviderResourceId = op.ProviderResourceId,
            RuntimeRole = op.RuntimeRole,
            ModelRepoId = op.ModelRepoId,
            ModelFilename = op.ModelFilename,
            ModelRevision = op.ModelRevision,
            RequestedGpuType = op.RequestedGpuType,
            RequestedGpuCount = op.RequestedGpuCount,
            RequestedVramGb = op.RequestedVramGb,
            ContextSize = op.ContextSize,
            GpuLayers = op.GpuLayers,
            State = (int)op.State,
            InferenceEndpoint = op.InferenceEndpoint,
            TunnelMode = (int)op.TunnelMode,
            TunnelEndpoint = op.TunnelEndpoint,
            NotebookSessionName = op.NotebookSessionName,
            NotebookExecutionStatus = op.NotebookExecutionStatus,
            CreatedAtUtc = op.CreatedAtUtc,
            UpdatedAtUtc = op.UpdatedAtUtc,
            LastHealthCheckAtUtc = op.LastHealthCheckAtUtc,
            LastErrorCode = op.LastErrorCode,
            LastErrorMessage = op.LastErrorMessage,
            TerminatedAtUtc = op.TerminatedAtUtc,
            IsStaleEndpoint = op.IsStaleEndpoint,
            NotebookUrl = op.NotebookUrl,
            ExecutionMode = op.ExecutionMode,
            DetectedAccelerator = op.DetectedAccelerator,
            OutputArtifactsSummary = op.OutputArtifactsSummary,
            CompletedAtUtc = op.CompletedAtUtc,
            ProviderProfileId = op.ProviderProfileId,
            IsConnected = op.IsConnected,
            IsArchived = op.IsArchived,
            ArchivedAtUtc = op.ArchivedAtUtc
        };
    }
}
