using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DAL.Migrations;

/// <summary>Adds exact-attempt status evidence without adopting or fencing historical dispatches; unapplied draft.</summary>
[DbContext(typeof(StaticXDbContext))]
[Migration("20261208010000_AddClassWaitlistDispatchStatus")]
public sealed class AddClassWaitlistDispatchStatus : AddWaitlistWhatsAppConsent
{
    private const string StatusCheck = "([DispatchWabaId] IS NULL AND [DispatchPhoneNumberId] IS NULL AND [StatusMessageId] IS NULL AND [DeliveryEvidence] = 0 AND [StatusConflict] = 0) OR ([DispatchWabaId] IS NOT NULL AND [DispatchWabaId] <> '' AND [DispatchPhoneNumberId] IS NOT NULL AND [DispatchPhoneNumberId] <> '' AND [DispatchStartedAt] IS NOT NULL AND [LeaseId] IS NOT NULL AND [DeliveryEvidence] BETWEEN 0 AND 15 AND (([StatusMessageId] IS NULL AND [DeliveryEvidence] = 0) OR ([StatusMessageId] IS NOT NULL AND [StatusMessageId] <> '' AND [DeliveryEvidence] > 0)))";
    private const string StateCheck = "([State] = 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL) OR ([State] = 1 AND [Attempts] > 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NOT NULL AND [LeaseExpiresAt] IS NOT NULL AND [LeaseExpiresAt] > [CreatedAt]) OR ([State] IN (2, 3, 4) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [CreatedAt] AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL) OR [State] IN (5, 6, 7, 8)";
    private const string DispatchCheck = "([State] IN (0, 1, 2, 3, 4) AND [DispatchStartedAt] IS NULL AND [ProviderMessageId] IS NULL) OR ([State] IN (5, 6, 7, 8) AND [Attempts] = 1 AND [LeaseId] IS NOT NULL AND [LeaseExpiresAt] IS NULL AND [DispatchStartedAt] IS NOT NULL AND [DispatchStartedAt] >= [CreatedAt] AND (([State] = 5 AND [CompletedAt] IS NULL) OR ([State] IN (6, 7, 8) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [DispatchStartedAt])) AND (([State] = 6 AND [ProviderMessageId] IS NOT NULL AND [ProviderMessageId] <> '') OR ([State] IN (5, 7, 8) AND [ProviderMessageId] IS NULL)))";

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("DispatchWabaId", "ClassWaitlistNotices", type: "nvarchar(32)", maxLength: 32, nullable: true);
        migrationBuilder.AddColumn<string>("DispatchPhoneNumberId", "ClassWaitlistNotices", type: "nvarchar(32)", maxLength: 32, nullable: true);
        migrationBuilder.AddColumn<string>("StatusMessageId", "ClassWaitlistNotices", type: "nvarchar(512)", maxLength: 512, nullable: true);
        migrationBuilder.AddColumn<int>("DeliveryEvidence", "ClassWaitlistNotices", type: "int", nullable: false, defaultValue: 0);
        migrationBuilder.AddColumn<bool>("StatusConflict", "ClassWaitlistNotices", type: "bit", nullable: false, defaultValue: false);
        migrationBuilder.AddCheckConstraint("CK_ClassWaitlistNotices_Status", "ClassWaitlistNotices", StatusCheck);
        migrationBuilder.CreateIndex("IX_ClassWaitlistNotices_LeaseId", "ClassWaitlistNotices", "LeaseId", unique: true,
            filter: "[DispatchWabaId] IS NOT NULL");
        migrationBuilder.CreateIndex("IX_ClassWaitlistNotices_DispatchWabaId_DispatchPhoneNumberId_StatusMessageId", "ClassWaitlistNotices",
            new[] { "DispatchWabaId", "DispatchPhoneNumberId", "StatusMessageId" }, unique: true, filter: "[StatusMessageId] IS NOT NULL");
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        // T8 is sealed. Reproduce its frozen additions over T5 rather than using current runtime configuration.
        base.BuildTargetModel(modelBuilder);
        modelBuilder.Entity("DAL.ClassWaitlistNotice", notice =>
        {
            notice.Property<DateTimeOffset?>("DispatchStartedAt").HasColumnType("datetimeoffset");
            notice.Property<string>("ProviderMessageId").HasMaxLength(512).HasColumnType("nvarchar(512)");
            notice.Property<string>("DispatchWabaId").HasMaxLength(32).HasColumnType("nvarchar(32)");
            notice.Property<string>("DispatchPhoneNumberId").HasMaxLength(32).HasColumnType("nvarchar(32)");
            notice.Property<string>("StatusMessageId").HasMaxLength(512).HasColumnType("nvarchar(512)");
            notice.Property<int>("DeliveryEvidence").HasColumnType("int").HasDefaultValue(0);
            notice.Property<bool>("StatusConflict").HasColumnType("bit").HasDefaultValue(false);
            notice.HasIndex("LeaseId").IsUnique().HasFilter("[DispatchWabaId] IS NOT NULL");
            notice.HasIndex("DispatchWabaId", "DispatchPhoneNumberId", "StatusMessageId").IsUnique().HasFilter("[StatusMessageId] IS NOT NULL");
            notice.ToTable("ClassWaitlistNotices", table =>
            {
                table.HasCheckConstraint("CK_ClassWaitlistNotices_State", StateCheck);
                table.HasCheckConstraint("CK_ClassWaitlistNotices_Dispatch", DispatchCheck);
                table.HasCheckConstraint("CK_ClassWaitlistNotices_Status", StatusCheck);
            });
        });
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The AddClassWaitlistDispatchStatus migration is forward-only.");
}
