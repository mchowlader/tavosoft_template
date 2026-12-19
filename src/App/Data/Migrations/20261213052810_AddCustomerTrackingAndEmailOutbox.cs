using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TavoSoft.App.Data.Migrations;

/// <inheritdoc />
public partial class AddCustomerTrackingAndEmailOutbox : Migration
{
    private static readonly string[] OutboxStatusNextAttemptColumns = ["status", "next_attempt_at_utc"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "last_login_at_utc",
            table: "users",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "email_outbox",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                to_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                subject = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                protected_body = table.Column<string>(type: "text", nullable: false),
                protected_html_body = table.Column<string>(type: "text", nullable: true),
                status = table.Column<int>(type: "integer", nullable: false),
                attempt_count = table.Column<int>(type: "integer", nullable: false),
                max_attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                sent_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_email_outbox", x => x.id);
                table.CheckConstraint("ck_email_outbox_attempts_non_negative", "attempt_count >= 0 AND max_attempts >= 1");
                table.CheckConstraint("ck_email_outbox_status_valid", "status IN (0, 1, 2, 3)");
            });

        migrationBuilder.CreateIndex(
            name: "ix_users_last_login_at_utc",
            table: "users",
            column: "last_login_at_utc");

        migrationBuilder.CreateIndex(
            name: "ix_email_outbox_created_at_utc",
            table: "email_outbox",
            column: "created_at_utc");

        migrationBuilder.CreateIndex(
            name: "ix_email_outbox_sent_at_utc",
            table: "email_outbox",
            column: "sent_at_utc");

        migrationBuilder.CreateIndex(
            name: "ix_email_outbox_status_next_attempt_at_utc",
            table: "email_outbox",
            columns: OutboxStatusNextAttemptColumns);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "email_outbox");

        migrationBuilder.DropIndex(
            name: "ix_users_last_login_at_utc",
            table: "users");

        migrationBuilder.DropColumn(
            name: "last_login_at_utc",
            table: "users");
    }
}
