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
    }
}
