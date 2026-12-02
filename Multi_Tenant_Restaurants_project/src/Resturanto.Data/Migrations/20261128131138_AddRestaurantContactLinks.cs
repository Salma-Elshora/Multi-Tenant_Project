using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Resturanto.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRestaurantContactLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FacebookUrl",
                table: "RestaurantSettings",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InstagramUrl",
                table: "RestaurantSettings",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phone",
                table: "RestaurantSettings",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WhatsAppNumber",
                table: "RestaurantSettings",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FacebookUrl",
                table: "RestaurantSettings");

            migrationBuilder.DropColumn(
                name: "InstagramUrl",
                table: "RestaurantSettings");

            migrationBuilder.DropColumn(
                name: "Phone",
                table: "RestaurantSettings");

            migrationBuilder.DropColumn(
                name: "WhatsAppNumber",
                table: "RestaurantSettings");
        }
    }
}
