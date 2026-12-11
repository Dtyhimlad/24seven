using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CalendarIT.Migrations.Sqlite.Migrations
{
    public partial class OutlookSourceKeys : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OutlookSourceKey", table: "Events", type: "TEXT", maxLength: 64, nullable: true);
            migrationBuilder.CreateIndex(name: "IX_Events_OutlookSourceKey", table: "Events",
                column: "OutlookSourceKey", unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Events_OutlookSourceKey", table: "Events");
            migrationBuilder.DropColumn(name: "OutlookSourceKey", table: "Events");
        }
    }
}
