using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tonni.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WorkIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "result_completed",
                table: "ordem_evento",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "result_step",
                table: "ordem_evento",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "result_completed",
                table: "ordem_evento");

            migrationBuilder.DropColumn(
                name: "result_step",
                table: "ordem_evento");
        }
    }
}
