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
            b.Property<DateTimeOffset?>("ArchivedAtUtc").HasColumnType("TEXT");
            b.Property<int>("ContextSize").HasColumnType("INTEGER");
            b.Property<DateTimeOffset?>("CompletedAtUtc").HasColumnType("TEXT");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("DetectedAccelerator").HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("ExecutionMode").HasMaxLength(32).HasColumnType("TEXT");
            b.Property<int>("GpuLayers").HasColumnType("INTEGER");
            b.Property<string>("InferenceEndpoint").HasMaxLength(512).HasColumnType("TEXT");
            b.Property<bool>("IsArchived").HasColumnType("INTEGER");
            b.Property<bool>("IsConnected").HasColumnType("INTEGER");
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
            b.Property<Guid?>("ProviderProfileId").HasColumnType("TEXT");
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
            b.HasIndex("ProviderProfileId").HasDatabaseName("IX_ProvisionedInferenceInstances_ProviderProfileId");
            b.ToTable("ProvisionedInferenceInstances", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.ApiKeyEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("TEXT");
            b.Property<DateTimeOffset?>("ExpiresAtUtc").HasColumnType("TEXT");
            b.Property<string>("KeyHash").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("KeyPrefix").IsRequired().HasMaxLength(32).HasColumnType("TEXT");
            b.Property<DateTimeOffset?>("LastUsedAtUtc").HasColumnType("TEXT");
            b.Property<string>("Name").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("OwnerUserId").IsRequired().HasMaxLength(450).HasColumnType("TEXT");
            b.Property<DateTimeOffset?>("RevokedAtUtc").HasColumnType("TEXT");
            b.Property<string>("ScopesJson").IsRequired().HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("KeyHash").IsUnique().HasDatabaseName("IX_ApiKeys_KeyHash");
            b.HasIndex("OwnerUserId").HasDatabaseName("IX_ApiKeys_OwnerUserId");
            b.ToTable("ApiKeys", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.ProviderAccountProfileEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<string>("AccountLabel").HasMaxLength(256).HasColumnType("TEXT");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("TEXT");
            b.Property<bool>("IsDefault").HasColumnType("INTEGER");
            b.Property<bool>("IsEnabled").HasColumnType("INTEGER");
            b.Property<DateTimeOffset?>("LastUsedAtUtc").HasColumnType("TEXT");
            b.Property<string>("Name").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<int>("Provider").HasColumnType("INTEGER");
            b.Property<string>("ProviderMetadataJson").HasMaxLength(4096).HasColumnType("TEXT");
            b.Property<string>("SecretReference").HasMaxLength(256).HasColumnType("TEXT");
            b.Property<DateTimeOffset>("UpdatedAtUtc").HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("Provider", "Name").IsUnique().HasDatabaseName("IX_ProviderAccountProfiles_Provider_Name");
            b.ToTable("ProviderAccountProfiles", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.SecurityAuditEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<string>("ActorUserId").HasMaxLength(450).HasColumnType("TEXT");
            b.Property<string>("Details").IsRequired().HasMaxLength(1024).HasColumnType("TEXT");
            b.Property<string>("EventType").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("IpAddress").HasMaxLength(64).HasColumnType("TEXT");
            b.Property<DateTimeOffset>("OccurredAtUtc").HasColumnType("TEXT");
            b.Property<bool>("Succeeded").HasColumnType("INTEGER");
            b.Property<string>("TargetId").HasMaxLength(256).HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("OccurredAtUtc").HasDatabaseName("IX_SecurityAuditEntries_OccurredAtUtc");
            b.ToTable("SecurityAuditEntries", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Identity.ApplicationUser", b =>
        {
            b.Property<string>("Id").HasColumnType("TEXT");
            b.Property<int>("AccessFailedCount").HasColumnType("INTEGER");
            b.Property<string>("ConcurrencyStamp").IsConcurrencyToken().HasColumnType("TEXT");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("DisplayName").HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("Email").HasMaxLength(256).HasColumnType("TEXT");
            b.Property<bool>("EmailConfirmed").HasColumnType("INTEGER");
            b.Property<DateTimeOffset?>("EmailVerifiedAtUtc").HasColumnType("TEXT");
            b.Property<bool>("IsEnabled").HasColumnType("INTEGER");
            b.Property<bool>("IsSystemAccount").HasColumnType("INTEGER");
            b.Property<DateTimeOffset?>("LastLoginAtUtc").HasColumnType("TEXT");
            b.Property<DateTimeOffset?>("LastPasswordChangeAtUtc").HasColumnType("TEXT");
            b.Property<bool>("LockoutEnabled").HasColumnType("INTEGER");
            b.Property<DateTimeOffset?>("LockoutEnd").HasColumnType("TEXT");
            b.Property<bool>("MustChangePassword").HasColumnType("INTEGER");
            b.Property<string>("NormalizedEmail").HasMaxLength(256).HasColumnType("TEXT");
            b.Property<string>("NormalizedUserName").HasMaxLength(256).HasColumnType("TEXT");
            b.Property<string>("PasswordHash").HasColumnType("TEXT");
            b.Property<string>("PhoneNumber").HasColumnType("TEXT");
            b.Property<bool>("PhoneNumberConfirmed").HasColumnType("INTEGER");
            b.Property<string>("SecurityStamp").HasColumnType("TEXT");
            b.Property<bool>("TwoFactorEnabled").HasColumnType("INTEGER");
            b.Property<string>("UserName").HasMaxLength(256).HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("NormalizedEmail").HasDatabaseName("EmailIndex");
            b.HasIndex("NormalizedUserName").IsUnique().HasDatabaseName("UserNameIndex");
            b.ToTable("AspNetUsers", (string?)null);
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityRole", b =>
        {
            b.Property<string>("Id").HasColumnType("TEXT");
            b.Property<string>("ConcurrencyStamp").IsConcurrencyToken().HasColumnType("TEXT");
            b.Property<string>("Name").HasMaxLength(256).HasColumnType("TEXT");
            b.Property<string>("NormalizedName").HasMaxLength(256).HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("NormalizedName").IsUnique().HasDatabaseName("RoleNameIndex");
            b.ToTable("AspNetRoles", (string?)null);
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityRoleClaim<string>", b =>
        {
            b.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("INTEGER");
            b.Property<string>("ClaimType").HasColumnType("TEXT");
            b.Property<string>("ClaimValue").HasColumnType("TEXT");
            b.Property<string>("RoleId").IsRequired().HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("RoleId");
            b.ToTable("AspNetRoleClaims", (string?)null);
            b.HasOne("Microsoft.AspNetCore.Identity.IdentityRole", null)
                .WithMany()
                .HasForeignKey("RoleId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserClaim<string>", b =>
        {
            b.Property<int>("Id").ValueGeneratedOnAdd().HasColumnType("INTEGER");
            b.Property<string>("ClaimType").HasColumnType("TEXT");
            b.Property<string>("ClaimValue").HasColumnType("TEXT");
            b.Property<string>("UserId").IsRequired().HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("UserId");
            b.ToTable("AspNetUserClaims", (string?)null);
            b.HasOne("AutoMAUI.Server.Infrastructure.Identity.ApplicationUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserLogin<string>", b =>
        {
            b.Property<string>("LoginProvider").HasColumnType("TEXT");
            b.Property<string>("ProviderKey").HasColumnType("TEXT");
            b.Property<string>("ProviderDisplayName").HasColumnType("TEXT");
            b.Property<string>("UserId").IsRequired().HasColumnType("TEXT");
            b.HasKey("LoginProvider", "ProviderKey");
            b.HasIndex("UserId");
            b.ToTable("AspNetUserLogins", (string?)null);
            b.HasOne("AutoMAUI.Server.Infrastructure.Identity.ApplicationUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserRole<string>", b =>
        {
            b.Property<string>("UserId").HasColumnType("TEXT");
            b.Property<string>("RoleId").HasColumnType("TEXT");
            b.HasKey("UserId", "RoleId");
            b.HasIndex("RoleId");
            b.ToTable("AspNetUserRoles", (string?)null);
            b.HasOne("Microsoft.AspNetCore.Identity.IdentityRole", null)
                .WithMany()
                .HasForeignKey("RoleId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
            b.HasOne("AutoMAUI.Server.Infrastructure.Identity.ApplicationUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });

        modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserToken<string>", b =>
        {
            b.Property<string>("UserId").HasColumnType("TEXT");
            b.Property<string>("LoginProvider").HasColumnType("TEXT");
            b.Property<string>("Name").HasColumnType("TEXT");
            b.Property<string>("Value").HasColumnType("TEXT");
            b.HasKey("UserId", "LoginProvider", "Name");
            b.ToTable("AspNetUserTokens", (string?)null);
            b.HasOne("AutoMAUI.Server.Infrastructure.Identity.ApplicationUser", null)
                .WithMany()
                .HasForeignKey("UserId")
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired();
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.EncryptedSecretEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<string>("Category").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("CreatedByUserId").IsRequired().HasMaxLength(450).HasColumnType("TEXT");
            b.Property<string>("Description").HasMaxLength(512).HasColumnType("TEXT");
            b.Property<string>("EncryptedValue").IsRequired().HasColumnType("TEXT");
            b.Property<int>("KeyVersion").HasColumnType("INTEGER");
            b.Property<DateTimeOffset?>("LastRotatedAtUtc").HasColumnType("TEXT");
            b.Property<int?>("Provider").HasColumnType("INTEGER");
            b.Property<string>("Reference").IsRequired().HasMaxLength(256).HasColumnType("TEXT");
            b.Property<DateTimeOffset>("UpdatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("UpdatedByUserId").IsRequired().HasMaxLength(450).HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("Provider").HasDatabaseName("IX_EncryptedSecrets_Provider");
            b.HasIndex("Reference").IsUnique().HasDatabaseName("IX_EncryptedSecrets_Reference");
            b.ToTable("EncryptedSecrets", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.RuntimeConfigOverrideEntity", b =>
        {
            b.Property<string>("Key").HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("Category").IsRequired().HasMaxLength(64).HasColumnType("TEXT");
            b.Property<DateTimeOffset>("UpdatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("UpdatedByUserId").IsRequired().HasMaxLength(450).HasColumnType("TEXT");
            b.Property<string>("Value").HasMaxLength(2048).HasColumnType("TEXT");
            b.HasKey("Key");
            b.HasIndex("Category").HasDatabaseName("IX_RuntimeConfigurationOverrides_Category");
            b.ToTable("RuntimeConfigurationOverrides", (string?)null);
        });

        modelBuilder.Entity("AutoMAUI.Server.Infrastructure.Persistence.Entities.SelfHostedInferenceProfileEntity", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            b.Property<bool>("AllowPrivateNetwork").HasColumnType("INTEGER");
            b.Property<int>("BackendKind").HasColumnType("INTEGER");
            b.Property<string>("BaseUrl").IsRequired().HasMaxLength(512).HasColumnType("TEXT");
            b.Property<DateTimeOffset>("CreatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("DiscoveredModelId").HasMaxLength(256).HasColumnType("TEXT");
            b.Property<bool>("IsActive").HasColumnType("INTEGER");
            b.Property<string>("LastErrorCode").HasMaxLength(64).HasColumnType("TEXT");
            b.Property<string>("LastErrorMessage").HasMaxLength(1024).HasColumnType("TEXT");
            b.Property<DateTimeOffset?>("LastHealthCheckAtUtc").HasColumnType("TEXT");
            b.Property<DateTimeOffset?>("LastValidatedAtUtc").HasColumnType("TEXT");
            b.Property<string>("Name").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<string>("NormalizedName").IsRequired().HasMaxLength(128).HasColumnType("TEXT");
            b.Property<bool>("RequiresApiKey").HasColumnType("INTEGER");
            b.Property<string>("SecretReference").HasMaxLength(256).HasColumnType("TEXT");
            b.Property<int>("Status").HasColumnType("INTEGER");
            b.Property<DateTimeOffset>("UpdatedAtUtc").HasColumnType("TEXT");
            b.HasKey("Id");
            b.HasIndex("IsActive").HasDatabaseName("IX_SelfHostedInferenceProfiles_IsActive");
            b.HasIndex("NormalizedName").IsUnique().HasDatabaseName("IX_SelfHostedInferenceProfiles_NormalizedName");
            b.ToTable("SelfHostedInferenceProfiles", (string?)null);
        });
    }
}
