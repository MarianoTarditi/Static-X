using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropUnusedTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_GymPassPrices_GymPlans_GymId_PlanId",
                table: "GymPassPrices");

            // Plan-specific prices were never read at runtime (only general prices with a null plan are used). A payment that
            // still references one makes this delete fail, so no referenced ledger row is removed silently.
            migrationBuilder.Sql("DELETE FROM [GymPassPrices] WHERE [PlanId] IS NOT NULL;");

            migrationBuilder.DropTable(
                name: "ClassAttendances");

            migrationBuilder.DropTable(
                name: "ClassBookings");

            migrationBuilder.DropTable(
                name: "ClassWaitlistNotices");

            migrationBuilder.DropTable(
                name: "FeeReminderAttempts");

            migrationBuilder.DropTable(
                name: "FeeReminderConsents");

            migrationBuilder.DropTable(
                name: "FeeReminderSchedules");

            migrationBuilder.DropTable(
                name: "GymSetupProgress");

            migrationBuilder.DropTable(
                name: "ReceptionOfflineRecords");

            migrationBuilder.DropTable(
                name: "RoutineAiSuggestions");

            migrationBuilder.DropTable(
                name: "StudentGymPlans");

            migrationBuilder.DropTable(
                name: "WaitlistWhatsAppConsents");

            migrationBuilder.DropTable(
                name: "ClassWaitlistHolds");

            migrationBuilder.DropTable(
                name: "FeeReminderSimulations");

            migrationBuilder.DropTable(
                name: "ReceptionDevices");

            migrationBuilder.DropTable(
                name: "GymPlans");

            migrationBuilder.DropTable(
                name: "ClassWaitlistEntries");

            migrationBuilder.DropTable(
                name: "GymClassSessions");

            migrationBuilder.DropIndex(
                name: "IX_GymPassPrices_GymId_EffectiveFrom",
                table: "GymPassPrices");

            migrationBuilder.DropIndex(
                name: "IX_GymPassPrices_GymId_PlanId_EffectiveFrom",
                table: "GymPassPrices");

            migrationBuilder.DropColumn(
                name: "PlanId",
                table: "GymPassPrices");

            migrationBuilder.CreateIndex(
                name: "IX_GymPassPrices_GymId_EffectiveFrom",
                table: "GymPassPrices",
                columns: new[] { "GymId", "EffectiveFrom" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_GymPassPrices_GymId_EffectiveFrom",
                table: "GymPassPrices");

            migrationBuilder.AddColumn<long>(
                name: "PlanId",
                table: "GymPassPrices",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FeeReminderConsents",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    ChallengeDigest = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    ChallengeExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    GrantedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    MembershipRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProtectedRecipient = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SenderDigest = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeeReminderConsents", x => new { x.AccountId, x.GymId })
                        .Annotation("SqlServer:Clustered", false);
                    table.ForeignKey(
                        name: "FK_FeeReminderConsents_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FeeReminderConsents_GymMemberships_AccountId_GymId",
                        columns: x => new { x.AccountId, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FeeReminderSchedules",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    BeforeEnabled = table.Column<bool>(type: "bit", nullable: false),
                    BeforeTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    DueEnabled = table.Column<bool>(type: "bit", nullable: false),
                    DueTime = table.Column<TimeOnly>(type: "time", nullable: false),
                    OverdueEnabled = table.Column<bool>(type: "bit", nullable: false),
                    OverdueTime = table.Column<TimeOnly>(type: "time", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeeReminderSchedules", x => x.GymId);
                    table.ForeignKey(
                        name: "FK_FeeReminderSchedules_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FeeReminderSimulations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DeliveryStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Phase = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    ScheduledTime = table.Column<TimeOnly>(type: "time", nullable: true),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    StudentName = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeeReminderSimulations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FeeReminderSimulations_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GymClassSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Capacity = table.Column<int>(type: "int", nullable: false),
                    EndsAt = table.Column<long>(type: "bigint", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    IsCancelled = table.Column<bool>(type: "bit", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Room = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    StartsAt = table.Column<long>(type: "bigint", nullable: false),
                    TrainerAccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GymClassSessions", x => x.Id);
                    table.UniqueConstraint("AK_GymClassSessions_GymId_Id", x => new { x.GymId, x.Id });
                    table.CheckConstraint("CK_GymClassSessions_Capacity", "[Capacity] BETWEEN 1 AND 10000");
                    table.CheckConstraint("CK_GymClassSessions_Interval", "[StartsAt] >= 0 AND [EndsAt] <= 3155378975999999999 AND [StartsAt] < [EndsAt]");
                    table.CheckConstraint("CK_GymClassSessions_Revision", "[Revision] <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_GymClassSessions_GymMemberships_TrainerAccountId_GymId",
                        columns: x => new { x.TrainerAccountId, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GymPlans",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ArchivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    WeeklyBookingLimit = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GymPlans", x => x.Id);
                    table.UniqueConstraint("AK_GymPlans_GymId_Id", x => new { x.GymId, x.Id });
                    table.CheckConstraint("CK_GymPlans_WeeklyBookingLimit", "[WeeklyBookingLimit] > 0");
                    table.ForeignKey(
                        name: "FK_GymPlans_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GymSetupProgress",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Step = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GymSetupProgress", x => x.GymId);
                    table.CheckConstraint("CK_GymSetupProgress_Step", "[Step] IN ('Profile', 'Plans', 'Payments', 'Review', 'Completed')");
                    table.ForeignKey(
                        name: "FK_GymSetupProgress_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReceptionDevices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CredentialHash = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    LastContactAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceptionDevices", x => x.Id);
                    table.UniqueConstraint("AK_ReceptionDevices_GymId_Id", x => new { x.GymId, x.Id });
                    table.ForeignKey(
                        name: "FK_ReceptionDevices_Gimnasios_GymId",
                        column: x => x.GymId,
                        principalTable: "Gimnasios",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RoutineAiSuggestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppliedRoutineRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BriefJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DraftJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Generator = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    InputTokens = table.Column<int>(type: "int", nullable: true),
                    Model = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    OutputTokens = table.Column<int>(type: "int", nullable: true),
                    RequestedById = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    State = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoutineAiSuggestions", x => x.Id);
                    table.CheckConstraint("CK_RoutineAiSuggestions_State", "([State] = 1 AND [ResolvedAt] IS NULL AND [AppliedRoutineRevision] IS NULL) OR ([State] = 2 AND [ResolvedAt] IS NOT NULL AND [AppliedRoutineRevision] IS NOT NULL) OR ([State] = 3 AND [ResolvedAt] IS NOT NULL AND [AppliedRoutineRevision] IS NULL)");
                    table.CheckConstraint("CK_RoutineAiSuggestions_Tokens", "([InputTokens] IS NULL OR [InputTokens] >= 0) AND ([OutputTokens] IS NULL OR [OutputTokens] >= 0)");
                    table.ForeignKey(
                        name: "FK_RoutineAiSuggestions_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RoutineAiSuggestions_GymMemberships_RequestedById_GymId",
                        columns: x => new { x.RequestedById, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WaitlistWhatsAppConsents",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ChallengeDigest = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    MembershipRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SenderDigest = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WaitlistWhatsAppConsents", x => new { x.GymId, x.AccountId })
                        .Annotation("SqlServer:Clustered", false);
                    table.CheckConstraint("CK_WaitlistWhatsAppConsents_Digests", "LEN([SenderDigest]) = 64 AND ([ChallengeDigest] IS NULL OR LEN([ChallengeDigest]) = 64)");
                    table.CheckConstraint("CK_WaitlistWhatsAppConsents_Revision", "[MembershipRevision] <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("CK_WaitlistWhatsAppConsents_State", "([ChallengeDigest] IS NOT NULL AND [ExpiresAt] IS NOT NULL AND [VerifiedAt] IS NULL) OR ([ChallengeDigest] IS NULL AND [ExpiresAt] IS NULL AND [VerifiedAt] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_WaitlistWhatsAppConsents_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WaitlistWhatsAppConsents_GymMemberships_AccountId_GymId",
                        columns: x => new { x.AccountId, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FeeReminderAttempts",
                columns: table => new
                {
                    SimulationId = table.Column<long>(type: "bigint", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DeliveryEvidence = table.Column<int>(type: "int", nullable: false),
                    DeliveryReference = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<long>(type: "bigint", nullable: false),
                    ProviderMessageId = table.Column<string>(type: "varchar(512)", unicode: false, maxLength: 512, nullable: true),
                    SenderPhoneNumberId = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    SenderWabaId = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    State = table.Column<int>(type: "int", nullable: false),
                    StatusConflict = table.Column<bool>(type: "bit", nullable: false),
                    StatusMessageId = table.Column<string>(type: "varchar(512)", unicode: false, maxLength: 512, nullable: true),
                    VerificationBinding = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeeReminderAttempts", x => x.SimulationId);
                    table.CheckConstraint("CK_FeeReminderAttempts_Delivery", "([SenderWabaId] IS NULL AND [SenderPhoneNumberId] IS NULL AND [ProviderMessageId] IS NULL AND [StatusMessageId] IS NULL AND [DeliveryEvidence] = 0 AND [StatusConflict] = 0 AND [State] NOT IN (8, 9, 10)) OR ([SenderWabaId] IS NOT NULL AND [SenderWabaId] <> '' AND [SenderPhoneNumberId] IS NOT NULL AND [SenderPhoneNumberId] <> '' AND [StartedAt] IS NOT NULL AND [DeliveryEvidence] BETWEEN 0 AND 15 AND (([StatusMessageId] IS NULL AND [DeliveryEvidence] = 0) OR ([StatusMessageId] IS NOT NULL AND [StatusMessageId] <> '' AND [DeliveryEvidence] > 0)) AND (([State] = 1 AND [CompletedAt] IS NULL AND [ProviderMessageId] IS NULL) OR ([State] = 8 AND [CompletedAt] IS NOT NULL AND [ProviderMessageId] IS NOT NULL AND [ProviderMessageId] <> '') OR ([State] IN (9, 10) AND [CompletedAt] IS NOT NULL AND [ProviderMessageId] IS NULL)))");
                    table.CheckConstraint("CK_FeeReminderAttempts_State", "[State] BETWEEN 0 AND 10");
                    table.ForeignKey(
                        name: "FK_FeeReminderAttempts_FeeReminderSimulations_SimulationId",
                        column: x => x.SimulationId,
                        principalTable: "FeeReminderSimulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClassAttendances",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    MarkedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    MarkedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Present = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassAttendances", x => new { x.GymId, x.ClassId, x.StudentId });
                    table.ForeignKey(
                        name: "FK_ClassAttendances_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendances_GymClassSessions_GymId_ClassId",
                        columns: x => new { x.GymId, x.ClassId },
                        principalTable: "GymClassSessions",
                        principalColumns: new[] { "GymId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassAttendances_GymMemberships_MarkedBy_GymId",
                        columns: x => new { x.MarkedBy, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClassBookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    ReleasedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReservedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassBookings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClassBookings_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassBookings_GymClassSessions_GymId_ClassId",
                        columns: x => new { x.GymId, x.ClassId },
                        principalTable: "GymClassSessions",
                        principalColumns: new[] { "GymId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClassWaitlistEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ClosureReason = table.Column<int>(type: "int", nullable: true),
                    EnqueuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassWaitlistEntries", x => x.Id);
                    table.UniqueConstraint("AK_ClassWaitlistEntries_GymId_ClassId_StudentId_Id", x => new { x.GymId, x.ClassId, x.StudentId, x.Id });
                    table.CheckConstraint("CK_ClassWaitlistEntries_Closure", "([ClosedAt] IS NULL AND [ClosureReason] IS NULL) OR ([ClosedAt] IS NOT NULL AND [ClosureReason] IS NOT NULL AND [ClosureReason] IN (1, 2, 3, 4, 5, 6))");
                    table.CheckConstraint("CK_ClassWaitlistEntries_Sequence", "[Sequence] > 0");
                    table.ForeignKey(
                        name: "FK_ClassWaitlistEntries_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ClassWaitlistEntries_GymClassSessions_GymId_ClassId",
                        columns: x => new { x.GymId, x.ClassId },
                        principalTable: "GymClassSessions",
                        principalColumns: new[] { "GymId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StudentGymPlans",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    PlanId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentGymPlans", x => new { x.GymId, x.StudentId });
                    table.ForeignKey(
                        name: "FK_StudentGymPlans_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentGymPlans_GymPlans_GymId_PlanId",
                        columns: x => new { x.GymId, x.PlanId },
                        principalTable: "GymPlans",
                        principalColumns: new[] { "GymId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReceptionOfflineRecords",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CapturedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Disposition = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: true),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReceivedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    StudentId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceptionOfflineRecords", x => x.Id);
                    table.CheckConstraint("CK_ReceptionOfflineRecords_Kind", "[Kind] IN ('Entry', 'Exit')");
                    table.CheckConstraint("CK_ReceptionOfflineRecords_Review", "([Disposition] IS NULL AND [ReviewedAt] IS NULL AND [ReviewedBy] IS NULL) OR ([Disposition] IS NOT NULL AND [Disposition] IN ('Acknowledged', 'Discarded') AND [ReviewedAt] IS NOT NULL AND [ReviewedBy] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ReceptionOfflineRecords_Alumnos_GymId_StudentId",
                        columns: x => new { x.GymId, x.StudentId },
                        principalTable: "Alumnos",
                        principalColumns: new[] { "GimnasioId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReceptionOfflineRecords_GymMemberships_ReceivedBy_GymId",
                        columns: x => new { x.ReceivedBy, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReceptionOfflineRecords_GymMemberships_ReviewedBy_GymId",
                        columns: x => new { x.ReviewedBy, x.GymId },
                        principalTable: "GymMemberships",
                        principalColumns: new[] { "AccountId", "GymId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReceptionOfflineRecords_ReceptionDevices_GymId_DeviceId",
                        columns: x => new { x.GymId, x.DeviceId },
                        principalTable: "ReceptionDevices",
                        principalColumns: new[] { "GymId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClassWaitlistHolds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClassId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ClosureReason = table.Column<int>(type: "int", nullable: true),
                    EntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassWaitlistHolds", x => x.Id);
                    table.UniqueConstraint("AK_ClassWaitlistHolds_GymId_Id", x => new { x.GymId, x.Id });
                    table.CheckConstraint("CK_ClassWaitlistHolds_Closure", "([ClosedAt] IS NULL AND [ClosureReason] IS NULL) OR ([ClosedAt] IS NOT NULL AND [ClosedAt] >= [IssuedAt] AND [ClosureReason] IS NOT NULL AND [ClosureReason] IN (1, 2, 3, 4))");
                    table.CheckConstraint("CK_ClassWaitlistHolds_Duration", "[ExpiresAt] > [IssuedAt]");
                    table.ForeignKey(
                        name: "FK_ClassWaitlistHolds_ClassWaitlistEntries_GymId_ClassId_StudentId_EntryId",
                        columns: x => new { x.GymId, x.ClassId, x.StudentId, x.EntryId },
                        principalTable: "ClassWaitlistEntries",
                        principalColumns: new[] { "GymId", "ClassId", "StudentId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ClassWaitlistNotices",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DeliveryEvidence = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    DispatchPhoneNumberId = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    DispatchStartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DispatchWabaId = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ProviderMessageId = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    State = table.Column<int>(type: "int", nullable: false),
                    StatusConflict = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    StatusMessageId = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassWaitlistNotices", x => new { x.GymId, x.OfferId });
                    table.CheckConstraint("CK_ClassWaitlistNotices_Attempts", "[Attempts] >= 0 AND [Attempts] <= 3");
                    table.CheckConstraint("CK_ClassWaitlistNotices_Dispatch", "([State] IN (0, 1, 2, 3, 4) AND [DispatchStartedAt] IS NULL AND [ProviderMessageId] IS NULL) OR ([State] IN (5, 6, 7, 8) AND [Attempts] = 1 AND [LeaseId] IS NOT NULL AND [LeaseExpiresAt] IS NULL AND [DispatchStartedAt] IS NOT NULL AND [DispatchStartedAt] >= [CreatedAt] AND (([State] = 5 AND [CompletedAt] IS NULL) OR ([State] IN (6, 7, 8) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [DispatchStartedAt])) AND (([State] = 6 AND [ProviderMessageId] IS NOT NULL AND [ProviderMessageId] <> '') OR ([State] IN (5, 7, 8) AND [ProviderMessageId] IS NULL)))");
                    table.CheckConstraint("CK_ClassWaitlistNotices_State", "([State] = 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL) OR ([State] = 1 AND [Attempts] > 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NOT NULL AND [LeaseExpiresAt] IS NOT NULL AND [LeaseExpiresAt] > [CreatedAt]) OR ([State] IN (2, 3, 4) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [CreatedAt] AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL) OR [State] IN (5, 6, 7, 8)");
                    table.CheckConstraint("CK_ClassWaitlistNotices_Status", "([DispatchWabaId] IS NULL AND [DispatchPhoneNumberId] IS NULL AND [StatusMessageId] IS NULL AND [DeliveryEvidence] = 0 AND [StatusConflict] = 0) OR ([DispatchWabaId] IS NOT NULL AND [DispatchWabaId] <> '' AND [DispatchPhoneNumberId] IS NOT NULL AND [DispatchPhoneNumberId] <> '' AND [DispatchStartedAt] IS NOT NULL AND [LeaseId] IS NOT NULL AND [DeliveryEvidence] BETWEEN 0 AND 15 AND (([StatusMessageId] IS NULL AND [DeliveryEvidence] = 0) OR ([StatusMessageId] IS NOT NULL AND [StatusMessageId] <> '' AND [DeliveryEvidence] > 0)))");
                    table.CheckConstraint("CK_ClassWaitlistNotices_Time", "[NextAttemptAt] >= [CreatedAt]");
                    table.ForeignKey(
                        name: "FK_ClassWaitlistNotices_ClassWaitlistHolds_GymId_OfferId",
                        columns: x => new { x.GymId, x.OfferId },
                        principalTable: "ClassWaitlistHolds",
                        principalColumns: new[] { "GymId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GymPassPrices_GymId_EffectiveFrom",
                table: "GymPassPrices",
                columns: new[] { "GymId", "EffectiveFrom" },
                unique: true,
                filter: "[PlanId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GymPassPrices_GymId_PlanId_EffectiveFrom",
                table: "GymPassPrices",
                columns: new[] { "GymId", "PlanId", "EffectiveFrom" },
                unique: true,
                filter: "[PlanId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendances_GymId_StudentId",
                table: "ClassAttendances",
                columns: new[] { "GymId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassAttendances_MarkedBy_GymId",
                table: "ClassAttendances",
                columns: new[] { "MarkedBy", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassBookings_GymId_ClassId_StudentId",
                table: "ClassBookings",
                columns: new[] { "GymId", "ClassId", "StudentId" },
                unique: true,
                filter: "[ReleasedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ClassBookings_GymId_StudentId",
                table: "ClassBookings",
                columns: new[] { "GymId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistEntries_GymId_ClassId_ClosedAt_Sequence",
                table: "ClassWaitlistEntries",
                columns: new[] { "GymId", "ClassId", "ClosedAt", "Sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistEntries_GymId_ClassId_Sequence",
                table: "ClassWaitlistEntries",
                columns: new[] { "GymId", "ClassId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistEntries_GymId_ClassId_StudentId",
                table: "ClassWaitlistEntries",
                columns: new[] { "GymId", "ClassId", "StudentId" },
                unique: true,
                filter: "[ClosedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistEntries_GymId_StudentId",
                table: "ClassWaitlistEntries",
                columns: new[] { "GymId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistHolds_EntryId",
                table: "ClassWaitlistHolds",
                column: "EntryId",
                unique: true,
                filter: "[ClosedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistHolds_GymId_ClassId_StudentId",
                table: "ClassWaitlistHolds",
                columns: new[] { "GymId", "ClassId", "StudentId" },
                unique: true,
                filter: "[ClosedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistHolds_GymId_ClassId_StudentId_EntryId",
                table: "ClassWaitlistHolds",
                columns: new[] { "GymId", "ClassId", "StudentId", "EntryId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistHolds_GymId_ExpiresAt_Id",
                table: "ClassWaitlistHolds",
                columns: new[] { "GymId", "ExpiresAt", "Id" },
                filter: "[ClosedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistNotices_DispatchWabaId_DispatchPhoneNumberId_StatusMessageId",
                table: "ClassWaitlistNotices",
                columns: new[] { "DispatchWabaId", "DispatchPhoneNumberId", "StatusMessageId" },
                unique: true,
                filter: "[StatusMessageId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistNotices_GymId_State_NextAttemptAt_OfferId",
                table: "ClassWaitlistNotices",
                columns: new[] { "GymId", "State", "NextAttemptAt", "OfferId" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassWaitlistNotices_LeaseId",
                table: "ClassWaitlistNotices",
                column: "LeaseId",
                unique: true,
                filter: "[DispatchWabaId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderAttempts_DeliveryReference",
                table: "FeeReminderAttempts",
                column: "DeliveryReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderAttempts_SenderWabaId_SenderPhoneNumberId_StatusMessageId",
                table: "FeeReminderAttempts",
                columns: new[] { "SenderWabaId", "SenderPhoneNumberId", "StatusMessageId" },
                unique: true,
                filter: "[StatusMessageId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderAttempts_State_SimulationId",
                table: "FeeReminderAttempts",
                columns: new[] { "State", "SimulationId" });

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderConsents_GymId_ChallengeDigest",
                table: "FeeReminderConsents",
                columns: new[] { "GymId", "ChallengeDigest" },
                unique: true,
                filter: "[ChallengeDigest] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderConsents_GymId_StudentId",
                table: "FeeReminderConsents",
                columns: new[] { "GymId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderSimulations_GymId_BusinessDate_Phase_StudentId",
                table: "FeeReminderSimulations",
                columns: new[] { "GymId", "BusinessDate", "Phase", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderSimulations_GymId_Id",
                table: "FeeReminderSimulations",
                columns: new[] { "GymId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FeeReminderSimulations_GymId_StudentId",
                table: "FeeReminderSimulations",
                columns: new[] { "GymId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_GymClassSessions_TrainerAccountId_GymId_IsCancelled_StartsAt",
                table: "GymClassSessions",
                columns: new[] { "TrainerAccountId", "GymId", "IsCancelled", "StartsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionDevices_GymId_Id",
                table: "ReceptionDevices",
                columns: new[] { "GymId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionOfflineRecords_GymId_DeviceId_EventId",
                table: "ReceptionOfflineRecords",
                columns: new[] { "GymId", "DeviceId", "EventId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionOfflineRecords_GymId_Id",
                table: "ReceptionOfflineRecords",
                columns: new[] { "GymId", "Id" },
                filter: "[Disposition] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionOfflineRecords_GymId_StudentId",
                table: "ReceptionOfflineRecords",
                columns: new[] { "GymId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionOfflineRecords_ReceivedBy_GymId",
                table: "ReceptionOfflineRecords",
                columns: new[] { "ReceivedBy", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceptionOfflineRecords_ReviewedBy_GymId",
                table: "ReceptionOfflineRecords",
                columns: new[] { "ReviewedBy", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_RoutineAiSuggestions_GymId_StudentId_CreatedAt",
                table: "RoutineAiSuggestions",
                columns: new[] { "GymId", "StudentId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RoutineAiSuggestions_RequestedById_GymId",
                table: "RoutineAiSuggestions",
                columns: new[] { "RequestedById", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentGymPlans_GymId_PlanId",
                table: "StudentGymPlans",
                columns: new[] { "GymId", "PlanId" });

            migrationBuilder.CreateIndex(
                name: "IX_WaitlistWhatsAppConsents_AccountId_GymId",
                table: "WaitlistWhatsAppConsents",
                columns: new[] { "AccountId", "GymId" });

            migrationBuilder.CreateIndex(
                name: "IX_WaitlistWhatsAppConsents_ChallengeDigest",
                table: "WaitlistWhatsAppConsents",
                column: "ChallengeDigest",
                unique: true,
                filter: "[ChallengeDigest] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WaitlistWhatsAppConsents_GymId_StudentId",
                table: "WaitlistWhatsAppConsents",
                columns: new[] { "GymId", "StudentId" });

            migrationBuilder.AddForeignKey(
                name: "FK_GymPassPrices_GymPlans_GymId_PlanId",
                table: "GymPassPrices",
                columns: new[] { "GymId", "PlanId" },
                principalTable: "GymPlans",
                principalColumns: new[] { "GymId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
