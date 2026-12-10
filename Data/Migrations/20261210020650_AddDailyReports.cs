using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroupBudget.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDailyReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DailyReports",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ReportDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Remark = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    CreatedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    SubmittedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    TotalRows = table.Column<int>(type: "INTEGER", nullable: false),
                    FilledRows = table.Column<int>(type: "INTEGER", nullable: false),
                    IssueRows = table.Column<int>(type: "INTEGER", nullable: false),
                    SourceFile = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyReports", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DailyReportRows",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DailyReportId = table.Column<int>(type: "INTEGER", nullable: false),
                    FundUnitId = table.Column<int>(type: "INTEGER", nullable: true),
                    Company = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    BankBrief = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    RowKind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    OpeningBalance = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    Summary = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    Receipt = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    Payment = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    CashFlow = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    ClosingBalance = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    AvailableBalance = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    AvailableDetail = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    UnavailableBalance = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    AccountNature = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    AccountPurpose = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    AccountStatus = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    Frequency = table.Column<string>(type: "TEXT", maxLength: 50, nullable: true),
                    Segment = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    DistributionRank = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    DistributionAvailable = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    DistributionUnavailable = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    BankFullName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: true),
                    Bank = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    Branch = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    AccountCount = table.Column<int>(type: "INTEGER", nullable: true),
                    IsPayroll = table.Column<bool>(type: "INTEGER", nullable: true),
                    SourceRowNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    FilledBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    FilledAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    IsLocked = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyReportRows", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DailyReportRows_DailyReports_DailyReportId",
                        column: x => x.DailyReportId,
                        principalTable: "DailyReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DailyReportRows_FundUnits_FundUnitId",
                        column: x => x.FundUnitId,
                        principalTable: "FundUnits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DailyReportSubmissions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DailyReportId = table.Column<int>(type: "INTEGER", nullable: false),
                    SubmitterId = table.Column<string>(type: "TEXT", nullable: false),
                    SubmitterName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ReviewerId = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ReviewNote = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyReportSubmissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DailyReportSubmissions_DailyReports_DailyReportId",
                        column: x => x.DailyReportId,
                        principalTable: "DailyReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DailyReportChecks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DailyReportId = table.Column<int>(type: "INTEGER", nullable: false),
                    DailyReportRowId = table.Column<int>(type: "INTEGER", nullable: false),
                    Rule = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    Message = table.Column<string>(type: "TEXT", maxLength: 300, nullable: false),
                    Level = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    IsResolved = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyReportChecks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DailyReportChecks_DailyReportRows_DailyReportRowId",
                        column: x => x.DailyReportRowId,
                        principalTable: "DailyReportRows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DailyReportChecks_DailyReports_DailyReportId",
                        column: x => x.DailyReportId,
                        principalTable: "DailyReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DailyReportChecks_DailyReportId_IsResolved",
                table: "DailyReportChecks",
                columns: new[] { "DailyReportId", "IsResolved" });

            migrationBuilder.CreateIndex(
                name: "IX_DailyReportChecks_DailyReportRowId",
                table: "DailyReportChecks",
                column: "DailyReportRowId");

            migrationBuilder.CreateIndex(
                name: "IX_DailyReportRows_DailyReportId_FundUnitId",
                table: "DailyReportRows",
                columns: new[] { "DailyReportId", "FundUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_DailyReportRows_DailyReportId_SourceRowNumber",
                table: "DailyReportRows",
                columns: new[] { "DailyReportId", "SourceRowNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_DailyReportRows_FundUnitId",
                table: "DailyReportRows",
                column: "FundUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_DailyReports_ReportDate",
                table: "DailyReports",
                column: "ReportDate",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DailyReportSubmissions_DailyReportId",
                table: "DailyReportSubmissions",
                column: "DailyReportId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DailyReportChecks");

            migrationBuilder.DropTable(
                name: "DailyReportSubmissions");

            migrationBuilder.DropTable(
                name: "DailyReportRows");

            migrationBuilder.DropTable(
                name: "DailyReports");
        }
    }
}
