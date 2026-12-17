using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudyGraph.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDeadlineNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "deadline_notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TaskId = table.Column<Guid>(type: "uuid", nullable: false),
                    DueAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_deadline_notifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_deadline_notifications_study_tasks_TaskId",
                        column: x => x.TaskId,
                        principalTable: "study_tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_deadline_notifications_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_notification_settings",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeadlineRemindersEnabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_notification_settings", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_user_notification_settings_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_deadline_notifications_TaskId",
                table: "deadline_notifications",
                column: "TaskId");

            migrationBuilder.CreateIndex(
                name: "IX_deadline_notifications_UserId_CreatedAt",
                table: "deadline_notifications",
                columns: new[] { "UserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_deadline_notifications_UserId_TaskId_DueAt",
                table: "deadline_notifications",
                columns: new[] { "UserId", "TaskId", "DueAt" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "deadline_notifications");

            migrationBuilder.DropTable(
                name: "user_notification_settings");
        }
    }
}
