using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MakerLedger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFeeSchedulesAndExchangeRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ShippingLabelCost",
                table: "Orders",
                newName: "ShippingLabelCostCad");

            migrationBuilder.CreateTable(
                name: "ExchangeRates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CurrencyCode = table.Column<string>(type: "nchar(3)", fixedLength: true, maxLength: 3, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    RateToCad = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExchangeRates", x => x.Id);
                    table.CheckConstraint("CK_ExchangeRates_Positive", "[RateToCad] > 0");
                });

            migrationBuilder.CreateTable(
                name: "FeeSchedules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ShopId = table.Column<int>(type: "int", nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ListingFeeUsd = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    TransactionFeeRate = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    ProcessingFeeRate = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    ProcessingFeeFixedCad = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    RegulatoryFeeRate = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    OffsiteAdsFeeRate = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    OffsiteAdsFeeCapUsd = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyConversionFeeRate = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    TaxOnFeesRate = table.Column<decimal>(type: "decimal(9,6)", precision: 9, scale: 6, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeeSchedules", x => x.Id);
                    table.CheckConstraint("CK_FeeSchedules_RatesAreFractions", "[TransactionFeeRate] BETWEEN 0 AND 1 AND [ProcessingFeeRate] BETWEEN 0 AND 1 AND [RegulatoryFeeRate] BETWEEN 0 AND 1 AND [OffsiteAdsFeeRate] BETWEEN 0 AND 1 AND [CurrencyConversionFeeRate] BETWEEN 0 AND 1 AND [TaxOnFeesRate] BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "FK_FeeSchedules_Shops_ShopId",
                        column: x => x.ShopId,
                        principalTable: "Shops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_CurrencyCode_Date",
                table: "ExchangeRates",
                columns: new[] { "CurrencyCode", "Date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FeeSchedules_ShopId_EffectiveFrom",
                table: "FeeSchedules",
                columns: new[] { "ShopId", "EffectiveFrom" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExchangeRates");

            migrationBuilder.DropTable(
                name: "FeeSchedules");

            migrationBuilder.RenameColumn(
                name: "ShippingLabelCostCad",
                table: "Orders",
                newName: "ShippingLabelCost");
        }
    }
}
