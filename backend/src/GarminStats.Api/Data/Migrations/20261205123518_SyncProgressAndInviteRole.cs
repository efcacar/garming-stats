using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GarminStats.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class SyncProgressAndInviteRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsAdmin",
                table: "invitations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "SyncDone",
                table: "garmin_connections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SyncPhase",
                table: "garmin_connections",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SyncTotal",
                table: "garmin_connections",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsAdmin",
                table: "invitations");

            migrationBuilder.DropColumn(
                name: "SyncDone",
                table: "garmin_connections");

            migrationBuilder.DropColumn(
                name: "SyncPhase",
                table: "garmin_connections");

            migrationBuilder.DropColumn(
                name: "SyncTotal",
                table: "garmin_connections");
        }
    }
}
