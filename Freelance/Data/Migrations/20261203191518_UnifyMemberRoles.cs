using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Freelance.Data.Migrations
{
    /// <inheritdoc />
    public partial class UnifyMemberRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "Users"
                SET "Role" = 'Member'
                WHERE "Role" IN ('Customer', 'Contractor');
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Users_Role",
                table: "Users",
                sql: "\"Role\" IN ('Member', 'Administrator')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new System.NotSupportedException(
                "The previous account roles cannot be inferred. Restore the database backup to roll back.");
        }
    }
}
