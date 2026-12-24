using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ordering.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddOrdersCustomerListIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Orders_CustomerId_CreatedAt_Id",
                schema: "Ordering",
                table: "Orders",
                columns: new[] { "CustomerId", "CreatedAt", "Id" },
                descending: new[] { false, true, true })
                .Annotation("Npgsql:CreatedConcurrently", true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_CustomerId_CreatedAt_Id",
                schema: "Ordering",
                table: "Orders");
        }
    }
}
