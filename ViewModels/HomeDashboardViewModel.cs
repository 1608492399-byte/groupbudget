using GroupBudget.Models;

namespace GroupBudget.ViewModels;

/// <summary>首页仪表盘数据。只读聚合，不涉及任何写操作。</summary>
public class HomeDashboardViewModel
{
    public BudgetBatch? Batch { get; set; }

    public int DepartmentCount { get; set; }
    public int SubjectCount { get; set; }

    /// <summary>已提交、等待集团审核的单据数。</summary>
    public int PendingCount { get; set; }

    public int FormTotal { get; set; }
    public int FormDraft { get; set; }
    public int FormSubmitted { get; set; }
    public int FormApproved { get; set; }
    public int FormReturned { get; set; }

    /// <summary>本批次已填报的次年预算合计（元）。</summary>
    public decimal PlannedTotal { get; set; }

    public bool IsAuthenticated { get; set; }
    public bool IsAdmin { get; set; }
    public bool IsReviewer { get; set; }
    public bool IsFiller { get; set; }

    public string RoleName { get; set; } = "访客";

    /// <summary>填报员所属部门名称。</summary>
    public string? OrganizationName { get; set; }

    /// <summary>填报员本批次单据状态。</summary>
    public string? MyFormStatus { get; set; }

    // —— 按角色的「现在该做什么」（ui-redesign）——

    /// <summary>填报员本批次单据 Id：首页主按钮直接进入这张表。</summary>
    public int? MyFormId { get; set; }

    /// <summary>填报员单据被打回时的审核意见，首页直接显示原文。</summary>
    public string? MyReturnReason { get; set; }

    /// <summary>填报员本部门：次年预算合计、基准年决算合计（元）。</summary>
    public decimal MyPlannedTotal { get; set; }
    public decimal MyActualTotal { get; set; }

    /// <summary>审核员 / 管理员：第一份待审单据（按部门顺序），首页「开始审核」直接进入。</summary>
    public int? FirstPendingFormId { get; set; }

    /// <summary>待审单据里最早提交的那份已经等了几天（不足 1 天记 0）。</summary>
    public int? OldestPendingDays { get; set; }

    /// <summary>还没交上来的部门（草稿或已打回），首页点名显示。</summary>
    public List<string> NotSubmittedDepartments { get; set; } = new();

    /// <summary>已提交或已通过的单据占比（0-100）。被打回的单据需要重新提交，不计入，和「部门提交进度 x / N」口径一致。</summary>
    public int ProgressPercent
        => FormTotal == 0 ? 0 : (int)Math.Round((FormSubmitted + FormApproved) * 100m / FormTotal);

    public WorkflowSliderViewModel Workflow
        => WorkflowSliderViewModel.Create(Batch, FormDraft, FormSubmitted, FormApproved, FormReturned, FormTotal, PendingCount);
}
