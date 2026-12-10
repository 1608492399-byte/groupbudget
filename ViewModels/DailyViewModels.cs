using GroupBudget.Models;

namespace GroupBudget.ViewModels;

public sealed class DailyListViewModel
{
    public List<DailyReport> Reports { get; set; } = new();
    public DailyScope Scope { get; set; } = new();
    public int? Year { get; set; }
    public List<int> Years { get; set; } = new();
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
}

public sealed class DailyReviewViewModel
{
    public DailyReport Report { get; set; } = new();
    public List<DailyReportSubmission> Submissions { get; set; } = new();
    public List<DailyReportCheck> Issues { get; set; } = new();
    public int TotalRows { get; set; }
    public int FilledRows { get; set; }
}
