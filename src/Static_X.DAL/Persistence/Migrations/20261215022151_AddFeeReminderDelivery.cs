using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFeeReminderDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeliveryEvidence",
                table: "FeeReminderAttempts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Existing attempts receive distinct random references before the column becomes required; no delivery facts are inferred.
            migrationBuilder.AddColumn<Guid>(
                name: "DeliveryReference",
                table: "FeeReminderAttempts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql("UPDATE [FeeReminderAttempts] SET [DeliveryReference] = NEWID() WHERE [DeliveryReference] IS NULL;");

            migrationBuilder.AlterColumn<Guid>(
                name: "DeliveryReference",
                table: "FeeReminderAttempts",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderMessageId",
                table: "FeeReminderAttempts",
                type: "varchar(512)",
                unicode: false,
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SenderPhoneNumberId",
                table: "FeeReminderAttempts",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SenderWabaId",
                table: "FeeReminderAttempts",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "StatusConflict",
                table: "FeeReminderAttempts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "StatusMessageId",
                table: "FeeReminderAttempts",
                type: "varchar(512)",
                unicode: false,
                maxLength: 512,
                nullable: true);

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

            migrationBuilder.AddCheckConstraint(
                name: "CK_FeeReminderAttempts_Delivery",
                table: "FeeReminderAttempts",
                sql: "([SenderWabaId] IS NULL AND [SenderPhoneNumberId] IS NULL AND [ProviderMessageId] IS NULL AND [StatusMessageId] IS NULL AND [DeliveryEvidence] = 0 AND [StatusConflict] = 0 AND [State] NOT IN (8, 9, 10)) OR ([SenderWabaId] IS NOT NULL AND [SenderWabaId] <> '' AND [SenderPhoneNumberId] IS NOT NULL AND [SenderPhoneNumberId] <> '' AND [StartedAt] IS NOT NULL AND [DeliveryEvidence] BETWEEN 0 AND 15 AND (([StatusMessageId] IS NULL AND [DeliveryEvidence] = 0) OR ([StatusMessageId] IS NOT NULL AND [StatusMessageId] <> '' AND [DeliveryEvidence] > 0)) AND (([State] = 1 AND [CompletedAt] IS NULL AND [ProviderMessageId] IS NULL) OR ([State] = 8 AND [CompletedAt] IS NOT NULL AND [ProviderMessageId] IS NOT NULL AND [ProviderMessageId] <> '') OR ([State] IN (9, 10) AND [CompletedAt] IS NOT NULL AND [ProviderMessageId] IS NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FeeReminderAttempts_State",
                table: "FeeReminderAttempts",
                sql: "[State] BETWEEN 0 AND 10");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rollback would discard provider evidence of real sends; refuse it once any real dispatch exists.
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [FeeReminderAttempts] WHERE [SenderWabaId] IS NOT NULL OR [State] > 7) " +
                "THROW 51000, 'AddFeeReminderDelivery rollback refused: real reminder delivery facts exist.', 1;");

            migrationBuilder.DropIndex(
                name: "IX_FeeReminderAttempts_DeliveryReference",
                table: "FeeReminderAttempts");

            migrationBuilder.DropIndex(
                name: "IX_FeeReminderAttempts_SenderWabaId_SenderPhoneNumberId_StatusMessageId",
                table: "FeeReminderAttempts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FeeReminderAttempts_Delivery",
                table: "FeeReminderAttempts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FeeReminderAttempts_State",
                table: "FeeReminderAttempts");

            migrationBuilder.DropColumn(
                name: "DeliveryEvidence",
                table: "FeeReminderAttempts");

            migrationBuilder.DropColumn(
                name: "DeliveryReference",
                table: "FeeReminderAttempts");

            migrationBuilder.DropColumn(
                name: "ProviderMessageId",
                table: "FeeReminderAttempts");

            migrationBuilder.DropColumn(
                name: "SenderPhoneNumberId",
                table: "FeeReminderAttempts");

            migrationBuilder.DropColumn(
                name: "SenderWabaId",
                table: "FeeReminderAttempts");

            migrationBuilder.DropColumn(
                name: "StatusConflict",
                table: "FeeReminderAttempts");

            migrationBuilder.DropColumn(
                name: "StatusMessageId",
                table: "FeeReminderAttempts");
        }
    }
}
