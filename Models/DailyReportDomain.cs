using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace GroupBudget.Models;

/// <summary>日报填报批次状态。</summary>
public static class DailyReportStatus
{
    public const string Open = "填报中";
    public const string Submitted = "已提交";
    public const string Returned = "已退回";
    public const string Closed = "已归档";

    public static readonly string[] All = { Open, Submitted, Returned, Closed };
}

/// <summary>日报明细行状态。</summary>
public static class DailyRowStatus
{
    public const string Pending = "待填报";
    public const string Filled = "已填报";
    public const string Checked = "已自检";
    public const string Returned = "已退回";

    public static readonly string[] All = { Pending, Filled, Checked, Returned };
}

/// <summary>校验问题级别。</summary>
public static class DailyIssueLevel
{
    public const string Error = "错误";
    public const string Warning = "提醒";
}

/// <summary>日报填报批次：每天一份，由所有填报人共同完成。</summary>
public class DailyReport
{
    public int Id { get; set; }

    public DateTime ReportDate { get; set; }

    [Required, MaxLength(20)]
    public string Status { get; set; } = DailyReportStatus.Open;

    [MaxLength(200)]
    public string? Remark { get; set; }

    [MaxLength(100)]
    public string? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [MaxLength(100)]
    public string? SubmittedBy { get; set; }

    public DateTime? SubmittedAt { get; set; }

    public int TotalRows { get; set; }
    public int FilledRows { get; set; }
    public int IssueRows { get; set; }

    /// <summary>历史导入来源文件（在线导入时为空）。</summary>
    [MaxLength(300)]
    public string? SourceFile { get; set; }

    public ICollection<DailyReportRow> Rows { get; set; } = new List<DailyReportRow>();
    public ICollection<DailyReportCheck> Checks { get; set; } = new List<DailyReportCheck>();
    public ICollection<DailyReportSubmission> Submissions { get; set; } = new List<DailyReportSubmission>();
}

/// <summary>
/// 日报底稿明细行：字段与腾讯在线表格「资金日报-人民币」一致。
/// 金额一律 decimal(18,2)，0 正常存储。
/// </summary>
public class DailyReportRow
{
    public int Id { get; set; }
    public int DailyReportId { get; set; }

    /// <summary>权限归属单位（由公司名称/板块映射而来）。</summary>
    public int? FundUnitId { get; set; }

    [MaxLength(200)]
    public string? Company { get; set; }

    [MaxLength(120)]
    public string? BankBrief { get; set; }

    /// <summary>行类型：公司汇总 / 账户明细 / 资金流水。</summary>
    [MaxLength(20)]
    public string RowKind { get; set; } = "账户明细";

    [Precision(18, 2)]
    public decimal OpeningBalance { get; set; }

    /// <summary>摘要：有金额必须有摘要，有摘要必须有金额。</summary>
    [MaxLength(300)]
    public string? Summary { get; set; }

    /// <summary>收款金额（收费、预收填此列）。</summary>
    [Precision(18, 2)]
    public decimal Receipt { get; set; }

    /// <summary>付款金额。</summary>
    [Precision(18, 2)]
    public decimal Payment { get; set; }

    [Precision(18, 2)]
    public decimal CashFlow { get; set; }

    /// <summary>现金流汇总（源表「现金流汇总」列文本，如学校付现成本/物业收入资金等）。</summary>
    [MaxLength(100)]
    public string? CashFlowSummary { get; set; }

    [Precision(18, 2)]
    public decimal ClosingBalance { get; set; }

    [Precision(18, 2)]
    public decimal AvailableBalance { get; set; }

    [MaxLength(200)]
    public string? AvailableDetail { get; set; }

    /// <summary>本期余额明细（账户级，源表「本期余额明细」列，元）。</summary>
    [Precision(18, 2)]
    public decimal ClosingDetail { get; set; }

    /// <summary>可用余额明细（账户级数值版，用于按账户/银行聚合）。</summary>
    [Precision(18, 2)]
    public decimal AvailableDetailAmount { get; set; }

    [Precision(18, 2)]
    public decimal UnavailableBalance { get; set; }

    [MaxLength(50)]
    public string? AccountNature { get; set; }

    [MaxLength(120)]
    public string? AccountPurpose { get; set; }

    [MaxLength(50)]
    public string? AccountStatus { get; set; }

    [MaxLength(50)]
    public string? Frequency { get; set; }

