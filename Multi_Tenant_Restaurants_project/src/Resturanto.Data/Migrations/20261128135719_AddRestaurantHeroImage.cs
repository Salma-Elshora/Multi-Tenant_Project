using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Resturanto.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRestaurantHeroImage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "HeroImageUrl",
                table: "RestaurantSettings",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HeroImageUrl",
                table: "RestaurantSettings");
        }
    }
}
