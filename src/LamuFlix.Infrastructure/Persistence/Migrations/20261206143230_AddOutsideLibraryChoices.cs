using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LamuFlix.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutsideLibraryChoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "outside_library_choices",
                columns: table => new
                {
                    tmdb_id = table.Column<int>(type: "integer", nullable: false),
                    choice = table.Column<string>(type: "varchar(32)", nullable: false),
                    title = table.Column<string>(type: "text", nullable: true),
                    release_year = table.Column<int>(type: "integer", nullable: true),
                    poster_path = table.Column<string>(type: "text", nullable: true),
                    recorded_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outside_library_choices", x => x.tmdb_id);
                    table.CheckConstraint("ck_outside_library_choices_choice", "choice in ('liked', 'watched', 'not-interested')");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outside_library_choices");
        }
    }
}
