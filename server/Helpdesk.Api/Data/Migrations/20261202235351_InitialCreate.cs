using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Helpdesk.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261202235351_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "helpdesk");

        migrationBuilder.CreateTable(
            name: "DataProtectionKeys",
            schema: "helpdesk",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                FriendlyName = table.Column<string>(type: "text", nullable: true),
                Xml = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DataProtectionKeys", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Users",
            schema: "helpdesk",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                PasswordHash = table.Column<string>(type: "text", nullable: false),
                Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Tickets",
            schema: "helpdesk",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                Description = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                Category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                CreatedById = table.Column<int>(type: "integer", nullable: false),
                AssigneeId = table.Column<int>(type: "integer", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                DueAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Tickets", x => x.Id);
                table.ForeignKey(
                    name: "FK_Tickets_Users_AssigneeId",
                    column: x => x.AssigneeId,
                    principalSchema: "helpdesk",
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Tickets_Users_CreatedById",
                    column: x => x.CreatedById,
                    principalSchema: "helpdesk",
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Comments",
            schema: "helpdesk",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TicketId = table.Column<int>(type: "integer", nullable: false),
                AuthorId = table.Column<int>(type: "integer", nullable: false),
                Body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                IsInternal = table.Column<bool>(type: "boolean", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Comments", x => x.Id);
                table.ForeignKey(
                    name: "FK_Comments_Tickets_TicketId",
                    column: x => x.TicketId,
                    principalSchema: "helpdesk",
                    principalTable: "Tickets",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Comments_Users_AuthorId",
                    column: x => x.AuthorId,
                    principalSchema: "helpdesk",
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "TicketEvents",
            schema: "helpdesk",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TicketId = table.Column<int>(type: "integer", nullable: false),
                ActorId = table.Column<int>(type: "integer", nullable: false),
                Field = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                OldValue = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                NewValue = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TicketEvents", x => x.Id);
                table.ForeignKey(
                    name: "FK_TicketEvents_Tickets_TicketId",
                    column: x => x.TicketId,
                    principalSchema: "helpdesk",
                    principalTable: "Tickets",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_TicketEvents_Users_ActorId",
                    column: x => x.ActorId,
                    principalSchema: "helpdesk",
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Comments_AuthorId",
            schema: "helpdesk",
            table: "Comments",
            column: "AuthorId");

        migrationBuilder.CreateIndex(
            name: "IX_Comments_TicketId",
            schema: "helpdesk",
            table: "Comments",
            column: "TicketId");

        migrationBuilder.CreateIndex(
            name: "IX_TicketEvents_ActorId",
            schema: "helpdesk",
            table: "TicketEvents",
            column: "ActorId");

        migrationBuilder.CreateIndex(
            name: "IX_TicketEvents_TicketId",
            schema: "helpdesk",
            table: "TicketEvents",
            column: "TicketId");

        migrationBuilder.CreateIndex(
            name: "IX_Tickets_AssigneeId",
            schema: "helpdesk",
            table: "Tickets",
            column: "AssigneeId");

        migrationBuilder.CreateIndex(
            name: "IX_Tickets_CreatedById",
            schema: "helpdesk",
            table: "Tickets",
            column: "CreatedById");

        migrationBuilder.CreateIndex(
            name: "IX_Tickets_Status_DueAt",
            schema: "helpdesk",
            table: "Tickets",
            columns: new[] { "Status", "DueAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Users_Email",
            schema: "helpdesk",
            table: "Users",
            column: "Email",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Comments",
            schema: "helpdesk");

        migrationBuilder.DropTable(
            name: "DataProtectionKeys",
            schema: "helpdesk");

        migrationBuilder.DropTable(
            name: "TicketEvents",
            schema: "helpdesk");

        migrationBuilder.DropTable(
            name: "Tickets",
            schema: "helpdesk");

        migrationBuilder.DropTable(
            name: "Users",
            schema: "helpdesk");
    }
}
