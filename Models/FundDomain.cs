using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace GroupBudget.Models;

/// <summary>资金报表新增角色：只查看本单位及下级单位的资金数据。</summary>
public static class FundRoles
{
    public const string Viewer = "资金查看员";
}

/// <summary>资金组织层级：集团 → 板块 → 公司 → 校区，与预算填报的「部门」互相独立。</summary>
public static class FundUnitLevels
{
    public const string Group = "集团";
    public const string Board = "板块";
    public const string Company = "公司";
    public const string Campus = "校区";

    public static readonly string[] All = { Group, Board, Company, Campus };
}

/// <summary>资金流水业务类别：收费与预收必须记入收款列。</summary>
public static class FundBusinessTypes
{
    public const string Charge = "收费";
    public const string Prepayment = "预收";
    public const string OtherIncome = "其他收入";
    public const string Payment = "付款";
    public const string Other = "其他";

    public static readonly string[] All =
        { Charge, Prepayment, OtherIncome, Payment, Other };

    public static bool MustBeIncome(string? value)
    {
        var normalized = string.Concat((value ?? string.Empty).Where(x => !char.IsWhiteSpace(x)));
        return normalized.Contains(Charge) || normalized.Contains(Prepayment);
    }
}

/// <summary>资金组织节点，自引用形成集团→板块→公司→校区层级。</summary>
public class FundUnit
{
    public int Id { get; set; }

    [Required, MaxLength(50)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(20)]
    public string Level { get; set; } = FundUnitLevels.Campus;

    public int? ParentId { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    public FundUnit? Parent { get; set; }
    public ICollection<FundUnit> Children { get; set; } = new List<FundUnit>();
}

/// <summary>资金流水导入批次，逐批留痕并保存错误清单。</summary>
public class FundImportBatch
{
    public int Id { get; set; }

    [Required, MaxLength(260)]
    public string FileName { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string SheetName { get; set; } = string.Empty;

    public int TotalRows { get; set; }
    public int SuccessRows { get; set; }
    public int FailedRows { get; set; }

    [Required, MaxLength(100)]
    public string ImportedBy { get; set; } = string.Empty;

    public DateTime ImportedAt { get; set; } = DateTime.Now;

    [Required, MaxLength(20)]
    public string Status { get; set; } = string.Empty;

    public string? ErrorSummary { get; set; }

    public ICollection<FundFlow> Flows { get; set; } = new List<FundFlow>();
}

/// <summary>
/// 资金流水：一笔一行。收款与付款不并存；摘要与金额必须成对出现。
/// </summary>
public class FundFlow
{
    public int Id { get; set; }
    public int FundUnitId { get; set; }
    public int FundImportBatchId { get; set; }

    public DateTime OccurredAt { get; set; }
    public int FiscalYear { get; set; }
    public int FiscalMonth { get; set; }

    /// <summary>摘要：有金额必须有摘要，有摘要必须有金额。</summary>
    [Required, MaxLength(200)]
    public string Summary { get; set; } = string.Empty;

    [MaxLength(50)]
    public string? BusinessType { get; set; }

    /// <summary>现金流汇总（源表「现金流汇总」列，如学校付现成本/物业收入资金/银行手续费支出等）。</summary>
    [MaxLength(100)]
    public string? CashFlowSummary { get; set; }

    /// <summary>收款金额（收费、预收填写此列）。</summary>
    [Precision(18, 2)]
    public decimal IncomeAmount { get; set; }

    /// <summary>付款金额。</summary>
    [Precision(18, 2)]
    public decimal ExpenseAmount { get; set; }

    [MaxLength(100)]
    public string? VoucherNo { get; set; }

    [MaxLength(200)]
    public string? Counterparty { get; set; }

    public int SourceRowNumber { get; set; }

    [MaxLength(100)]
    public string? ImportedBy { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public FundUnit FundUnit { get; set; } = null!;
    public FundImportBatch ImportBatch { get; set; } = null!;
}

/// <summary>资金账号与组织节点绑定：一个账号对应一个板块/公司/校区。</summary>
public class FundAccountBinding
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    public int FundUnitId { get; set; }

    public FundUnit FundUnit { get; set; } = null!;
}

/// <summary>返回资金表逐行校验结果，错误行不写入数据库。</summary>
public sealed class FundWorkbookPreview
{
    public bool IsStructureValid { get; set; }
    public List<string> SheetNames { get; set; } = new();
    public string SelectedSheetName { get; set; } = string.Empty;
    public int TotalRows { get; set; }
    public List<ParsedFundRow> Rows { get; set; } = new();
    public List<FundRowError> Errors { get; set; } = new();
}

public sealed class FundRowError
{
    public int SourceRowNumber { get; set; }
    public string Message { get; set; } = string.Empty;
}

public sealed class ParsedFundRow
{
    public int FundUnitId { get; set; }
    public string FundUnitName { get; set; } = string.Empty;
    public DateTime OccurredAt { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string? BusinessType { get; set; }
    public decimal IncomeAmount { get; set; }
    public decimal ExpenseAmount { get; set; }
    public string? VoucherNo { get; set; }
    public string? Counterparty { get; set; }
    public int SourceRowNumber { get; set; }
}
