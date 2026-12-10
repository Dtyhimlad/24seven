using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CalendarIT.Migrations.Sqlite.Migrations
{
    public partial class SharedCalendarGrants : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CalendarShares",
                columns: table => new
                {
                    CalendarId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CanEdit = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CalendarShares", x => new { x.CalendarId, x.UserId });
                    table.ForeignKey("FK_CalendarShares_Calendars_CalendarId", x => x.CalendarId,
                        "Calendars", "Id", onDelete: ReferentialAction.Cascade);
                    table.ForeignKey("FK_CalendarShares_AspNetUsers_UserId", x => x.UserId,
                        "AspNetUsers", "Id", onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex("IX_CalendarShares_UserId", "CalendarShares", "UserId");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable("CalendarShares");
        }
    }
}
