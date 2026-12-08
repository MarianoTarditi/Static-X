using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DAL.Migrations;

/// <summary>Adds contact-free dispatch evidence without changing or backfilling prior notices; unapplied draft.</summary>
[DbContext(typeof(StaticXDbContext))]
[Migration("20261208000000_AddClassWaitlistDispatch")]
public sealed class AddClassWaitlistDispatch : AddWaitlistWhatsAppConsent
{
    // Reuse only the frozen T5 target-model method, never its Up/Down or current runtime model.
    private const string StateCheck = "([State] = 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL) OR ([State] = 1 AND [Attempts] > 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NOT NULL AND [LeaseExpiresAt] IS NOT NULL AND [LeaseExpiresAt] > [CreatedAt]) OR ([State] IN (2, 3, 4) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [CreatedAt] AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL) OR [State] IN (5, 6, 7, 8)";
    private const string DispatchCheck = "([State] IN (0, 1, 2, 3, 4) AND [DispatchStartedAt] IS NULL AND [ProviderMessageId] IS NULL) OR ([State] IN (5, 6, 7, 8) AND [Attempts] = 1 AND [LeaseId] IS NOT NULL AND [LeaseExpiresAt] IS NULL AND [DispatchStartedAt] IS NOT NULL AND [DispatchStartedAt] >= [CreatedAt] AND (([State] = 5 AND [CompletedAt] IS NULL) OR ([State] IN (6, 7, 8) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [DispatchStartedAt])) AND (([State] = 6 AND [ProviderMessageId] IS NOT NULL AND [ProviderMessageId] <> '') OR ([State] IN (5, 7, 8) AND [ProviderMessageId] IS NULL)))";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_ClassWaitlistNotices_State", "ClassWaitlistNotices");
        migrationBuilder.AddColumn<DateTimeOffset>("DispatchStartedAt", "ClassWaitlistNotices", type: "datetimeoffset", nullable: true);
        migrationBuilder.AddColumn<string>("ProviderMessageId", "ClassWaitlistNotices", type: "nvarchar(512)", maxLength: 512, nullable: true);
        migrationBuilder.AddCheckConstraint("CK_ClassWaitlistNotices_State", "ClassWaitlistNotices", StateCheck);
        migrationBuilder.AddCheckConstraint("CK_ClassWaitlistNotices_Dispatch", "ClassWaitlistNotices", DispatchCheck);
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        base.BuildTargetModel(modelBuilder);
        modelBuilder.Entity("DAL.ClassWaitlistNotice", notice =>
        {
            notice.Property<DateTimeOffset?>("DispatchStartedAt").HasColumnType("datetimeoffset");
            notice.Property<string>("ProviderMessageId").HasMaxLength(512).HasColumnType("nvarchar(512)");
            notice.ToTable("ClassWaitlistNotices", table =>
            {
                table.HasCheckConstraint("CK_ClassWaitlistNotices_State", StateCheck);
                table.HasCheckConstraint("CK_ClassWaitlistNotices_Dispatch", DispatchCheck);
            });
        });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The AddClassWaitlistDispatch migration is forward-only.");
}
