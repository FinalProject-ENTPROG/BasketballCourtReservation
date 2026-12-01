using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace firstASP.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReservationEditRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EditRequestStatus",
                table: "Reservation",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "PendingHours",
                table: "Reservation",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PendingReservationDate",
                table: "Reservation",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PendingStartHour",
                table: "Reservation",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EditRequestStatus",
                table: "Reservation");

            migrationBuilder.DropColumn(
                name: "PendingHours",
                table: "Reservation");

            migrationBuilder.DropColumn(
                name: "PendingReservationDate",
                table: "Reservation");

            migrationBuilder.DropColumn(
                name: "PendingStartHour",
                table: "Reservation");
        }
    }
}
