using AutoMAUI.Server.Domain.Workflows;
using AutoMAUI.Server.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AutoMAUI.Server.Infrastructure.Persistence;

/// <summary>
/// Entity Framework Core database context for AutoMAUI workflow persistence.
/// </summary>
/// <param name="options">The configured database context options.</param>
internal sealed class AutoMauiDbContext(DbContextOptions<AutoMauiDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Gets the workflow definitions table.
    /// </summary>
    public DbSet<WorkflowDefinitionEntity> Workflows => Set<WorkflowDefinitionEntity>();

    /// <summary>
    /// Gets the immutable workflow revisions table.
    /// </summary>
    public DbSet<WorkflowRevisionEntity> WorkflowRevisions => Set<WorkflowRevisionEntity>();

    /// <summary>
    /// Gets the workflow execution records table.
    /// </summary>
    public DbSet<WorkflowExecutionEntity> WorkflowExecutions => Set<WorkflowExecutionEntity>();

    /// <summary>
    /// Gets the registered custom action manifests table.
    /// </summary>
    public DbSet<CustomManifestRegistrationEntity> CustomActionManifests => Set<CustomManifestRegistrationEntity>();

    /// <summary>
    /// Gets the immutable custom action manifest versions table.
    /// </summary>
    public DbSet<CustomManifestVersionEntity> CustomActionManifestVersions => Set<CustomManifestVersionEntity>();

    /// <summary>
    /// Gets the normalized custom action index table.
    /// </summary>
    public DbSet<CustomManifestActionIndexEntity> CustomActionManifestActions => Set<CustomManifestActionIndexEntity>();

    /// <summary>
    /// Gets the custom action manifest lifecycle audit log table.
    /// </summary>
    public DbSet<CustomManifestAuditEntity> CustomActionManifestAuditEntries => Set<CustomManifestAuditEntity>();

    /// <summary>
    /// Gets the provisioned inference instances table.
    /// </summary>
    public DbSet<ProvisionedInferenceInstanceEntity> ProvisionedInferenceInstances => Set<ProvisionedInferenceInstanceEntity>();

    /// <summary>
    /// Configures relational tables, constraints, and indexes for workflow persistence.
    /// </summary>
    /// <param name="modelBuilder">The EF Core model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<WorkflowDefinitionEntity>(static entity =>
        {
            entity.ToTable("WorkflowDefinitions");
            entity.HasKey(static item => item.Id);

            entity.Property(static item => item.Name)
                .HasMaxLength(WorkflowDomainValidator.MaxNameLength)
                .IsRequired();

            entity.Property(static item => item.NormalizedName)
                .HasMaxLength(WorkflowDomainValidator.MaxNameLength)
                .IsRequired();

            entity.Property(static item => item.Description)
                .HasMaxLength(WorkflowDomainValidator.MaxDescriptionLength)
                .IsRequired();

            entity.Property(static item => item.Status)
                .IsRequired();

            entity.Property(static item => item.CurrentRevisionNumber)
                .IsRequired();

            entity.Property(static item => item.CreatedAtUtc)
                .IsRequired();

            entity.Property(static item => item.UpdatedAtUtc)
                .IsRequired();

            entity.HasIndex(static item => item.NormalizedName)
                .IsUnique()
                .HasDatabaseName("IX_WorkflowDefinitions_NormalizedName");

            entity.HasMany(static item => item.Revisions)
                .WithOne(static revision => revision.WorkflowDefinition)
                .HasForeignKey(static revision => revision.WorkflowDefinitionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkflowRevisionEntity>(static entity =>
        {
            entity.ToTable("WorkflowRevisions");
            entity.HasKey(static item => item.Id);

            entity.Property(static item => item.RevisionNumber)
                .IsRequired();

            entity.Property(static item => item.Name)
                .HasMaxLength(WorkflowDomainValidator.MaxNameLength)
                .IsRequired();

            entity.Property(static item => item.Description)
                .HasMaxLength(WorkflowDomainValidator.MaxDescriptionLength)
                .IsRequired();

            entity.Property(static item => item.StepsJson)
                .IsRequired();

            entity.Property(static item => item.CreatedAtUtc)
                .IsRequired();

            entity.HasIndex(static item => new { item.WorkflowDefinitionId, item.RevisionNumber })
                .IsUnique()
                .HasDatabaseName("IX_WorkflowRevisions_WorkflowDefinitionId_RevisionNumber");
        });

        modelBuilder.Entity<WorkflowExecutionEntity>(static entity =>
        {
            entity.ToTable("WorkflowExecutions");
            entity.HasKey(static item => item.Id);

            entity.Property(static item => item.WorkflowDefinitionId)
                .IsRequired();

            entity.Property(static item => item.WorkflowRevisionId)
                .IsRequired();

            entity.Property(static item => item.RevisionNumber)
                .IsRequired();

            entity.Property(static item => item.Status)
                .IsRequired();

            entity.Property(static item => item.RuntimeInstanceId)
                .HasMaxLength(WorkflowExecutionRecord.MaxRuntimeInstanceIdLength);

            entity.Property(static item => item.CreatedAtUtc)
                .IsRequired();

            entity.Property(static item => item.FailureMessage)
                .HasMaxLength(WorkflowExecutionRecord.MaxFailureMessageLength);

            entity.Property(static item => item.OutputsJson);

            entity.HasOne<WorkflowDefinitionEntity>()
                .WithMany()
                .HasForeignKey(static item => item.WorkflowDefinitionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<WorkflowRevisionEntity>()
                .WithMany()
                .HasForeignKey(static item => item.WorkflowRevisionId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(static item => new { item.WorkflowDefinitionId, item.CreatedAtUtc })
                .HasDatabaseName("IX_WorkflowExecutions_WorkflowDefinitionId_CreatedAtUtc");

            entity.HasIndex(static item => item.RuntimeInstanceId)
                .HasDatabaseName("IX_WorkflowExecutions_RuntimeInstanceId");
        });

        modelBuilder.Entity<CustomManifestRegistrationEntity>(static entity =>
        {
            entity.ToTable("CustomActionManifests");
            entity.HasKey(static item => item.Id);

            entity.Property(static item => item.ManifestId).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.OwnerScope).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.CurrentVersion).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.SchemaVersion).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.DisplayName).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.Description).HasMaxLength(1024).IsRequired();
            entity.Property(static item => item.Publisher).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.PackageId).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.DistributionType).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.ExecutionTarget).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.Status).IsRequired();
            entity.Property(static item => item.ConcurrencyVersion).IsConcurrencyToken().IsRequired();
            entity.Property(static item => item.CreatedAtUtc).IsRequired();
            entity.Property(static item => item.UpdatedAtUtc).IsRequired();

            entity.HasIndex(static item => new { item.OwnerScope, item.ManifestId })
                .IsUnique()
                .HasDatabaseName("IX_CustomActionManifests_OwnerScope_ManifestId");

            entity.HasIndex(static item => new { item.OwnerScope, item.Status, item.UpdatedAtUtc })
                .HasDatabaseName("IX_CustomActionManifests_OwnerScope_Status_UpdatedAtUtc");

            entity.HasMany(static item => item.Versions)
                .WithOne(static version => version.Registration)
                .HasForeignKey(static version => version.RegistrationId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(static item => item.IndexedActions)
                .WithOne(static action => action.Registration)
                .HasForeignKey(static action => action.RegistrationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CustomManifestVersionEntity>(static entity =>
        {
            entity.ToTable("CustomActionManifestVersions");
            entity.HasKey(static item => item.Id);

            entity.Property(static item => item.ManifestId).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.Version).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.SchemaVersion).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.Format).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.DisplayName).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.Description).HasMaxLength(1024).IsRequired();
            entity.Property(static item => item.Publisher).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.License).HasMaxLength(64);
            entity.Property(static item => item.HomepageUrl).HasMaxLength(512);
            entity.Property(static item => item.PackageJson).IsRequired();
            entity.Property(static item => item.CompatibilityJson).IsRequired();
            entity.Property(static item => item.DependenciesJson).IsRequired();
            entity.Property(static item => item.ActionsJson).IsRequired();
            entity.Property(static item => item.RawManifestJson).IsRequired();
            entity.Property(static item => item.ValidatedByRootManifestVersion).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.RegisteredAtUtc).IsRequired();
            entity.Property(static item => item.RegisteredBy).HasMaxLength(128).IsRequired();

            entity.HasIndex(static item => new { item.RegistrationId, item.Version })
                .IsUnique()
                .HasDatabaseName("IX_CustomActionManifestVersions_RegistrationId_Version");
        });

        modelBuilder.Entity<CustomManifestActionIndexEntity>(static entity =>
        {
            entity.ToTable("CustomActionManifestActions");
            entity.HasKey(static item => item.Id);

            entity.Property(static item => item.OwnerScope).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.ManifestId).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.ManifestVersion).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.ActionId).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.IntegrationFamily).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.ExecutionTarget).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.IsDeprecated).IsRequired();

            entity.HasIndex(static item => new { item.OwnerScope, item.ActionId })
                .HasDatabaseName("IX_CustomActionManifestActions_OwnerScope_ActionId");

            entity.HasIndex(static item => new { item.OwnerScope, item.IntegrationFamily })
                .HasDatabaseName("IX_CustomActionManifestActions_OwnerScope_IntegrationFamily");
        });

        modelBuilder.Entity<CustomManifestAuditEntity>(static entity =>
        {
            entity.ToTable("CustomActionManifestAuditEntries");
            entity.HasKey(static item => item.Id);

            entity.Property(static item => item.ManifestId).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.OwnerScope).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.Action).HasMaxLength(64).IsRequired();
            entity.Property(static item => item.Version).HasMaxLength(64);
            entity.Property(static item => item.Actor).HasMaxLength(128).IsRequired();
            entity.Property(static item => item.OccurredAtUtc).IsRequired();
            entity.Property(static item => item.Details).HasMaxLength(1024);

            entity.HasIndex(static item => new { item.OwnerScope, item.ManifestId, item.OccurredAtUtc })
                .HasDatabaseName("IX_CustomActionManifestAuditEntries_OwnerScope_ManifestId_OccurredAtUtc");
        });

        modelBuilder.Entity<ProvisionedInferenceInstanceEntity>(static entity =>
        {
            entity.ToTable("ProvisionedInferenceInstances");
            entity.HasKey(static item => item.Id);

            entity.Property(static item => item.Provider).IsRequired();
            entity.Property(static item => item.ProviderResourceId).HasMaxLength(256);
            entity.Property(static item => item.RuntimeRole).HasMaxLength(32).IsRequired();
            entity.Property(static item => item.ModelRepoId).HasMaxLength(256).IsRequired();
            entity.Property(static item => item.ModelFilename).HasMaxLength(256).IsRequired();
            entity.Property(static item => item.ModelRevision).HasMaxLength(128);
            entity.Property(static item => item.RequestedGpuType).HasMaxLength(128);
            entity.Property(static item => item.InferenceEndpoint).HasMaxLength(512);
            entity.Property(static item => item.TunnelEndpoint).HasMaxLength(512);
            entity.Property(static item => item.NotebookSessionName).HasMaxLength(128);
            entity.Property(static item => item.NotebookExecutionStatus).HasMaxLength(128);
            entity.Property(static item => item.LastErrorCode).HasMaxLength(64);
            entity.Property(static item => item.LastErrorMessage).HasMaxLength(1024);
            entity.Property(static item => item.NotebookUrl).HasMaxLength(512);
            entity.Property(static item => item.ExecutionMode).HasMaxLength(32);
            entity.Property(static item => item.DetectedAccelerator).HasMaxLength(128);
            entity.Property(static item => item.OutputArtifactsSummary).HasMaxLength(1024);

            entity.HasIndex(static item => new { item.Provider, item.State })
                .HasDatabaseName("IX_ProvisionedInferenceInstances_Provider_State");
        });
    }
}
