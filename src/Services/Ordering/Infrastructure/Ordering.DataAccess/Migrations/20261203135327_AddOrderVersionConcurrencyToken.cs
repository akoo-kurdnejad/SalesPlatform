using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ordering.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderVersionConcurrencyToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Version",
                schema: "Ordering",
                table: "Orders",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Version",
                schema: "Ordering",
                table: "Orders");
        }
    }
}
