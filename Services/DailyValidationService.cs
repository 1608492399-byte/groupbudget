using GroupBudget.Data;
using GroupBudget.Models;
using Microsoft.EntityFrameworkCore;

namespace GroupBudget.Services;

/// <summary>
/// 日报底稿校验：摘要与金额成对、收费预收进收款列、收付互斥、余额勾稽。
/// 所有规则在服务端执行，页面只展示结果。
/// </summary>
public sealed class DailyValidationService
{
    private readonly ApplicationDbContext _db;

    public DailyValidationService(ApplicationDbContext db) => _db = db;

    public sealed record Issue(string Rule, string Message, string Level);

    /// <summary>逐行校验，返回问题列表；无问题返回空。</summary>
    public List<Issue> Validate(DailyReportRow row)
    {
        var issues = new List<Issue>();
        var summary = (row.Summary ?? string.Empty).Trim();
        var hasSummary = summary.Length > 0;
        var hasReceipt = row.Receipt != 0;
        var hasPayment = row.Payment != 0;

        if (hasSummary && !hasReceipt && !hasPayment)
            issues.Add(new Issue("摘要金额成对", "有摘要但未填写收款或付款金额", DailyIssueLevel.Error));
        if ((hasReceipt || hasPayment) && !hasSummary)
            issues.Add(new Issue("摘要金额成对", "有金额但未填写摘要", DailyIssueLevel.Error));

        // 收费、预收必须进收款列
        var chargeLike = summary.Contains("收费") || summary.Contains("预收") ||
                         summary.Contains("学费") || summary.Contains("保教费") ||
                         summary.Contains("学杂费") || summary.Contains("租金收入");
        if (chargeLike && hasPayment && !hasReceipt)
            issues.Add(new Issue("收费预收进收款列", "摘要含收费/预收类字样，金额必须填写在收款列，不得填付款列", DailyIssueLevel.Error));

        if (hasReceipt && hasPayment)
            issues.Add(new Issue("收付互斥", "同一行不能同时填写收款和付款金额", DailyIssueLevel.Error));

        // 账户明细行做余额勾稽；公司汇总行由多账户相加，不在此校验
        if (row.RowKind == "账户明细" && (hasReceipt || hasPayment))
        {
            var delta = row.OpeningBalance + row.Receipt - row.Payment - row.ClosingBalance;
            if (Math.Abs(delta) > 0.01m)
                issues.Add(new Issue("余额勾稽", $"上期余额 + 收款 − 付款 与本期余额相差 {delta:N2} 元", DailyIssueLevel.Warning));
        }
        return issues;
    }

    /// <summary>重新校验整份日报，替换检查表（保留未处理的旧记录由调用方清理）。</summary>
    public async Task<int> RevalidateAsync(int reportId)
    {
        var rows = await _db.DailyReportRows.Where(r => r.DailyReportId == reportId).ToListAsync();
        var existing = await _db.DailyReportChecks.Where(c => c.DailyReportId == reportId).ToListAsync();
        _db.DailyReportChecks.RemoveRange(existing);

        var count = 0;
        foreach (var row in rows)
        {
            foreach (var issue in Validate(row))
            {
                _db.DailyReportChecks.Add(new DailyReportCheck
                {
                    DailyReportId = reportId,
                    DailyReportRowId = row.Id,
                    Rule = issue.Rule,
                    Message = issue.Message,
                    Level = issue.Level,
                    IsResolved = false
                });
                count++;
            }
        }
        var report = await _db.DailyReports.FindAsync(reportId);
        if (report != null) report.IssueRows = rows.Count(r =>
            _db.DailyReportChecks.Local.Any(c => c.DailyReportRowId == r.Id && !c.IsResolved));
        await _db.SaveChangesAsync();
        return count;
    }

    /// <summary>判断指定日报是否可以上交：不允许存在未解决的错误级问题。</summary>
    public async Task<List<string>> BlockingIssuesAsync(int reportId)
    {
        var all = await (from c in _db.DailyReportChecks
                         join r in _db.DailyReportRows on c.DailyReportRowId equals r.Id
                         where c.DailyReportId == reportId && !c.IsResolved &&
                               c.Level == DailyIssueLevel.Error
                         orderby r.SourceRowNumber
                         select new { r.SourceRowNumber, c.Message })
                        .Take(20).ToListAsync();
        return all.Select(x => $"源表第 {x.SourceRowNumber} 行：{x.Message}").ToList();
    }
}
