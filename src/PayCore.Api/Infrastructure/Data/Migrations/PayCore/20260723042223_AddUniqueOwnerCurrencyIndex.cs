using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayCore.Api.Infrastructure.Data.Migrations.PayCore
{
    /// <inheritdoc />
    public partial class AddUniqueOwnerCurrencyIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Accounts_OwnerId_Currency",
                table: "Accounts");

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_OwnerId_Currency",
                table: "Accounts",
                columns: new[] { "OwnerId", "Currency" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Accounts_OwnerId_Currency",
                table: "Accounts");

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_OwnerId_Currency",
                table: "Accounts",
                columns: new[] { "OwnerId", "Currency" });
        }
    }
}
