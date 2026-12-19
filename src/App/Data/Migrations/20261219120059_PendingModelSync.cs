using System;
using System.Net;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TavoSoft.App.Data.Migrations;

/// <inheritdoc />
public partial class PendingModelSync : Migration
{
    private static readonly string[] ApiNameOccurredAtColumns = ["api_name", "occurred_at_utc"];
    private static readonly string[] IsSuccessOccurredAtColumns = ["is_success", "occurred_at_utc"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "third_party_api_logs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                direction = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                api_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                operation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                http_method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                endpoint = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                request_headers = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                request_payload = table.Column<string>(type: "character varying(16384)", maxLength: 16384, nullable: true),
                response_status_code = table.Column<int>(type: "integer", nullable: true),
                response_headers = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                response_payload = table.Column<string>(type: "character varying(16384)", maxLength: 16384, nullable: true),
                is_success = table.Column<bool>(type: "boolean", nullable: false),
                target_identifier = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                external_reference_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                error_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                error_message = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                duration_ms = table.Column<int>(type: "integer", nullable: false),
                correlation_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                client_ip = table.Column<IPAddress>(type: "inet", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_third_party_api_logs", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_third_party_api_logs_actor_user_id",
            table: "third_party_api_logs",
            column: "actor_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_third_party_api_logs_api_name_occurred_at_utc",
            table: "third_party_api_logs",
            columns: ApiNameOccurredAtColumns);

        migrationBuilder.CreateIndex(
            name: "ix_third_party_api_logs_correlation_id",
            table: "third_party_api_logs",
            column: "correlation_id");

        migrationBuilder.CreateIndex(
            name: "ix_third_party_api_logs_external_reference_id",
            table: "third_party_api_logs",
            column: "external_reference_id");

        migrationBuilder.CreateIndex(
            name: "ix_third_party_api_logs_is_success_occurred_at_utc",
            table: "third_party_api_logs",
            columns: IsSuccessOccurredAtColumns);

        migrationBuilder.CreateIndex(
            name: "ix_third_party_api_logs_occurred_at_utc",
            table: "third_party_api_logs",
            column: "occurred_at_utc");

        migrationBuilder.CreateIndex(
            name: "ix_third_party_api_logs_target_identifier",
            table: "third_party_api_logs",
            column: "target_identifier");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "third_party_api_logs");
    }
}
