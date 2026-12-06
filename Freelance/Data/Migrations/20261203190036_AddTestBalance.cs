using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Freelance.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTestBalance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO "Categories" ("Id", "Name")
                VALUES (1, 'Веб-разработка'), (2, 'Дизайн'), (3, 'Тексты')
                ON CONFLICT ("Id") DO NOTHING;
                """);

            migrationBuilder.CreateTable(
                name: "BalanceTopUps",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BalanceTopUps", x => x.Id);
                    table.CheckConstraint("CK_BalanceTopUps_Amount", "\"Amount\" >= 0.01 AND \"Amount\" <= 1000000");
                    table.ForeignKey(
                        name: "FK_BalanceTopUps_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BalanceTopUps_UserId_Id",
                table: "BalanceTopUps",
                columns: new[] { "UserId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_BalanceTopUps_UserId_RequestId",
                table: "BalanceTopUps",
                columns: new[] { "UserId", "RequestId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BalanceTopUps");
        }
    }
}