    [MaxLength(80)]
    public string? Segment { get; set; }

    [MaxLength(80)]
    public string? DistributionRank { get; set; }

    [MaxLength(80)]
    public string? DistributionAvailable { get; set; }

    [MaxLength(80)]
    public string? DistributionUnavailable { get; set; }

    [MaxLength(200)]
    public string? BankFullName { get; set; }

    [MaxLength(120)]
    public string? Bank { get; set; }

    [MaxLength(120)]
    public string? Branch { get; set; }

    public int? AccountCount { get; set; }

    public bool? IsPayroll { get; set; }

    public int SourceRowNumber { get; set; }

    [MaxLength(100)]
    public string? FilledBy { get; set; }

    public DateTime? FilledAt { get; set; }

    [Required, MaxLength(20)]
    public string Status { get; set; } = DailyRowStatus.Pending;

    public bool IsLocked { get; set; }

    public DailyReport Report { get; set; } = null!;
    public FundUnit? FundUnit { get; set; }
}

/// <summary>逐行校验问题：填报人自检时展示，修正后自动消解。</summary>
public class DailyReportCheck
{
    public int Id { get; set; }
    public int DailyReportId { get; set; }
    public int DailyReportRowId { get; set; }

    [Required, MaxLength(60)]
    public string Rule { get; set; } = string.Empty;

    [Required, MaxLength(300)]
    public string Message { get; set; } = string.Empty;

    [Required, MaxLength(20)]
    public string Level { get; set; } = DailyIssueLevel.Error;

    public bool IsResolved { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [NotMapped]
    public int SourceRowNumber { get; set; }

    public DailyReportRow Row { get; set; } = null!;
}

/// <summary>填报人上交记录：留痕并可退回重填。</summary>
public class DailyReportSubmission
{
    public int Id { get; set; }
    public int DailyReportId { get; set; }

    [Required]
    public string SubmitterId { get; set; } = string.Empty;

    [MaxLength(100)]
    public string SubmitterName { get; set; } = string.Empty;

    public DateTime SubmittedAt { get; set; } = DateTime.Now;

    [MaxLength(500)]
    public string? Note { get; set; }

    [Required, MaxLength(20)]
    public string Status { get; set; } = "已上交";

    [MaxLength(100)]
    public string? ReviewerId { get; set; }

    public DateTime? ReviewedAt { get; set; }

    [MaxLength(500)]
    public string? ReviewNote { get; set; }
}

/// <summary>已解析但尚未落库的底稿行，用于导入预览与错误清单。</summary>
public sealed class ParsedDailyRow
{
    public int SourceRowNumber { get; set; }
    public string? Company { get; set; }
    public string? BankBrief { get; set; }
    public string RowKind { get; set; } = "账户明细";
    public decimal OpeningBalance { get; set; }
    public string? Summary { get; set; }
    public decimal Receipt { get; set; }
    public decimal Payment { get; set; }
    public decimal CashFlow { get; set; }
    public decimal ClosingBalance { get; set; }
    public decimal AvailableBalance { get; set; }
    public string? AvailableDetail { get; set; }
    public decimal UnavailableBalance { get; set; }
    public string? AccountNature { get; set; }
    public string? AccountPurpose { get; set; }
    public string? AccountStatus { get; set; }
    public string? Frequency { get; set; }
    public string? Segment { get; set; }
    public string? DistributionRank { get; set; }
    public string? DistributionAvailable { get; set; }
    public string? DistributionUnavailable { get; set; }
    public string? BankFullName { get; set; }
    public string? Bank { get; set; }
    public string? Branch { get; set; }
    public int? AccountCount { get; set; }
    public bool? IsPayroll { get; set; }
}

/// <summary>导入预览结果。</summary>
public sealed class DailyImportPreview
{
    public bool IsStructureValid { get; set; }
    public string SheetName { get; set; } = string.Empty;
    public DateTime ReportDate { get; set; }
    public int TotalRows { get; set; }
    public List<ParsedDailyRow> Rows { get; set; } = new();
    public List<string> Errors { get; set; } = new();
}

/// <summary>当前用户的填报权限范围。</summary>
public sealed class DailyScope
{
    public bool IsAdmin { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public List<int> UnitIds { get; set; } = new();
    public bool CanSeeAll => IsAdmin;
    public string CompanyKeyword { get; set; } = string.Empty;
    public string SegmentKeyword { get; set; } = string.Empty;
}
