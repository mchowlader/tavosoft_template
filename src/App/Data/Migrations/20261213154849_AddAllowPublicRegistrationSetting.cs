using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TavoSoft.App.Data.Migrations;

/// <inheritdoc />
public partial class AddAllowPublicRegistrationSetting : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "allow_public_registration",
            table: "site_settings",
            type: "boolean",
            nullable: false,
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "allow_public_registration",
            table: "site_settings");
    }
}
