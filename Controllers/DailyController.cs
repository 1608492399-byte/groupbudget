using GroupBudget.Data;
using GroupBudget.Models;
using GroupBudget.Services;
using GroupBudget.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GroupBudget.Controllers;

/// <summary>
/// 日报填报：按权限填写当天底稿，服务端校验后自检上交，管理员复核退回。
/// </summary>
[Authorize]
public sealed class DailyController : AppControllerBase
{
    private readonly DailyValidationService _validator;

    public DailyController(ApplicationDbContext db, UserManager<IdentityUser> userManager,
        DailyValidationService validator) : base(db, userManager) => _validator = validator;

    public sealed class SaveRowRequest
    {
        public string? Summary { get; set; }
        public string? Receipt { get; set; }
        public string? Payment { get; set; }
        public string? OpeningBalance { get; set; }
        public string? ClosingBalance { get; set; }
        public string? AvailableBalance { get; set; }
        public string? BankBrief { get; set; }
        public string? AccountNature { get; set; }
        public string? AccountPurpose { get; set; }
        public string? Frequency { get; set; }
    }

    private async Task<DailyScope> ScopeAsync()
    {
        var userId = UserManager.GetUserId(User) ?? string.Empty;
        var isAdmin = User.IsInRole(AppRoles.Admin);
        var scope = new DailyScope
        {
            IsAdmin = isAdmin,
            UserId = userId,
            UserName = User.Identity?.Name ?? string.Empty
        };
        if (!isAdmin)
        {
            scope.UnitIds = await Db.FundAccountBindings
                .Where(x => x.UserId == userId).Select(x => x.FundUnitId).ToListAsync();
            var units = await Db.FundUnits.AsNoTracking().ToListAsync();
            var expanded = new HashSet<int>(scope.UnitIds);
            foreach (var id in scope.UnitIds)
            {
                var stack = new Stack<int>(); stack.Push(id);
                while (stack.Count > 0)
                {
                    var cur = stack.Pop();
                    foreach (var child in units.Where(x => x.ParentId == cur))
                        if (expanded.Add(child.Id)) stack.Push(child.Id);
                }
            }
            scope.UnitIds = expanded.ToList();
        }
        return scope;
    }

    public async Task<IActionResult> Index(int? year)
    {
        var scope = await ScopeAsync();
        var query = Db.DailyReports.AsNoTracking();
        if (!scope.CanSeeAll)
            query = query.Where(x => x.Rows.Any(r => r.FundUnitId != null && scope.UnitIds.Contains(r.FundUnitId.Value)));
        if (year.HasValue)
            query = query.Where(x => x.ReportDate.Year == year.Value);

        var reports = await query.OrderByDescending(x => x.ReportDate).ToListAsync();
        var allYears = await Db.DailyReports.Select(x => x.ReportDate.Year).Distinct().OrderByDescending(x => x).ToListAsync();
        return View(new DailyListViewModel
        {
            Reports = reports, Scope = scope, Year = year, Years = allYears
        });
    }

    public async Task<IActionResult> Fill(int id, int? unitFilter, string? message, string? error)
    {
        var scope = await ScopeAsync();
        var report = await Db.DailyReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (report == null) return NotFound();

        var rowQuery = Db.DailyReportRows.AsNoTracking().Where(x => x.DailyReportId == id);
        if (!scope.CanSeeAll)
            rowQuery = rowQuery.Where(x => x.FundUnitId != null && scope.UnitIds.Contains(x.FundUnitId.Value));
        if (unitFilter.HasValue && (scope.CanSeeAll || scope.UnitIds.Contains(unitFilter.Value)))
            rowQuery = rowQuery.Where(x => x.FundUnitId == unitFilter.Value);

        var rows = await rowQuery.OrderBy(x => x.SourceRowNumber).ToListAsync();
        var unitIdsInRows = rows.Where(x => x.FundUnitId.HasValue).Select(x => x.FundUnitId.GetValueOrDefault()).Distinct().ToList();
        var units = await Db.FundUnits.AsNoTracking()
            .Where(x => unitIdsInRows.Contains(x.Id)).OrderBy(x => x.Name).ToListAsync();
        var issues = await Db.DailyReportChecks.AsNoTracking()
            .Where(x => x.DailyReportId == id && !x.IsResolved)
            .OrderBy(x => x.DailyReportRowId).ToListAsync();
        var rowMap = rows.ToDictionary(x => x.Id);
        foreach (var issue in issues)
            if (rowMap.TryGetValue(issue.DailyReportRowId, out var sourceRow))
                issue.SourceRowNumber = sourceRow.SourceRowNumber;
        var submissions = await Db.DailyReportSubmissions.AsNoTracking()
            .Where(x => x.DailyReportId == id).OrderByDescending(x => x.SubmittedAt).ToListAsync();

        return View(new DailyFillViewModel
        {
            Report = report, Scope = scope, Rows = rows, Issues = issues,
            Submissions = submissions, Units = units, UnitFilter = unitFilter,
            Message = message, Error = error
        });
    }

