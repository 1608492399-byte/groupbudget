using GroupBudget.Data;
using GroupBudget.Models;
using GroupBudget.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GroupBudget.Controllers;

/// <summary>部门填报员：只能看本部门、只能填 2027 预算数，2026 两列只读。</summary>
[Authorize(Roles = AppRoles.Filler)]
public class FilingController : AppControllerBase
{
    public FilingController(ApplicationDbContext db, UserManager<IdentityUser> userManager)
        : base(db, userManager) { }

    public async Task<IActionResult> Index()
    {
        var orgId = await CurrentOrganizationIdAsync();
        if (orgId is null)
        {
            ViewBag.Warning = "当前账号尚未绑定部门，请联系系统管理员在「账号与部门绑定」中设置。";
            return View(new List<FilingForm>());
        }

        // 未下发的批次对部门完全不可见
        var forms = await Db.FilingForms
            .Include(x => x.BudgetBatch)
            .Include(x => x.Organization)
            .Where(x => x.OrganizationId == orgId.Value &&
                        x.BudgetBatch.Status != BatchStatus.Draft &&
                        x.BudgetBatch.Status != BatchStatus.Archived)
            .OrderByDescending(x => x.BudgetBatchId)
            .ToListAsync();

        ViewBag.OrganizationName = (await Db.Organizations.FindAsync(orgId.Value))?.Name;
        return View(forms);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var orgId = await CurrentOrganizationIdAsync();
        var form = await LoadFormAsync(id);
        if (form is null || orgId is null || form.OrganizationId != orgId.Value)
            return Forbid();   // 接口层拒绝越权访问他部门数据

        return View(await BuildViewModelAsync(form, IsReadOnly(form)));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, FilingEditViewModel vm)
    {
        var orgId = await CurrentOrganizationIdAsync();
        var form = await LoadFormAsync(id);
        if (form is null || orgId is null || form.OrganizationId != orgId.Value)
            return Forbid();

        if (IsReadOnly(form))
        {
            ModelState.AddModelError("", "当前单据状态为「" + form.Status + "」，禁止修改。");
            return View(await BuildViewModelAsync(form, true));
        }

        if (form.BudgetBatch.Status != BatchStatus.Published)
        {
            ModelState.AddModelError("", "批次未开放填报（状态：" + form.BudgetBatch.Status + "），禁止修改。");
            return View(await BuildViewModelAsync(form, true));
        }

        // 保存草稿只校验金额格式和科目部门范围；偏差原因、必填科目留到「提交审核」时统一检查，
        // 填到一半也能随时保存，不丢数据
        ValidateLines(vm, form, forSubmit: false);
        await ValidateSubjectDepartmentScopesAsync(form);
        if (!ModelState.IsValid)
            return View(await BuildViewModelAsync(form, false, vm));

        ApplyLines(vm, form);

        // 版本号只在提交 / 打回 / 通过时变化（每次都留快照）；保存草稿不再 +1，避免历史版本跳号
        WriteLog("保存填报", form.FormNumber, $"V{form.VersionNumber}，共 {vm.Lines.Count} 行");
        await Db.SaveChangesAsync();

        TempData["Message"] = "已保存草稿。偏差原因和必填科目可以稍后补齐，提交审核时会统一检查。";
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>
    /// 自动保存草稿：填报页在用户停手 1–2 秒后调用，返回 JSON，页面不刷新。
    /// 规则与「保存草稿」相同：只校验金额格式和科目适用范围；偏差原因、必填科目留到提交时检查。
    /// 页面脚本失效时，「立即保存」按钮仍走上面的 Edit 表单提交。
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Autosave(int id, FilingEditViewModel vm)
    {
        var orgId = await CurrentOrganizationIdAsync();
        var form = await LoadFormAsync(id);
        if (form is null || orgId is null || form.OrganizationId != orgId.Value)
            return Forbid();

        if (IsReadOnly(form))
            return Conflict(new
            {
                ok = false,
                message = form.BudgetBatch.Status != BatchStatus.Published
                    ? "批次已不在填报期，不能再修改。"
                    : "单据已「" + form.Status + "」，不能再修改。"
            });

        ValidateLines(vm, form, forSubmit: false);
        await ValidateSubjectDepartmentScopesAsync(form);
        if (!ModelState.IsValid)
        {
            return BadRequest(new
            {
                ok = false,
                message = ModelState.Values.SelectMany(x => x.Errors).Select(x => x.ErrorMessage)
                    .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "有内容无法识别，暂未保存。",
                fields = ModelState.Where(x => x.Value!.Errors.Count > 0).Select(x => x.Key).ToList()
            });
        }

        var changed = ApplyLines(vm, form);
        if (changed > 0)
        {
            // 日志只增不改：同一人对同一张单子，10 分钟内的自动保存只记一条，避免每停一次手就写一行日志
            if (!await HasRecentSaveLogAsync(form))
                WriteLog("自动保存", form.FormNumber, $"V{form.VersionNumber}，本次 {changed} 行有改动");
            await Db.SaveChangesAsync();
        }

        // 保存时间由页面按用户电脑的时钟显示，不依赖服务器时区
        return Json(new { ok = true, changed });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int id, FilingEditViewModel? vm = null)
    {
        var orgId = await CurrentOrganizationIdAsync();
        var form = await LoadFormAsync(id);
        if (form is null || orgId is null || form.OrganizationId != orgId.Value)
            return Forbid();

        if (form.Status != FormStatus.Draft && form.Status != FormStatus.Returned)
        {
            TempData["Error"] = "只有草稿或已打回的单据可以提交。";
            return RedirectToAction(nameof(Edit), new { id });
        }

        if (form.BudgetBatch.Status != BatchStatus.Published)
        {
            TempData["Error"] = "批次未开放填报，不能提交。";
            return RedirectToAction(nameof(Edit), new { id });
        }

        // 从填报页点「提交」时会带上当前页面上的数据：先按草稿规则存下，再做提交校验。
        // 这样不必「先保存再提交」；即使提交校验没通过，刚填的内容也已经保存，不会丢。
        if (vm?.Lines.Count > 0)
        {
            ValidateLines(vm, form, forSubmit: false);
            await ValidateSubjectDepartmentScopesAsync(form);
            if (!ModelState.IsValid)
                return View(nameof(Edit), await BuildViewModelAsync(form, false, vm));

            if (ApplyLines(vm, form) > 0)
            {
                WriteLog("保存填报", form.FormNumber, $"V{form.VersionNumber}，提交前保存，共 {vm.Lines.Count} 行");
                await Db.SaveChangesAsync();
            }
        }

        // 提交时重新按数据库数据全量校验一次，不依赖上一次保存
        ModelState.Clear();
        var current = await BuildViewModelAsync(form, false);
        ValidateLines(current, form);
        await ValidateSubjectDepartmentScopesAsync(form);
        if (!ModelState.IsValid)
            return View(nameof(Edit), await BuildViewModelAsync(form, false));

        form.Status = FormStatus.Submitted;
        form.SubmittedAt = DateTime.Now;
        form.SubmittedBy = User.Identity?.Name;
        form.ReviewedAt = null;
        form.ReviewedBy = null;
        form.VersionNumber++;
        SaveVersionSnapshot(form, "提交");
        WriteLog("提交审核", form.FormNumber, $"V{form.VersionNumber}");
        await Db.SaveChangesAsync();

        TempData["Message"] = "已提交，等待集团审核。审核前如需修改，可以撤回。";
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>
    /// 撤回提交：集团还没审核（仍是「已提交」）时，填报员可以把单据拿回来继续修改。
    /// 代替提交前的「确认提交？」弹窗——提交不再需要确认，因为在审核前随时可以撤回。
    /// 撤回只改状态，不改数据；提交时的版本快照保留，日志留痕；重新提交时版本号照常 +1。
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(int id)
    {
        var orgId = await CurrentOrganizationIdAsync();
        var form = await LoadFormAsync(id);
        if (form is null || orgId is null || form.OrganizationId != orgId.Value)
            return Forbid();

        if (form.Status != FormStatus.Submitted)
        {
            TempData["Error"] = form.Status == FormStatus.Approved
                ? "单据已审核通过，不能撤回。"
                : "只有「已提交」且集团还没审核的单据可以撤回。";
            return RedirectToAction(nameof(Edit), new { id });
        }

        if (form.BudgetBatch.Status != BatchStatus.Published)
        {
            TempData["Error"] = "批次已不在填报期，不能撤回。";
            return RedirectToAction(nameof(Edit), new { id });
        }

        form.Status = FormStatus.Draft;
        form.SubmittedAt = null;
        form.SubmittedBy = null;
        WriteLog("撤回提交", form.FormNumber, $"V{form.VersionNumber}");
        await Db.SaveChangesAsync();

        TempData["Message"] = "已撤回，可以继续修改，改好后重新提交。";
        return RedirectToAction(nameof(Edit), new { id });
    }

    private async Task<FilingForm?> LoadFormAsync(int id)
        => await Db.FilingForms
            .Include(x => x.BudgetBatch)
            .Include(x => x.Organization)
            .Include(x => x.Lines).ThenInclude(x => x.Subject)
            .FirstOrDefaultAsync(x => x.Id == id);

    /// <summary>
    /// 把页面上的 2027 预算数和原因写入单据明细，返回实际有变化的行数。
    /// 2026 两列完全以数据库中的快照为准，忽略前端传值。
    /// </summary>
    private static int ApplyLines(FilingEditViewModel vm, FilingForm form)
    {
        var changed = 0;
        foreach (var input in vm.Lines)
        {
            var line = form.Lines.FirstOrDefault(x => x.Id == input.ReportLineId);
            if (line is null) continue;
            var reason = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim();
            if (line.Budget2027 == input.Budget2027 && line.Reason == reason) continue;
            line.Budget2027 = input.Budget2027;
            line.Reason = reason;
            changed++;
        }
        return changed;
    }

    private async Task<bool> HasRecentSaveLogAsync(FilingForm form)
    {
        var since = DateTime.Now.AddMinutes(-10);
        var user = User.Identity?.Name;
        return await Db.OperationLogs.AnyAsync(x =>
            x.UserName == user && x.Target == form.FormNumber &&
            (x.Action == "自动保存" || x.Action == "保存填报") && x.CreatedAt >= since);
    }

    private static bool IsReadOnly(FilingForm form)
        => form.Status == FormStatus.Submitted || form.Status == FormStatus.Approved ||
           form.BudgetBatch.Status != BatchStatus.Published;

    private async Task ValidateSubjectDepartmentScopesAsync(FilingForm form)
    {
        var subjectIds = form.Lines.Select(x => x.SubjectId).Distinct().ToList();
        var scopes = await Db.SubjectDepartmentScopes
            .Where(x => subjectIds.Contains(x.SubjectId))
            .ToListAsync();
        var scopesBySubject = scopes.GroupBy(x => x.SubjectId)
            .ToDictionary(x => x.Key, x => x.Select(scope => scope.OrganizationId).ToHashSet());

        foreach (var line in form.Lines.GroupBy(x => x.SubjectId).Select(x => x.First()))
        {
            if (scopesBySubject.TryGetValue(line.SubjectId, out var organizationIds) &&
                !organizationIds.Contains(form.OrganizationId))
            {
                ModelState.AddModelError("",
                    $"科目「{line.Subject.Name}」不适用于当前部门，不能保存或提交该单据。");
            }
        }
    }

    private async Task<FilingEditViewModel> BuildViewModelAsync(
        FilingForm form, bool readOnly, FilingEditViewModel? posted = null)
    {
        var subjectIds = form.Lines.Select(x => x.SubjectId).Distinct().ToList();
        var scopes = await Db.SubjectDepartmentScopes
            .Where(x => subjectIds.Contains(x.SubjectId))
            .ToListAsync();
        var configuredSubjectIds = scopes.Select(x => x.SubjectId).ToHashSet();
        var applicableSubjectIds = scopes.Where(x => x.OrganizationId == form.OrganizationId)
            .Select(x => x.SubjectId).ToHashSet();

        var lines = form.Lines
            .Where(line => !configuredSubjectIds.Contains(line.SubjectId) || applicableSubjectIds.Contains(line.SubjectId))
            .OrderBy(x => x.Subject.SortOrder)
            .Select(line =>
            {
                var input = posted?.Lines.FirstOrDefault(x => x.ReportLineId == line.Id);
                var budget2027 = input?.Budget2027 ?? line.Budget2027;
                var reason = input?.Reason ?? line.Reason;
                return new LineViewModel
                {
                    ReportLineId = line.Id,
                    SubjectId = line.SubjectId,
                    ExpenseType = line.ExpenseType,
                    SubjectName = line.Subject.Name,
                    Category = line.Subject.Category,
                    IsRequired = line.Subject.IsRequired,
                    Budget2026 = line.Budget2026,
                    Actual2026 = line.Actual2026,
                    Budget2027 = budget2027,
                    Reason = reason,
                    ChangeAmount = BudgetCalculator.Change(budget2027, line.Actual2026),
                    ChangeRate = BudgetCalculator.Rate(budget2027, line.Actual2026),
                    NeedsReason = BudgetCalculator.NeedsReason(budget2027, line.Actual2026,
                        form.BudgetBatch.DeviationThreshold)
                };
            }).ToList();

        return new FilingEditViewModel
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
            ReadOnly = readOnly,
            ReturnReason = form.ReturnReason,
            Lines = lines
        };
    }

    /// <summary>服务端强制校验：金额合法性；提交时（forSubmit）另查偏差原因、必填科目。</summary>
    private void ValidateLines(FilingEditViewModel vm, FilingForm form, bool forSubmit = true)
    {
        foreach (var input in vm.Lines)
        {
            var line = form.Lines.FirstOrDefault(x => x.Id == input.ReportLineId);
            if (line is null)
            {
                ModelState.AddModelError("", "提交数据中包含不存在的明细行，请刷新页面重试。");
                continue;
            }

            if (!BudgetCalculator.IsValidAmount(input.Budget2027))
            {
                ModelState.AddModelError($"Lines[{vm.Lines.IndexOf(input)}].Budget2027",
                    $"「{line.Subject.Name}」的 2027 预算数必须 ≥ 0 且最多两位小数。");
                continue;
            }

            // 以下两项只在提交时强制；保存草稿允许空白和未写原因
            if (!forSubmit)
                continue;

            if (line.Subject.IsRequired && input.Budget2027 == 0m)
                ModelState.AddModelError($"Lines[{vm.Lines.IndexOf(input)}].Budget2027",
                    $"「{line.Subject.Name}」为必填科目，金额不能为 0。");

            if (BudgetCalculator.NeedsReason(input.Budget2027, line.Actual2026,
                    form.BudgetBatch.DeviationThreshold) && string.IsNullOrWhiteSpace(input.Reason))
            {
                ModelState.AddModelError($"Lines[{vm.Lines.IndexOf(input)}].Reason",
                    $"「{line.Subject.Name}」与 2026 决算数偏差超过 " +
                    $"{form.BudgetBatch.DeviationThreshold:P0}，必须填写增减原因。");
            }
        }
    }
}
