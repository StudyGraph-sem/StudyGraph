using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace StudyGraph.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129150000_AddTopicLevel")]
public sealed class AddTopicLevel : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "level", table: "topics", type: "integer", nullable: true);
        migrationBuilder.AddCheckConstraint(name: "ck_topics_level", table: "topics", sql: "level IS NULL OR level >= 1");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "ck_topics_level", table: "topics");
        migrationBuilder.DropColumn(name: "level", table: "topics");
    }
}
