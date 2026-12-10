using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupBudget.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFundReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FundImportBatches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FileName = table.Column<string>(type: "TEXT", maxLength: 260, nullable: false),
                    SheetName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    TotalRows = table.Column<int>(type: "INTEGER", nullable: false),
                    SuccessRows = table.Column<int>(type: "INTEGER", nullable: false),
                    FailedRows = table.Column<int>(type: "INTEGER", nullable: false),
                    ImportedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    ImportedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ErrorSummary = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundImportBatches", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FundUnits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Code = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Level = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ParentId = table.Column<int>(type: "INTEGER", nullable: true),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FundUnits_FundUnits_ParentId",
                        column: x => x.ParentId,
                        principalTable: "FundUnits",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "FundAccountBindings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    FundUnitId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundAccountBindings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FundAccountBindings_FundUnits_FundUnitId",
                        column: x => x.FundUnitId,
                        principalTable: "FundUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FundFlows",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FundUnitId = table.Column<int>(type: "INTEGER", nullable: false),
                    FundImportBatchId = table.Column<int>(type: "INTEGER", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    FiscalYear = table.Column<int>(type: "INTEGER", nullable: false),
                    FiscalMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    Summary = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    BusinessType = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    IncomeAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    ExpenseAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    VoucherNo = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Counterparty = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    SourceRowNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    ImportedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FundFlows", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FundFlows_FundImportBatches_FundImportBatchId",
                        column: x => x.FundImportBatchId,
                        principalTable: "FundImportBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FundFlows_FundUnits_FundUnitId",
                        column: x => x.FundUnitId,
                        principalTable: "FundUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FundAccountBindings_FundUnitId",
                table: "FundAccountBindings",
                column: "FundUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_FundAccountBindings_UserId",
                table: "FundAccountBindings",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FundFlows_FundImportBatchId",
                table: "FundFlows",
                column: "FundImportBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_FundFlows_FundUnitId_OccurredAt_FiscalYear_FiscalMonth",
                table: "FundFlows",
                columns: new[] { "FundUnitId", "OccurredAt", "FiscalYear", "FiscalMonth" });

            migrationBuilder.CreateIndex(
                name: "IX_FundUnits_Code",
                table: "FundUnits",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FundUnits_ParentId_SortOrder",
                table: "FundUnits",
                columns: new[] { "ParentId", "SortOrder" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FundAccountBindings");

            migrationBuilder.DropTable(
                name: "FundFlows");

            migrationBuilder.DropTable(
                name: "FundImportBatches");

            migrationBuilder.DropTable(
                name: "FundUnits");
        }
    }
}
