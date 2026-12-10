using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReceptionOfflineRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_ReceptionDevices_GymId_Id",
                table: "ReceptionDevices",
                columns: new[] { "GymId", "Id" });

            migrationBuilder.CreateTable(
                name: "ReceptionOfflineRecords",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GymId = table.Column<int>(type: "int", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    CapturedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReceivedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Disposition = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReceptionOfflineRecords");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ReceptionDevices_GymId_Id",
                table: "ReceptionDevices");
        }
    }
}
