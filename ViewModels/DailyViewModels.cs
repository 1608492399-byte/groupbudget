using GroupBudget.Models;

namespace GroupBudget.ViewModels;

public sealed class DailyListViewModel
{
    public List<DailyReport> Reports { get; set; } = new();
    public DailyScope Scope { get; set; } = new();
    public int? Year { get; set; }
    public List<int> Years { get; set; } = new();
    public string? Error { get; set; }
}

public sealed class DailyFillViewModel
{
    public DailyReport Report { get; set; } = new();
    public DailyScope Scope { get; set; } = new();
    public List<DailyReportRow> Rows { get; set; } = new();
    public List<DailyReportCheck> Issues { get; set; } = new();
    public List<DailyReportSubmission> Submissions { get; set; } = new();
    public string? Message { get; set; }
    public string? Error { get; set; }
    public int? UnitFilter { get; set; }
    public List<FundUnit> Units { get; set; } = new();

    /// <summary>按公司分组后的行，用于复刻在线表格的「公司分组 + 小计」结构。</summary>
    public List<DailyGroup> Groups { get; set; } = new();

    /// <summary>全表合计。</summary>
    public DailyTotals Totals { get; set; } = new();
}

/// <summary>一家公司（或板块汇总）下的所有行及小计。</summary>
public sealed class DailyGroup
{
    public string Company { get; set; } = string.Empty;
    public string? Segment { get; set; }
    public List<DailyReportRow> Rows { get; set; } = new();
    public DailyTotals Subtotal { get; set; } = new();
}

/// <summary>金额合计：对应在线表格的汇总列。</summary>
public sealed class DailyTotals
{
    public decimal OpeningBalance { get; set; }
    public decimal Receipt { get; set; }
    public decimal Payment { get; set; }
    public decimal CashFlow { get; set; }
    public decimal ClosingBalance { get; set; }
    public decimal AvailableBalance { get; set; }
    public decimal UnavailableBalance { get; set; }
}

public sealed class DailyReviewViewModel
{
    public DailyReport Report { get; set; } = new();
    public List<DailyReportSubmission> Submissions { get; set; } = new();
    public List<DailyReportCheck> Issues { get; set; } = new();
    public int TotalRows { get; set; }
    public int FilledRows { get; set; }
}
