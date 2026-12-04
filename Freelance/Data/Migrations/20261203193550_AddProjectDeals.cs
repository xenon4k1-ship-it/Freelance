using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Freelance.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectDeals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Projects_CustomerId",
                table: "Projects");

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                table: "Projects",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Legacy");

            migrationBuilder.AddColumn<Guid>(
                name: "PublicationRequestId",
                table: "Projects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Rating",
                table: "Projects",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BalanceMovements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    ProjectId = table.Column<int>(type: "integer", nullable: true),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BalanceMovements", x => x.Id);
                    table.CheckConstraint("CK_BalanceMovements_Amount", "(\"Kind\" IN ('Reservation', 'Withdrawal') AND \"Amount\" < 0 OR \"Kind\" IN ('Payout', 'Refund') AND \"Amount\" > 0)\nAND (\"Kind\" = 'Withdrawal' AND \"RequestId\" IS NOT NULL AND \"ProjectId\" IS NULL\nOR \"Kind\" <> 'Withdrawal' AND \"RequestId\" IS NULL AND \"ProjectId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_BalanceMovements_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BalanceMovements_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProjectMessages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    SenderId = table.Column<int>(type: "integer", nullable: false),
                    Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectMessages_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProjectMessages_Users_SenderId",
                        column: x => x.SenderId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubmissionAttachments",
                columns: table => new
                {
                    SubmissionId = table.Column<int>(type: "integer", nullable: false),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    Data = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubmissionAttachments", x => x.SubmissionId);
                    table.ForeignKey(
                        name: "FK_SubmissionAttachments_ProjectSubmissions_SubmissionId",
                        column: x => x.SubmissionId,
                        principalTable: "ProjectSubmissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Projects_CustomerId_PublicationRequestId",
                table: "Projects",
                columns: new[] { "CustomerId", "PublicationRequestId" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Projects_Rating",
                table: "Projects",
                sql: "\"Rating\" BETWEEN 1 AND 5 AND \"ContractorId\" IS NOT NULL AND \"Status\" = 'Completed' OR \"Rating\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_BalanceMovements_ProjectId_Kind",
                table: "BalanceMovements",
                columns: new[] { "ProjectId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BalanceMovements_UserId_Id",
                table: "BalanceMovements",
                columns: new[] { "UserId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_BalanceMovements_UserId_RequestId",
                table: "BalanceMovements",
                columns: new[] { "UserId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMessages_ProjectId_Id",
                table: "ProjectMessages",
                columns: new[] { "ProjectId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMessages_SenderId",
                table: "ProjectMessages",
                column: "SenderId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BalanceMovements");

            migrationBuilder.DropTable(
                name: "ProjectMessages");

            migrationBuilder.DropTable(
                name: "SubmissionAttachments");

            migrationBuilder.DropIndex(
                name: "IX_Projects_CustomerId_PublicationRequestId",
                table: "Projects");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Projects_Rating",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "PublicationRequestId",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "Rating",
                table: "Projects");

            migrationBuilder.CreateIndex(
                name: "IX_Projects_CustomerId",
                table: "Projects",
                column: "CustomerId");
        }
    }
}
