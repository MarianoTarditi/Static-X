using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Static_X.DAL.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRoutineExerciseVideo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "VideoId",
                table: "StudentRoutineExercises",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudentRoutineExercises_VideoId",
                table: "StudentRoutineExercises",
                column: "VideoId");

            migrationBuilder.AddForeignKey(
                name: "FK_StudentRoutineExercises_LibraryVideos_VideoId",
                table: "StudentRoutineExercises",
                column: "VideoId",
                principalTable: "LibraryVideos",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudentRoutineExercises_LibraryVideos_VideoId",
                table: "StudentRoutineExercises");

            migrationBuilder.DropIndex(
                name: "IX_StudentRoutineExercises_VideoId",
                table: "StudentRoutineExercises");

            migrationBuilder.DropColumn(
                name: "VideoId",
                table: "StudentRoutineExercises");
        }
    }
}
