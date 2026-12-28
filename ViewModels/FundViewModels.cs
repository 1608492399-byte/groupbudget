using GroupBudget.Models;

namespace GroupBudget.ViewModels;

/// <summary>资金报表主页面：筛选 + 汇总 + 明细 + 图表数据。</summary>
public sealed class FundReportViewModel
{
    public List<FundUnit> Units { get; set; } = new();
    public List<FundUnit> Boards { get; set; } = new();
    public List<FundUnit> Companies { get; set; } = new();
    public List<FundUnit> Campuses { get; set; } = new();

    public int? BoardId { get; set; }
    public int? CompanyId { get; set; }
    public int? CampusId { get; set; }
    public int? Year { get; set; }
    public int? MonthFrom { get; set; }
    public int? MonthTo { get; set; }

    /// <summary>现金流汇总筛选（源表「现金流汇总」列，如学校付现成本 / 学杂费资金流入等）。</summary>
    public string? CashFlowSummary { get; set; }
    public List<string> CashFlowSummaries { get; set; } = new();

    public string ScopeName { get; set; } = "集团全部";
    public List<int> AvailableYears { get; set; } = new();

    public decimal TotalIncome { get; set; }
    public decimal TotalExpense { get; set; }
    public decimal TotalNet => TotalIncome - TotalExpense;
    public decimal OpeningBalance { get; set; }
    public decimal ClosingBalance => OpeningBalance + TotalNet;
    public int RowCount { get; set; }

    public List<FundFlowRowViewModel> Rows { get; set; } = new();
    public List<FundMonthlyPoint> Monthly { get; set; } = new();
    public List<FundUnitPoint> ByUnit { get; set; } = new();
    public List<FundCategoryPoint> ByCategory { get; set; } = new();

    /// <summary>最新一期日报的余额快照（单位 → 账户）。</summary>
    public FundBalanceViewModel Balance { get; set; } = new();

    public bool CanManage { get; set; }
    public string? Message { get; set; }
}

public sealed class FundFlowRowViewModel
{
    public int Id { get; set; }
    public DateTime OccurredAt { get; set; }
    public string UnitName { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? BusinessType { get; set; }
    public string? CashFlowSummary { get; set; }
    public decimal Income { get; set; }
    public decimal Expense { get; set; }
    public decimal Balance { get; set; }
    public string? VoucherNo { get; set; }
    public string? Counterparty { get; set; }
    public int SourceRowNumber { get; set; }
    public string ImportBatchName { get; set; } = string.Empty;
}

public sealed class FundMonthlyPoint
{
    public int Year { get; set; }
    public int Month { get; set; }
    public decimal Income { get; set; }
    public decimal Expense { get; set; }
    public decimal Net => Income - Expense;
    public decimal Balance { get; set; }
    public string Label => $"{Year}-{Month:00}";
}

public sealed class FundUnitPoint
{
    public string Name { get; set; } = string.Empty;
    public decimal Income { get; set; }
    public decimal Expense { get; set; }
    public decimal Net => Income - Expense;
}

public sealed class FundCategoryPoint
{
    public string Name { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}

/// <summary>历史数据页：按年度汇总 + 月度明细。</summary>
public sealed class FundHistoryViewModel
{
    public List<int> Years { get; set; } = new();
    public int SelectedYear { get; set; }
    public string ScopeName { get; set; } = "集团全部";
    public List<FundUnit> Boards { get; set; } = new();
    public int? BoardId { get; set; }
    public int? CompanyId { get; set; }
    public int? CampusId { get; set; }
    public List<FundYearSummary> YearSummaries { get; set; } = new();
    public List<FundMonthlyPoint> Monthly { get; set; } = new();
    public List<FundFlowRowViewModel> Rows { get; set; } = new();
}

public sealed class FundYearSummary
{
    public int Year { get; set; }
    public int RowCount { get; set; }
    public decimal Income { get; set; }
    public decimal Expense { get; set; }
    public decimal Net => Income - Expense;
}

/// <summary>导入页。</summary>
public sealed class FundImportPageViewModel
{
    public List<FundImportBatch> Batches { get; set; } = new();
    public List<FundUnit> Units { get; set; } = new();
    public string? Message { get; set; }
    public string? ErrorText { get; set; }
}

/// <summary>导入预览页：逐行列出通过行与错误行。</summary>
public sealed class FundImportPreviewViewModel
{
    public string Token { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string SelectedSheetName { get; set; } = string.Empty;
    public List<string> SheetNames { get; set; } = new();
    public int TotalRows { get; set; }
    public int SuccessRows { get; set; }
    public int FailedRows => TotalRows - SuccessRows;
    public List<ParsedFundRow> Rows { get; set; } = new();
    public List<FundRowError> Errors { get; set; } = new();
    public string? Message { get; set; }
}

/// <summary>单位与账号管理页。</summary>
public sealed class FundUnitsViewModel
{
    public List<FundUnit> Units { get; set; } = new();
    public List<FundAccountViewModel> Accounts { get; set; } = new();
    public List<FundUnit> AssignableUnits { get; set; } = new();
    public string? Message { get; set; }

