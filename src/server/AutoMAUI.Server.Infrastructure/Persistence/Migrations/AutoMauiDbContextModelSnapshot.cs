using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// Current EF Core model snapshot for <see cref="AutoMauiDbContext"/>.
/// </summary>
[DbContext(typeof(AutoMauiDbContext))]
internal sealed class AutoMauiDbContextModelSnapshot : ModelSnapshot
{
    /// <summary>
    /// Builds the current EF Core relational model snapshot.
    /// </summary>
    /// <param name="modelBuilder">The EF Core model builder.</param>
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        BuildCurrentModel(modelBuilder);
    }

    /// <summary>
    /// Shared snapshot builder invoked by both the model snapshot and the latest migration designer.
    /// </summary>
    /// <param name="modelBuilder">The EF Core model builder.</param>
    internal static void BuildCurrentModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "11.0.1");

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.WorkflowDefinitionEntity", b =>
        {
            b.Property<Guid>("Id")
                .ValueGeneratedOnAdd()
                .HasColumnType("TEXT");

            b.Property<DateTimeOffset>("CreatedAtUtc")
                .HasColumnType("TEXT");

            b.Property<int>("CurrentRevisionNumber")
                .HasColumnType("INTEGER");

            b.Property<string>("Description")
                .IsRequired()
                .HasMaxLength(1000)
                .HasColumnType("TEXT");

            b.Property<string>("Name")
                .IsRequired()
                .HasMaxLength(120)
                .HasColumnType("TEXT");

            b.Property<string>("NormalizedName")
                .IsRequired()
                .HasMaxLength(120)
                .HasColumnType("TEXT");

            b.Property<int>("Status")
                .HasColumnType("INTEGER");

            b.Property<DateTimeOffset>("UpdatedAtUtc")
                .HasColumnType("TEXT");

            b.HasKey("Id");

            b.HasIndex("NormalizedName")
                .IsUnique()
                .HasDatabaseName("IX_WorkflowDefinitions_NormalizedName");

            b.ToTable("WorkflowDefinitions", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.WorkflowExecutionEntity", b =>
        {
            b.Property<Guid>("Id")
                .ValueGeneratedOnAdd()
                .HasColumnType("TEXT");

            b.Property<DateTimeOffset?>("CompletedAtUtc")
                .HasColumnType("TEXT");

            b.Property<DateTimeOffset>("CreatedAtUtc")
                .HasColumnType("TEXT");

            b.Property<string>("FailureMessage")
                .HasMaxLength(2000)
                .HasColumnType("TEXT");

            b.Property<string>("OutputsJson")
                .HasColumnType("TEXT");

            b.Property<int>("RevisionNumber")
                .HasColumnType("INTEGER");

            b.Property<string>("RuntimeInstanceId")
                .HasMaxLength(128)
                .HasColumnType("TEXT");

            b.Property<DateTimeOffset?>("StartedAtUtc")
                .HasColumnType("TEXT");

            b.Property<int>("Status")
                .HasColumnType("INTEGER");

            b.Property<Guid>("WorkflowDefinitionId")
                .HasColumnType("TEXT");

            b.Property<Guid>("WorkflowRevisionId")
                .HasColumnType("TEXT");

            b.HasKey("Id");

            b.HasIndex("RuntimeInstanceId")
                .HasDatabaseName("IX_WorkflowExecutions_RuntimeInstanceId");

            b.HasIndex("WorkflowRevisionId");

            b.HasIndex("WorkflowDefinitionId", "CreatedAtUtc")
                .HasDatabaseName("IX_WorkflowExecutions_WorkflowDefinitionId_CreatedAtUtc");

            b.ToTable("WorkflowExecutions", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.WorkflowRevisionEntity", b =>
        {
            b.Property<Guid>("Id")
                .ValueGeneratedOnAdd()
                .HasColumnType("TEXT");

            b.Property<DateTimeOffset>("CreatedAtUtc")
                .HasColumnType("TEXT");

            b.Property<string>("Description")
                .IsRequired()
                .HasMaxLength(1000)
                .HasColumnType("TEXT");

            b.Property<string>("Name")
                .IsRequired()
                .HasMaxLength(120)
                .HasColumnType("TEXT");

            b.Property<int>("RevisionNumber")
                .HasColumnType("INTEGER");

            b.Property<string>("StepsJson")
                .IsRequired()
                .HasColumnType("TEXT");

            b.Property<Guid>("WorkflowDefinitionId")
                .HasColumnType("TEXT");

            b.HasKey("Id");

            b.HasIndex("WorkflowDefinitionId", "RevisionNumber")
                .IsUnique()
                .HasDatabaseName("IX_WorkflowRevisions_WorkflowDefinitionId_RevisionNumber");

            b.ToTable("WorkflowRevisions", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.WorkflowExecutionEntity", b =>
        {
            b.HasOne("AutoMAUI.Server.Infrastructure.Persistence.Entities.WorkflowDefinitionEntity", null)
                .WithMany()
                .HasForeignKey("WorkflowDefinitionId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();

            b.HasOne("AutoMAUI.Server.Infrastructure.Persistence.Entities.WorkflowRevisionEntity", null)
                .WithMany()
                .HasForeignKey("WorkflowRevisionId")
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.WorkflowRevisionEntity", b =>
        {
            b.HasOne("AutoMAUI.Server.Infrastructure.Persistence.Entities.WorkflowDefinitionEntity", "WorkflowDefinition")
                .WithMany("Revisions")
                .HasForeignKey("WorkflowDefinitionId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();

            b.Navigation("WorkflowDefinition");
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.WorkflowDefinitionEntity", b =>
        {
            b.Navigation("Revisions");
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.CustomManifestRegistrationEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<int>("ConcurrencyVersion").IsConcurrencyToken().HasColumnType("INTEGER");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("CurrentVersion").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<DateTimeOffset?>("DeactivatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("Description").IsRequired().HasMaxLength(1024).HasColumnType("TEXT");
            b.Property<string>("DisplayName").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("DistributionType").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("ExecutionTarget").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("ManifestId").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("OwnerScope").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("PackageId").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("Publisher").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<DateTimeOffset?>("RemovedAtUtc").HasColumnType("TEXT");
            b.Property<string>("SchemaVersion").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<int>("Status").HasColumnType("INTEGER");
            b.Property<DateTimeOffset>("UpdatedAtUtc").HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("OwnerScope", "ManifestId").IsUnique().HasDatabaseName("IX_CustomActionManifests_OwnerScope_ManifestId");
            b.HasIndex("OwnerScope", "Status", "UpdatedAtUtc").HasDatabaseName("IX_CustomActionManifests_OwnerScope_Status_UpdatedAtUtc");
            b.ToTable("CustomActionManifests", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.CustomManifestVersionEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<string>("ActionsJson").IsRequired().HasColumnType("TEXT");
            b.Property<string>("CompatibilityJson").IsRequired().HasColumnType("TEXT");
            b.Property<string>("DependenciesJson").IsRequired().HasColumnType("TEXT");
            b.Property<string>("DeprecationJson").HasColumnType("TEXT");
            b.Property<string>("Description").IsRequired().HasMaxLength(1024).HasColumnType("TEXT");
            b.Property<string>("DisplayName").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("Format").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("HomepageUrl").HasMaxLength(512).HasColumnType("TEXT");
            b.Property<string>("License").HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("ManifestId").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("PackageJson").IsRequired().HasColumnType("TEXT");
            b.Property<string>("Publisher").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("RawManifestJson").IsRequired().HasColumnType("TEXT");
            b.Property<DateTimeOffset>("RegisteredAtUtc").HasColumnType("TEXT");
            b.Property<string>("RegisteredBy").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<Guid>("RegistrationId").HasColumnType("TEXT");
            b.Property<string>("SchemaVersion").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("ValidatedByRootManifestVersion").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("Version").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("RegistrationId", "Version").IsUnique().HasDatabaseName("IX_CustomActionManifestVersions_RegistrationId_Version");
            b.ToTable("CustomActionManifestVersions", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.CustomManifestActionIndexEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<string>("ActionId").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("ExecutionTarget").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("IntegrationFamily").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<bool>("IsDeprecated").HasColumnType("INTEGER");
            b.Property<string>("ManifestId").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("ManifestVersion").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("OwnerScope").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<Guid>("RegistrationId").HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("RegistrationId");
            b.HasIndex("OwnerScope", "ActionId").HasDatabaseName("IX_CustomActionManifestActions_OwnerScope_ActionId");
            b.HasIndex("OwnerScope", "IntegrationFamily").HasDatabaseName("IX_CustomActionManifestActions_OwnerScope_IntegrationFamily");
            b.ToTable("CustomActionManifestActions", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.CustomManifestAuditEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<string>("Action").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("Actor").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("Details").HasMaxLength(1024).HasColumnType("TEXT");
            b.Property<string>("ManifestId").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<DateTimeOffset>("OccurredAtUtc").HasColumnType("TEXT");
            b.Property<string>("OwnerScope").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<Guid>("RegistrationId").HasColumnType("TEXT");
            b.Property<string>("Version").HasMaxLength(64).HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("OwnerScope", "ManifestId", "OccurredAtUtc").HasDatabaseName("IX_CustomActionManifestAuditEntries_OwnerScope_ManifestId_OccurredAtUtc");
            b.ToTable("CustomActionManifestAuditEntries", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.CustomManifestVersionEntity", b =>
        {
            b.HasOne("AutoMAUI.Server.Infrastructure.Persistence.Entities.CustomManifestRegistrationEntity", "Registration")
                .WithMany("Versions")
                .HasForeignKey("RegistrationId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
            b.Navigation("Registration");
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.CustomManifestActionIndexEntity", b =>
        {
            b.HasOne("AutoMAUI.Server.Infrastructure.Persistence.Entities.CustomManifestRegistrationEntity", "Registration")
                .WithMany("IndexedActions")
                .HasForeignKey("RegistrationId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
            b.Navigation("Registration");
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.CustomManifestRegistrationEntity", b =>
        {
            b.Navigation("Versions");
            b.Navigation("IndexedActions");
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.ProvisionedInferenceInstanceEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<int>("ContextSize").HasColumnType("INTEGER");
            b.Property<DateTimeOffset?>("CompletedAtUtc").HasColumnType("TEXT");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("DetectedAccelerator").HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("ExecutionMode").HasMaxLength(32).HasColumnType("TEXT");
            b.Property<int>("GpuLayers").HasColumnType("INTEGER");
            b.Property<string>("InferenceEndpoint").HasMaxLength(512).HasColumnType("TEXT");
            b.Property<bool>("IsStaleEndpoint").HasColumnType("INTEGER");
            b.Property<string>("LastErrorCode").HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("LastErrorMessage").HasMaxLength(1024).HasColumnType("TEXT");
            b.Property<DateTimeOffset?>("LastHealthCheckAtUtc").HasColumnType("TEXT");
            b.Property<string>("ModelFilename").IsRequired().HasMaxLength(256).HasColumnType("TEXT");
            b.Property<string>("ModelRepoId").IsRequired().HasMaxLength(256).HasColumnType("TEXT");
            b.Property<string>("ModelRevision").HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("NotebookExecutionStatus").HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("NotebookSessionName").HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("NotebookUrl").HasMaxLength(512).HasColumnType("TEXT");
            b.Property<string>("OutputArtifactsSummary").HasMaxLength(1024).HasColumnType("TEXT");
            b.Property<int>("Provider").HasColumnType("INTEGER");
            b.Property<string>("ProviderResourceId").HasMaxLength(256).HasColumnType("TEXT");
            b.Property<int>("RequestedGpuCount").HasColumnType("INTEGER");
            b.Property<string>("RequestedGpuType").HasMaxLength(128).HasColumnType("TEXT");
            b.Property<int?>("RequestedVramGb").HasColumnType("INTEGER");
            b.Property<string>("RuntimeRole").IsRequired().HasMaxLength(32).HasColumnType("TEXT");
            b.Property<int>("State").HasColumnType("INTEGER");
            b.Property<DateTimeOffset?>("TerminatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("TunnelEndpoint").HasMaxLength(512).HasColumnType("TEXT");
            b.Property<int>("TunnelMode").HasColumnType("INTEGER");
            b.Property<DateTimeOffset>("UpdatedAtUtc").HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("Provider", "State").HasDatabaseName("IX_ProvisionedInferenceInstances_Provider_State");
            b.ToTable("ProvisionedInferenceInstances", (string?)null);
        });
    }
}
