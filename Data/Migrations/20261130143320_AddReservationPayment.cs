using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace firstASP.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReservationPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaymentReference",
                table: "Reservation",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                table: "Reservation",
                type: "TEXT",
                maxLength: 30,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaymentReference",
                table: "Reservation");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                table: "Reservation");
        }
    }
}
