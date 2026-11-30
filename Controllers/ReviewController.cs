using GroupBudget.Data;
using GroupBudget.Models;
using GroupBudget.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GroupBudget.Controllers;

/// <summary>集团审核：可看全部部门，只能写审核结论，不能改任何数字。</summary>
[Authorize(Roles = AppRoles.Reviewer + "," + AppRoles.Admin)]
public class ReviewController : AppControllerBase
{
    public ReviewController(ApplicationDbContext db, UserManager<IdentityUser> userManager)
        : base(db, userManager) { }

    public async Task<IActionResult> Index(string? status = null)
    {
        var query = Db.FilingForms
            .Include(x => x.BudgetBatch)
            .Include(x => x.Organization)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(x => x.Status == status);

        var forms = await query
            .OrderBy(x => x.Status == FormStatus.Submitted ? 0 : 1)
            .ThenBy(x => x.OrganizationId)
            .ToListAsync();

        var batches = await Db.BudgetBatches
            .AsNoTracking()
            .OrderByDescending(x => x.PlanYear)
            .ThenByDescending(x => x.Id)
            .ToListAsync();

        ViewBag.CurrentStatus = status;
        ViewBag.Batches = batches;
        ViewBag.CurrentBatchId = batches.FirstOrDefault(x => x.Status == BatchStatus.Published)?.Id
            ?? batches.FirstOrDefault()?.Id ?? 0;
        return View(forms);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var form = await Db.FilingForms
            .Include(x => x.BudgetBatch)
            .Include(x => x.Organization)
            .Include(x => x.Lines).ThenInclude(x => x.Subject)
            .Include(x => x.ReviewRecords)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (form is null) return NotFound();

        var vm = new FilingEditViewModel
        {
            FilingFormId = form.Id,
            BatchId = form.BudgetBatchId,
            OrganizationId = form.OrganizationId,
            FormNumber = form.FormNumber,
            BatchName = form.BudgetBatch.Name,
            PlanYear = form.BudgetBatch.PlanYear,
            BaselineYear = form.BudgetBatch.BaselineYear,
            OrganizationName = form.Organization.Name,
            Status = form.Status,
            DeviationThreshold = form.BudgetBatch.DeviationThreshold,
            VersionNumber = form.VersionNumber,
            ReadOnly = true,
            ReturnReason = form.ReturnReason,
            Lines = form.Lines.OrderBy(x => x.Subject.SortOrder).Select(line => new LineViewModel
            {
                ReportLineId = line.Id,
                SubjectId = line.SubjectId,
                SubjectName = line.Subject.Name,
                Category = line.Subject.Category,
                ExpenseType = line.ExpenseType,
                IsRequired = line.Subject.IsRequired,
                Budget2026 = line.Budget2026,
                Actual2026 = line.Actual2026,
                Budget2027 = line.Budget2027,
                Reason = line.Reason,
                ChangeAmount = BudgetCalculator.Change(line.Budget2027, line.Actual2026),
                ChangeRate = BudgetCalculator.Rate(line.Budget2027, line.Actual2026),
                NeedsReason = BudgetCalculator.NeedsReason(line.Budget2027, line.Actual2026,
                    form.BudgetBatch.DeviationThreshold)
            }).ToList()
        };

        ViewBag.Reviews = form.ReviewRecords.OrderByDescending(x => x.ReviewedAt).ToList();
        // 历史快照只读 JSON 中冻结的金额；科目名称通过 Subject 表查询，不使用当前明细替代历史值。
        ViewBag.FormVersions = await Db.FormVersions
            .AsNoTracking()
            .Where(x => x.FilingFormId == form.Id)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync();
        ViewBag.SubjectNames = await Db.Subjects
            .AsNoTracking()
            .ToDictionaryAsync(x => x.Id, x => x.Name);
        // 部门切换条：同一批次所有部门的单据和状态，审核员不用退回列表就能切到下一份
        ViewBag.Siblings = await BatchSiblingsAsync(form.BudgetBatchId);
        return View(vm);
    }

    /// <summary>同一批次的全部单据，顺序与审核列表一致（按部门）。</summary>
    private async Task<List<ReviewSibling>> BatchSiblingsAsync(int batchId)
        => await Db.FilingForms
            .AsNoTracking()
            .Where(x => x.BudgetBatchId == batchId)
            .OrderBy(x => x.OrganizationId)
            .Select(x => new ReviewSibling(x.Id, x.Organization.Name, x.Status))
            .ToListAsync();

