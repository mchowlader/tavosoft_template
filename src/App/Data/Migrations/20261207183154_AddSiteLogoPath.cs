using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TavoSoft.App.Data.Migrations;

/// <inheritdoc />
    public partial class AddSiteLogoPath : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "logo_path",
                table: "site_settings",
                type: "character varying(260)",
                maxLength: 260,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "logo_path",
                table: "site_settings");
        }
    }
