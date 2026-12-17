using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MakerLedger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddImportBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ImportBatchId",
                table: "Orders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ImportBatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ShopId = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: true),
                    FileSha256 = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: true),
                    ImportedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowsRead = table.Column<int>(type: "int", nullable: false),
                    OrdersAdded = table.Column<int>(type: "int", nullable: false),
                    OrdersSkippedAsDuplicates = table.Column<int>(type: "int", nullable: false),
                    ItemsAdded = table.Column<int>(type: "int", nullable: false),
                    UnmatchedItems = table.Column<int>(type: "int", nullable: false),
                    ProblemCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImportBatches_Shops_ShopId",
                        column: x => x.ShopId,
                        principalTable: "Shops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_ImportBatchId",
                table: "Orders",
                column: "ImportBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_ImportBatches_ShopId_FileSha256",
                table: "ImportBatches",
                columns: new[] { "ShopId", "FileSha256" });

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_ImportBatches_ImportBatchId",
                table: "Orders",
                column: "ImportBatchId",
                principalTable: "ImportBatches",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_ImportBatches_ImportBatchId",
                table: "Orders");

            migrationBuilder.DropTable(
                name: "ImportBatches");

            migrationBuilder.DropIndex(
                name: "IX_Orders_ImportBatchId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ImportBatchId",
                table: "Orders");
        }
    }
}
