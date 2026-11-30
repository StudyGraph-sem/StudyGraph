using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudyGraph.Infrastructure.Persistence.Migrations
{
    public partial class AddNoteTopicForeignKey : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "FK_notes_topics_TopicId",
                table: "notes",
                column: "TopicId",
                principalTable: "topics",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_notes_topics_TopicId",
                table: "notes");
        }
    }
}
