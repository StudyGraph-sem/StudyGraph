using System;
using Microsoft.EntityFrameworkCore.Migrations;
using StudyGraph.Domain.Entities.Graph;

#nullable disable

namespace StudyGraph.Infrastructure.Persistence.Migrations
{
    public partial class AddGraphTables : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:subject_visibility", "private,public,unlisted");

            migrationBuilder.CreateTable(
                name: "subjects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    visibility = table.Column<SubjectVisibility>(type: "subject_visibility", nullable: false),
                    share_token = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_subjects", x => x.id);
                    table.ForeignKey(
                        name: "FK_subjects_users_owner_user_id",
                        column: x => x.owner_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "roadmaps",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roadmaps", x => x.id);
                    table.ForeignKey(
                        name: "FK_roadmaps_subjects_subject_id",
                        column: x => x.subject_id,
                        principalTable: "subjects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "topics",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    roadmap_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    study_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    importance_weight = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                    position_x = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    position_y = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_topics", x => x.id);
                    table.UniqueConstraint("AK_topics_roadmap_id_id", x => new { x.roadmap_id, x.id });
                    table.CheckConstraint("ck_topics_importance_weight", "importance_weight > 0");
                    table.CheckConstraint("ck_topics_study_status", "study_status IN ('not_started', 'in_progress', 'completed')");
                    table.ForeignKey(
                        name: "FK_topics_roadmaps_roadmap_id",
                        column: x => x.roadmap_id,
                        principalTable: "roadmaps",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "topic_dependencies",
                columns: table => new
                {
                    topic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    prerequisite_topic_id = table.Column<Guid>(type: "uuid", nullable: false),
                    roadmap_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_topic_dependencies", x => new { x.topic_id, x.prerequisite_topic_id });
                    table.CheckConstraint("ck_topic_dependencies_distinct", "topic_id <> prerequisite_topic_id");
                    table.ForeignKey(
                        name: "FK_topic_dependencies_topics_roadmap_id_prerequisite_topic_id",
                        columns: x => new { x.roadmap_id, x.prerequisite_topic_id },
                        principalTable: "topics",
                        principalColumns: new[] { "roadmap_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_topic_dependencies_topics_roadmap_id_topic_id",
                        columns: x => new { x.roadmap_id, x.topic_id },
                        principalTable: "topics",
                        principalColumns: new[] { "roadmap_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_roadmaps_subject_id",
                table: "roadmaps",
                column: "subject_id");

            migrationBuilder.CreateIndex(
                name: "IX_subjects_owner_user_id",
                table: "subjects",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_subjects_share_token",
                table: "subjects",
                column: "share_token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_topic_dependencies_roadmap_id_prerequisite_topic_id",
                table: "topic_dependencies",
                columns: new[] { "roadmap_id", "prerequisite_topic_id" });

            migrationBuilder.CreateIndex(
                name: "IX_topic_dependencies_roadmap_id_topic_id",
                table: "topic_dependencies",
                columns: new[] { "roadmap_id", "topic_id" });

            migrationBuilder.CreateIndex(
                name: "IX_topic_dependencies_topic_id",
                table: "topic_dependencies",
                column: "topic_id",
                unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "topic_dependencies");

            migrationBuilder.DropTable(
                name: "topics");

            migrationBuilder.DropTable(
                name: "roadmaps");

            migrationBuilder.DropTable(
                name: "subjects");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:Enum:subject_visibility", "private,public,unlisted");
        }
    }
}
