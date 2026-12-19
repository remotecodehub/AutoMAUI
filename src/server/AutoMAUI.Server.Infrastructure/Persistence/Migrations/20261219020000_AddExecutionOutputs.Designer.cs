#nullable enable

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AutoMAUI.Server.Infrastructure.Persistence.Migrations;

/// <summary>
/// EF Core migration metadata and model snapshot for <see cref="AddExecutionOutputs"/>.
/// </summary>
[DbContext(typeof(AutoMauiDbContext))]
[Migration("20261219020000_AddExecutionOutputs")]
public partial class AddExecutionOutputs
{
    /// <summary>
    /// Builds the target EF Core model snapshot for this migration.
    /// </summary>
    /// <param name="modelBuilder">The EF Core model builder.</param>
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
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
    }
}
