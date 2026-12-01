using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace firstASP.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReservationPaymentAdjustments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AmountPaid",
                table: "Reservation",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PendingPaymentAmount",
                table: "Reservation",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingPaymentReference",
                table: "Reservation",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PendingRefundAmount",
                table: "Reservation",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AmountPaid",
                table: "Reservation");

            migrationBuilder.DropColumn(
                name: "PendingPaymentAmount",
                table: "Reservation");

            migrationBuilder.DropColumn(
                name: "PendingPaymentReference",
                table: "Reservation");

            migrationBuilder.DropColumn(
                name: "PendingRefundAmount",
                table: "Reservation");
        }
    }
}
