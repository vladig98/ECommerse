using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECommerce.Catalog.Migrations;

/// <inheritdoc />
public partial class _20261228201221_GivingMaxLengthToCitextColumn : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddCheckConstraint(
            name: "CK_VariantAttributes_Name_Length",
            table: "VariantAttributes",
            sql: "char_length(\"Name\") <= 50");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_VariantAttributes_Name_Length",
            table: "VariantAttributes");
    }
}
