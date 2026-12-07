using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddWaitlistWhatsAppConsent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WaitlistWhatsAppConsents",
                columns: table => new
                {
                    GymId = table.Column<int>(type: "int", nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    MembershipRevision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SenderDigest = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false),
                    ChallengeDigest = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("The AddWaitlistWhatsAppConsent migration is forward-only.");
        }
    }
}
