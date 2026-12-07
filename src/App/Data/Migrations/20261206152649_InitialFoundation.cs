using System.Net;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TavoSoft.App.Data.Migrations;

/// <inheritdoc />
public partial class InitialFoundation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "error_logs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                request_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                http_method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                request_path = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                query_string = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                client_ip = table.Column<IPAddress>(type: "inet", nullable: true),
                exception_type = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                stack_trace = table.Column<string>(type: "character varying(16000)", maxLength: 16000, nullable: true),
                status_code = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_error_logs", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_error_logs_occurred_at_utc",
            table: "error_logs",
            column: "occurred_at_utc");

        migrationBuilder.CreateIndex(
            name: "ix_error_logs_request_id",
            table: "error_logs",
            column: "request_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "error_logs");
    }
}
