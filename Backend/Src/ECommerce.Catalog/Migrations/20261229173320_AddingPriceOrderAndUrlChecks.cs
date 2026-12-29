using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ECommerce.Catalog.Migrations;

/// <inheritdoc />
public partial class _20261229173320_AddingPriceOrderAndUrlChecks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddCheckConstraint(
            name: "CK_ProductVariants_BasePrice",
            table: "ProductVariants",
            sql: "\"BasePrice\" BETWEEN 0.01 AND 1000000");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ProductMedia_DisplayOrder",
            table: "ProductMedia",
            sql: "\"DisplayOrder\" >= 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ProductMedia_Url",
            table: "ProductMedia",
            sql: "\"Url\" ~* '^https?://[^\\s/?#]+([/?#]\\S*)?$'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_ProductVariants_BasePrice",
            table: "ProductVariants");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ProductMedia_DisplayOrder",
            table: "ProductMedia");

        migrationBuilder.DropCheckConstraint(
            name: "CK_ProductMedia_Url",
            table: "ProductMedia");
    }
}
