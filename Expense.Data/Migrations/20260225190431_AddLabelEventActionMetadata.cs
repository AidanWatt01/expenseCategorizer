using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Expense.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddLabelEventActionMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActionGroupId",
                table: "LabelEvents",
                type: "TEXT",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ActionType",
                table: "LabelEvents",
                type: "TEXT",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_LabelEvents_ActionGroupId",
                table: "LabelEvents",
                column: "ActionGroupId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LabelEvents_ActionGroupId",
                table: "LabelEvents");

            migrationBuilder.DropColumn(
                name: "ActionGroupId",
                table: "LabelEvents");

            migrationBuilder.DropColumn(
                name: "ActionType",
                table: "LabelEvents");
        }
    }
}
