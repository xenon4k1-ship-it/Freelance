using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Freelance.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformCommission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PlatformCommission",
                table: "Projects",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Projects_PlatformCommission",
                table: "Projects",
                sql: "\"PlatformCommission\" = 0 OR (\"PlatformCommission\" > 0 AND \"PlatformCommission\" < \"Budget\")");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Projects_PlatformCommission",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "PlatformCommission",
                table: "Projects");
        }
    }
}