    [HttpPost]
    public async Task<IActionResult> SaveRow(int id, [FromBody] SaveRowRequest req)
    {
        var scope = await ScopeAsync();
        var row = await Db.DailyReportRows.FirstOrDefaultAsync(x => x.Id == id);
        if (row == null) return Json(new { ok = false, error = "行不存在" });
        if (row.IsLocked) return Json(new { ok = false, error = "该行已锁定，不能修改" });
        if (!scope.CanSeeAll && (!row.FundUnitId.HasValue || !scope.UnitIds.Contains(row.FundUnitId.Value)))
            return Json(new { ok = false, error = "无权修改该行" });

        decimal Parse(string? s)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Trim() == "-") return 0m;
            return decimal.TryParse(s.Trim().Replace(",", ""), out var v) ? v : 0m;
        }

        row.Summary = string.IsNullOrWhiteSpace(req.Summary) ? null : req.Summary.Trim();
        row.Receipt = Parse(req.Receipt);
        row.Payment = Parse(req.Payment);
        row.OpeningBalance = Parse(req.OpeningBalance);
        row.ClosingBalance = Parse(req.ClosingBalance);
        row.AvailableBalance = Parse(req.AvailableBalance);
        row.BankBrief = req.BankBrief?.Trim();
        row.AccountNature = req.AccountNature?.Trim();
        row.AccountPurpose = req.AccountPurpose?.Trim();
        row.Frequency = req.Frequency?.Trim();
        row.Status = string.IsNullOrEmpty(row.Summary) && row.Receipt == 0 && row.Payment == 0
            ? DailyRowStatus.Pending : DailyRowStatus.Filled;
        row.FilledBy = User.Identity?.Name;
        row.FilledAt = DateTime.Now;
        await Db.SaveChangesAsync();
        await _validator.RevalidateAsync(row.DailyReportId);
        return Json(new { ok = true, status = row.Status });
    }

    [HttpPost]
    public async Task<IActionResult> RunCheck(int id)
    {
        var count = await _validator.RevalidateAsync(id);
        return RedirectToAction(nameof(Fill), new { id, message = $"检查完成，发现 {count} 条待处理问题" });
    }

    [HttpPost]
    public async Task<IActionResult> Submit(int id, string? note)
    {
        var scope = await ScopeAsync();
        var blocking = await _validator.BlockingIssuesAsync(id);
        if (blocking.Count > 0)
            return RedirectToAction(nameof(Fill), new
            {
                id,
                error = "存在 " + blocking.Count + " 条错误，请修正后再上交： " + string.Join("；", blocking.Take(3))
            });

        var report = await Db.DailyReports.FindAsync(id);
        if (report == null) return NotFound();
        Db.DailyReportSubmissions.Add(new DailyReportSubmission
        {
            DailyReportId = id,
            SubmitterId = scope.UserId,
            SubmitterName = User.Identity?.Name ?? scope.UserName,
            Note = note,
            Status = "已上交"
        });
        report.Status = DailyReportStatus.Submitted;
        report.SubmittedBy = User.Identity?.Name;
        report.SubmittedAt = DateTime.Now;
        foreach (var row in Db.DailyReportRows.Where(x => x.DailyReportId == id))
            row.IsLocked = true;
        WriteLog("日报上交", report.ReportDate.ToString("yyyy-MM-dd"), note);
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Fill), new { id, message = "已上交，等待管理员复核" });
    }

    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Review(int id)
    {
        var report = await Db.DailyReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (report == null) return NotFound();
        var submissions = await Db.DailyReportSubmissions.AsNoTracking()
            .Where(x => x.DailyReportId == id).OrderByDescending(x => x.SubmittedAt).ToListAsync();
        var issues = await (from c in Db.DailyReportChecks.AsNoTracking()
                            join r in Db.DailyReportRows.AsNoTracking() on c.DailyReportRowId equals r.Id
                            where c.DailyReportId == id && !c.IsResolved
                            orderby r.SourceRowNumber
                            select new DailyReportCheck
                            {
                                Id = c.Id, DailyReportId = c.DailyReportId, DailyReportRowId = c.DailyReportRowId,
                                Rule = c.Rule, Message = c.Message, Level = c.Level,
                                IsResolved = c.IsResolved, CreatedAt = c.CreatedAt,
                                SourceRowNumber = r.SourceRowNumber
                            }).Take(100).ToListAsync();
        return View(new DailyReviewViewModel
        {
            Report = report, Submissions = submissions, Issues = issues,
            TotalRows = report.TotalRows, FilledRows = report.FilledRows
        });
    }

    [HttpPost]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Return(int id, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return RedirectToAction(nameof(Review), new { id });
        var report = await Db.DailyReports.FindAsync(id);
        if (report == null) return NotFound();
        report.Status = DailyReportStatus.Returned;
        foreach (var row in Db.DailyReportRows.Where(x => x.DailyReportId == id))
            row.IsLocked = false;
        var last = await Db.DailyReportSubmissions
            .Where(x => x.DailyReportId == id && x.Status == "已上交")
            .OrderByDescending(x => x.SubmittedAt).FirstOrDefaultAsync();
        if (last != null)
        {
            last.Status = "已退回";
            last.ReviewerId = UserManager.GetUserId(User);
            last.ReviewedAt = DateTime.Now;
            last.ReviewNote = reason;
        }
        WriteLog("日报退回", report.ReportDate.ToString("yyyy-MM-dd"), reason);
        await Db.SaveChangesAsync();
        return RedirectToAction(nameof(Review), new { id });
    }
}