    /// <summary>新建账号成功时一次性显示的初始密码；不入库、不二次展示。</summary>
    public string? OneTimePassword { get; set; }
    public string? CreatedAccountEmail { get; set; }
}

public sealed class FundAccountViewModel
{
    public string Email { get; set; } = string.Empty;
    public string UnitName { get; set; } = string.Empty;
    public string UnitLevel { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
}

/// <summary>最新一期日报的余额快照：按单位分组、到账户行，支持资金分布/可用性/银行筛选。</summary>
public sealed class FundBalanceViewModel
{
    public DateTime? AsOfDate { get; set; }
    public List<FundBalanceUnitRow> Units { get; set; } = new();
    public List<string> Distributions { get; set; } = new();
    public List<string> Banks { get; set; } = new();
    public decimal TotalClosing { get; set; }
    public decimal TotalAvailable { get; set; }
    public decimal TotalUnavailable { get; set; }
    public int AccountCount { get; set; }
}

public sealed class FundBalanceUnitRow
{
    public int? UnitId { get; set; }
    public string UnitName { get; set; } = string.Empty;
    public string? Segment { get; set; }
    public decimal Closing { get; set; }
    public decimal Available { get; set; }
    public decimal Unavailable { get; set; }
    public int AccountCount { get; set; }
    public List<FundBalanceAccountRow> Accounts { get; set; } = new();
}

public sealed class FundBalanceAccountRow
{
    public string Bank { get; set; } = string.Empty;
    public string? Nature { get; set; }
    public string? Distribution { get; set; }
    public decimal Closing { get; set; }
    public decimal Available { get; set; }
    public decimal Unavailable { get; set; }
}

/// <summary>资金日报明细时间轴：选一家公司，看它每一天的余额与收付款，点某天展开当天明细。</summary>
public sealed class FundTimelineViewModel
{
    public List<FundUnit> Companies { get; set; } = new();
    public int? CompanyId { get; set; }
    public string ScopeName { get; set; } = "集团全部";
    public string? CompanyName { get; set; }
    public int? Year { get; set; }
    public int? Month { get; set; }
    public List<int> AvailableYears { get; set; } = new();

    /// <summary>该公司按日期升序的每日汇总。</summary>
    public List<FundTimelineDay> Days { get; set; } = new();

    public bool CanManage { get; set; }
    public string? Message { get; set; }
}

/// <summary>某公司某一日报日的汇总与明细。</summary>
public sealed class FundTimelineDay
{
    public DateTime Date { get; set; }
    public int ReportId { get; set; }
    public string DateLabel => Date.ToString("MM-dd");

    public decimal Opening { get; set; }
    public decimal Closing { get; set; }
    public decimal Available { get; set; }
    public decimal Unavailable { get; set; }
    public decimal Receipt { get; set; }
    public decimal Payment { get; set; }
    public decimal Net => Receipt - Payment;

    /// <summary>账户级明细（本期余额明细 / 可用余额明细）。</summary>
    public List<FundTimelineAccountRow> Accounts { get; set; } = new();

    /// <summary>当日资金流水（摘要 + 收/付）。</summary>
    public List<FundTimelineFlowRow> Flows { get; set; } = new();
}

public sealed class FundTimelineAccountRow
{
    public string Bank { get; set; } = string.Empty;
    public string? Nature { get; set; }
    public string? Distribution { get; set; }
    public decimal Closing { get; set; }
    public decimal Available { get; set; }
    public decimal Unavailable { get; set; }
}

public sealed class FundTimelineFlowRow
{
    public string Summary { get; set; } = string.Empty;
    public decimal Receipt { get; set; }
    public decimal Payment { get; set; }
    public string? BusinessType { get; set; }
}