    /// <summary>当前单据之后的下一份「已提交」单据（到末尾再从头找），没有则返回 null。</summary>
    private async Task<ReviewSibling?> NextPendingAsync(FilingForm current)
    {
        var siblings = await BatchSiblingsAsync(current.BudgetBatchId);
        var index = siblings.FindIndex(x => x.Id == current.Id);
        return siblings.Skip(index + 1).Concat(siblings.Take(Math.Max(index, 0)))
            .FirstOrDefault(x => x.Id != current.Id && x.Status == FormStatus.Submitted);
    }

    /// <summary>审核完一份后直接带到下一份待审；全部审完再回列表。</summary>
    private async Task<IActionResult> ToNextPendingAsync(FilingForm current, string done)
    {
        var next = await NextPendingAsync(current);
        if (next is null)
        {
            TempData["Message"] = done + "本批次已没有待审的单据。";
            return RedirectToAction(nameof(Index));
        }
        TempData["Message"] = done + "接着审核：" + next.OrganizationName + "。";
        return RedirectToAction(nameof(Details), new { id = next.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        var form = await LoadFormAsync(id);
        if (form is null || form.Status != FormStatus.Submitted)
        {
            // 部门在审核前撤回了单据（回到草稿）：说清楚原因，而不是只报状态不对
            TempData["Error"] = form?.Status == FormStatus.Draft
                ? "部门已撤回这张单据正在修改，等重新提交后再审核。"
                : "只有「已提交」状态的单据可以审核通过。";
            return RedirectToAction(nameof(Details), new { id });
        }

        var now = DateTime.Now;
        form.Status = FormStatus.Approved;
        form.ReviewedAt = now;
        form.ReviewedBy = User.Identity?.Name;
        form.VersionNumber++;
        Db.ReviewRecords.Add(new ReviewRecord
        {
            FilingFormId = form.Id,
            ReviewerName = User.Identity?.Name ?? "集团审核员",
            Decision = FormStatus.Approved,
            VersionNumber = form.VersionNumber,
            ReviewedAt = now
        });
        SaveVersionSnapshot(form, "审核通过");
        WriteLog("审核通过", form.FormNumber);
        await Db.SaveChangesAsync();

        return await ToNextPendingAsync(form, "已审核通过「" + form.Organization.Name + "」，单据已锁定。");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(int id, string? comments)
    {
        var form = await LoadFormAsync(id);
        if (form is null || form.Status != FormStatus.Submitted)
        {
            // 部门在审核前撤回了单据（回到草稿）：说清楚原因，而不是只报状态不对
            TempData["Error"] = form?.Status == FormStatus.Draft
                ? "部门已撤回这张单据正在修改，等重新提交后再审核。"
                : "只有「已提交」状态的单据可以打回。";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (string.IsNullOrWhiteSpace(comments))
        {
            TempData["Error"] = "打回必须填写审核意见。";
            return RedirectToAction(nameof(Details), new { id });
        }

        var now = DateTime.Now;
        form.Status = FormStatus.Returned;
        form.ReviewedAt = now;
        form.ReviewedBy = User.Identity?.Name;
        form.ReturnReason = comments.Trim();
        form.VersionNumber++;
        Db.ReviewRecords.Add(new ReviewRecord
        {
            FilingFormId = form.Id,
            ReviewerName = User.Identity?.Name ?? "集团审核员",
            Decision = FormStatus.Returned,
            Comments = comments.Trim(),
            VersionNumber = form.VersionNumber,
            ReviewedAt = now
        });
        SaveVersionSnapshot(form, "打回", comments.Trim());
        WriteLog("打回", form.FormNumber, comments.Trim());
        await Db.SaveChangesAsync();

        return await ToNextPendingAsync(form, "已打回「" + form.Organization.Name + "」，部门修改后会重新提交。");
    }

    private Task<FilingForm?> LoadFormAsync(int id)
        => Db.FilingForms
            .Include(x => x.Lines)
            .Include(x => x.Organization)
            .FirstOrDefaultAsync(x => x.Id == id)!;
}
