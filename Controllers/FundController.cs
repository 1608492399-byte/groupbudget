using GroupBudget.Data;
using GroupBudget.Models;
using GroupBudget.Services;
using GroupBudget.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Cryptography;

namespace GroupBudget.Controllers;

/// <summary>
/// 资金报表：四级组织筛选、集团资金变动、历史数据与图表分析。
/// 资金查看员只能访问自己绑定的单位及其下级；集团角色可看全部。
/// </summary>
[Authorize(Roles = AppRoles.Admin + "," + AppRoles.Reviewer + "," + FundRoles.Viewer)]
public sealed class FundController : AppControllerBase
{
    private const long MaxUploadBytes = 20 * 1024 * 1024;
    private const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private readonly IMemoryCache _cache;
    private readonly FundImportService _importService;

    public FundController(
        ApplicationDbContext db,
        UserManager<IdentityUser> userManager,
        IMemoryCache cache,
        FundImportService importService)
        : base(db, userManager)
    {
        _cache = cache;
        _importService = importService;
    }

    public async Task<IActionResult> Index(int? boardId, int? companyId, int? campusId,
        int? year, int? monthFrom, int? monthTo, string? cashFlowSummary)
    {
        var units = await LoadVisibleUnitsAsync();
        var visibleIds = units.Select(x => x.Id).ToHashSet();
        var boards = units.Where(x => x.Level == FundUnitLevels.Board).OrderBy(x => x.SortOrder).ToList();
        var companies = units.Where(x => x.Level == FundUnitLevels.Company &&
            (!boardId.HasValue || IsDescendantOf(x, boardId.Value, units)))
            .OrderBy(x => x.SortOrder).ToList();
        var campuses = units.Where(x => x.Level == FundUnitLevels.Campus &&
            (!companyId.HasValue || IsDescendantOf(x, companyId.Value, units)))
            .OrderBy(x => x.SortOrder).ToList();

        var focusId = campusId ?? companyId ?? boardId;
        HashSet<int> scopeIds;
        string scopeName;
        if (focusId.HasValue && visibleIds.Contains(focusId.Value))
        {
            scopeIds = WithDescendants(focusId.Value, units);
            scopeName = units.First(x => x.Id == focusId.Value).Name;
        }
        else
        {
            scopeIds = visibleIds;
            scopeName = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Reviewer)
                ? "集团全部" : "本单位及下级";
        }

        var query = Db.FundFlows.AsNoTracking()
            .Include(x => x.FundUnit)
            .Include(x => x.ImportBatch)
            .Where(x => scopeIds.Contains(x.FundUnitId));
        if (year.HasValue) query = query.Where(x => x.FiscalYear == year.Value);
        if (monthFrom.HasValue) query = query.Where(x => x.FiscalMonth >= monthFrom.Value);
        if (monthTo.HasValue) query = query.Where(x => x.FiscalMonth <= monthTo.Value);
        if (!string.IsNullOrWhiteSpace(cashFlowSummary))
            query = query.Where(x => x.CashFlowSummary == cashFlowSummary);

        var flows = await query.OrderBy(x => x.OccurredAt).ThenBy(x => x.Id).ToListAsync();
        var unitNames = units.ToDictionary(x => x.Id, x => x.Name);

        var running = 0m;
        var rows = new List<FundFlowRowViewModel>(flows.Count);
        foreach (var flow in flows)
        {
            running += flow.IncomeAmount - flow.ExpenseAmount;
            rows.Add(new FundFlowRowViewModel
            {
                Id = flow.Id,
                OccurredAt = flow.OccurredAt,
                UnitName = flow.FundUnit.Name,
                Summary = flow.Summary,
                BusinessType = flow.BusinessType,
                CashFlowSummary = flow.CashFlowSummary,
                Income = flow.IncomeAmount,
                Expense = flow.ExpenseAmount,
                Balance = running,
                VoucherNo = flow.VoucherNo,
                Counterparty = flow.Counterparty,
                SourceRowNumber = flow.SourceRowNumber,
                ImportBatchName = flow.ImportBatch?.FileName ?? string.Empty
            });
        }

        var monthly = flows
            .GroupBy(x => new { x.FiscalYear, x.FiscalMonth })
            .OrderBy(x => x.Key.FiscalYear).ThenBy(x => x.Key.FiscalMonth)
            .Select(g => new FundMonthlyPoint
            {
                Year = g.Key.FiscalYear,
                Month = g.Key.FiscalMonth,
                Income = g.Sum(x => x.IncomeAmount),
                Expense = g.Sum(x => x.ExpenseAmount)
            }).ToList();
        var monthBalance = 0m;
        foreach (var point in monthly)
        {
            monthBalance += point.Net;
            point.Balance = monthBalance;
        }

        var byUnit = flows.GroupBy(x => x.FundUnitId)
            .Select(g => new FundUnitPoint
            {
                Name = unitNames.TryGetValue(g.Key, out var name) ? name : g.First().FundUnit.Name,
                Income = g.Sum(x => x.IncomeAmount),
                Expense = g.Sum(x => x.ExpenseAmount)
            }).OrderByDescending(x => x.Income + x.Expense).ToList();

        var byCategory = flows.Where(x => x.IncomeAmount > 0m)
            .GroupBy(x => string.IsNullOrWhiteSpace(x.BusinessType) ? "未分类" : x.BusinessType!)
            .Select(g => new FundCategoryPoint { Name = g.Key, Amount = g.Sum(x => x.IncomeAmount) })
            .OrderByDescending(x => x.Amount).ToList();

        var model = new FundReportViewModel
        {
            Balance = await BuildBalanceAsync(scopeIds, units),
            Units = units,
            Boards = boards,
            Companies = companies,
            Campuses = campuses,
            BoardId = boardId,
            CompanyId = companyId,
            CampusId = campusId,
            Year = year,
            MonthFrom = monthFrom,
            MonthTo = monthTo,
            CashFlowSummary = cashFlowSummary,
            CashFlowSummaries = await Db.FundFlows.AsNoTracking()
                .Where(x => x.CashFlowSummary != null && x.CashFlowSummary != "")
                .Select(x => x.CashFlowSummary!).Distinct().OrderBy(x => x).ToListAsync(),
            ScopeName = scopeName,
            AvailableYears = await Db.FundFlows.AsNoTracking()
                .Select(x => x.FiscalYear).Distinct().OrderByDescending(x => x).ToListAsync(),
            TotalIncome = flows.Sum(x => x.IncomeAmount),
            TotalExpense = flows.Sum(x => x.ExpenseAmount),
            RowCount = flows.Count,
            Rows = rows,
            Monthly = monthly,
            ByUnit = byUnit,
            ByCategory = byCategory,
            CanManage = User.IsInRole(AppRoles.Admin),
            Message = TempData["Message"] as string
        };
        return View(model);
    }

    public async Task<IActionResult> History(int? year, int? boardId, int? companyId, int? campusId)
    {
        var units = await LoadVisibleUnitsAsync();
        var visibleIds = units.Select(x => x.Id).ToHashSet();
        var boards = units.Where(x => x.Level == FundUnitLevels.Board).OrderBy(x => x.SortOrder).ToList();
        var focusId = campusId ?? companyId ?? boardId;
        var scopeIds = focusId.HasValue && visibleIds.Contains(focusId.Value)
            ? WithDescendants(focusId.Value, units) : visibleIds;

        var allFlows = await Db.FundFlows.AsNoTracking()
            .Include(x => x.FundUnit).Include(x => x.ImportBatch)
            .Where(x => scopeIds.Contains(x.FundUnitId)).ToListAsync();

        var yearSummaries = allFlows.GroupBy(x => x.FiscalYear)
            .OrderByDescending(x => x.Key)
            .Select(g => new FundYearSummary
            {
                Year = g.Key,
                RowCount = g.Count(),
                Income = g.Sum(x => x.IncomeAmount),
                Expense = g.Sum(x => x.ExpenseAmount)
            }).ToList();

        var selectedYear = year ?? yearSummaries.FirstOrDefault()?.Year ?? DateTime.Now.Year;
        var flows = allFlows.Where(x => x.FiscalYear == selectedYear)
            .OrderBy(x => x.OccurredAt).ThenBy(x => x.Id).ToList();

        var running = 0m;
        var rows = flows.Select(flow =>
        {
            running += flow.IncomeAmount - flow.ExpenseAmount;
            return new FundFlowRowViewModel
            {
                OccurredAt = flow.OccurredAt,
                UnitName = flow.FundUnit.Name,
                Summary = flow.Summary,
                BusinessType = flow.BusinessType,
                CashFlowSummary = flow.CashFlowSummary,
                Income = flow.IncomeAmount,
                Expense = flow.ExpenseAmount,
                Balance = running,
                VoucherNo = flow.VoucherNo,
                Counterparty = flow.Counterparty,
                ImportBatchName = flow.ImportBatch?.FileName ?? string.Empty
            };
        }).ToList();

        var monthly = flows.GroupBy(x => x.FiscalMonth).OrderBy(x => x.Key)
            .Select(g => new FundMonthlyPoint
            {
                Year = selectedYear,
                Month = g.Key,
                Income = g.Sum(x => x.IncomeAmount),
                Expense = g.Sum(x => x.ExpenseAmount)
            }).ToList();
        var monthBalance = 0m;
        foreach (var point in monthly)
        {
            monthBalance += point.Net;
            point.Balance = monthBalance;
        }

        var model = new FundHistoryViewModel
        {
            Years = yearSummaries.Select(x => x.Year).ToList(),
            SelectedYear = selectedYear,
            ScopeName = focusId.HasValue && visibleIds.Contains(focusId.Value)
                ? units.First(x => x.Id == focusId.Value).Name
                : "集团全部",
            Boards = boards,
            BoardId = boardId,
            CompanyId = companyId,
            CampusId = campusId,
            YearSummaries = yearSummaries,
            Monthly = monthly,
            Rows = rows
        };
        return View(model);
    }

    /// <summary>
    /// 资金日报明细时间轴：选一家公司，按日期看它每天的余额与收付款走势，
    /// 点某天展开该公司的账户余额明细与当日资金流水。
    /// 口径与 Daily.Fill 一致：余额取「公司汇总」行、收付取「资金流水」行。
    /// </summary>
    public async Task<IActionResult> Timeline(int? companyId, int? year, int? month)
    {
        var units = await LoadVisibleUnitsAsync();
        var visibleIds = units.Select(x => x.Id).ToHashSet();
        var companies = units.Where(x => x.Level == FundUnitLevels.Company)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToList();

        var model = new FundTimelineViewModel
        {
            Companies = companies,
            CompanyId = companyId,
            Year = year,
            Month = month,
            AvailableYears = await Db.DailyReports.AsNoTracking()
                .Select(x => x.ReportDate.Year).Distinct().OrderByDescending(x => x).ToListAsync(),
            CanManage = User.IsInRole(AppRoles.Admin),
            Message = TempData["Message"] as string
        };

        if (companyId.HasValue && visibleIds.Contains(companyId.Value))
        {
            var company = units.First(x => x.Id == companyId.Value);
            model.CompanyName = company.Name;
            model.ScopeName = company.Name;

            // 该公司全部日报行（含公司汇总 / 账户明细 / 资金流水）
            var rowQuery = Db.DailyReportRows.AsNoTracking()
                .Where(x => x.FundUnitId == companyId.Value);
            if (year.HasValue) rowQuery = rowQuery.Where(x => x.Report.ReportDate.Year == year.Value);
            if (month.HasValue) rowQuery = rowQuery.Where(x => x.Report.ReportDate.Month == month.Value);

            var rows = await rowQuery
                .OrderBy(x => x.Report.ReportDate).ThenBy(x => x.SourceRowNumber)
                .Select(x => new
                {
                    x.Report.ReportDate,
                    x.Report.Id,
                    x.RowKind,
                    x.Company,
                    x.BankBrief,
                    x.AccountNature,
                    x.DistributionRank,
                    x.OpeningBalance,
                    x.ClosingBalance,
                    x.AvailableBalance,
                    x.UnavailableBalance,
                    x.ClosingDetail,
                    x.AvailableDetailAmount,
                    x.Receipt,
                    x.Payment,
                    x.Summary,
                    x.SourceRowNumber
                })
                .ToListAsync();

            var days = new List<FundTimelineDay>();
            foreach (var g in rows.GroupBy(x => x.ReportDate).OrderBy(x => x.Key))
            {
                var items = g.ToList();
                var summary = items.Where(x => x.RowKind == "公司汇总").ToList();
                var flows = items.Where(x => x.RowKind == "资金流水").ToList();
                // 账户级明细：带「银行简称」的账户行，取本期余额明细/可用余额明细
                var accounts = items
                    .Where(x => x.RowKind == "账户明细" && !string.IsNullOrWhiteSpace(x.BankBrief))
                    .Select(x => new FundTimelineAccountRow
                    {
                        Bank = x.BankBrief!,
                        Nature = x.AccountNature,
                        Distribution = x.DistributionRank,
                        Closing = x.ClosingDetail,
                        Available = x.AvailableDetailAmount,
                        Unavailable = x.UnavailableBalance
                    })
                    .Where(x => x.Closing != 0m || x.Available != 0m || x.Unavailable != 0m)
                    .OrderByDescending(x => x.Closing)
                    .ToList();

                days.Add(new FundTimelineDay
                {
                    Date = g.Key,
                    ReportId = g.First().Id,
                    Opening = summary.Sum(x => x.OpeningBalance),
                    Closing = summary.Sum(x => x.ClosingBalance),
                    Available = summary.Sum(x => x.AvailableBalance),
                    Unavailable = summary.Sum(x => x.UnavailableBalance),
                    Receipt = flows.Sum(x => x.Receipt),
                    Payment = flows.Sum(x => x.Payment),
                    Accounts = accounts,
                    Flows = flows
                        .Where(x => x.Receipt != 0m || x.Payment != 0m)
                        .OrderBy(x => x.SourceRowNumber)
                        .Select(x => new FundTimelineFlowRow
                        {
                            Summary = x.Summary ?? string.Empty,
                            Receipt = x.Receipt,
                            Payment = x.Payment
                        })
                        .ToList()
                });
            }

            model.Days = days;
        }

        return View(model);
    }

    // ---------------------------------------------------------------- 导入

    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Import()
    {
        var model = new FundImportPageViewModel
        {
            Batches = await Db.FundImportBatches.OrderByDescending(x => x.ImportedAt).Take(30).ToListAsync(),
            Units = await Db.FundUnits.Where(x => x.IsActive).OrderBy(x => x.SortOrder).ToListAsync(),
            Message = TempData["Message"] as string,
            ErrorText = TempData["Errors"] as string
        };
        return View(model);
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpGet]
    public async Task<IActionResult> DownloadTemplate()
    {
        var units = await Db.FundUnits.Where(x => x.IsActive).OrderBy(x => x.SortOrder).ToListAsync();
        var bytes = ExcelTemplateBuilder.BuildFundTemplate(units);
        return File(bytes, XlsxContentType, $"资金流水导入模板_{DateTime.Now:yyyyMMdd}.xlsx");
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> Preview(IFormFile? file, string? sheetName)
    {
        if (file is null || file.Length == 0)
        {
            TempData["Message"] = "请选择 Excel 文件。";
            return RedirectToAction(nameof(Import));
        }
        if (file.Length > MaxUploadBytes || !IsExcel(Path.GetFileName(file.FileName)))
        {
            await RecordFailedImportAsync(file.FileName, "未读取", 0, "仅支持不超过 20 MB 的 .xls / .xlsx 文件。");
            TempData["Message"] = "仅支持不超过 20 MB 的 .xls / .xlsx 文件。";
            return RedirectToAction(nameof(Import));
        }

        try
        {
            await using var memory = new MemoryStream();
            await file.CopyToAsync(memory);
            var bytes = memory.ToArray();
            var units = await Db.FundUnits.AsNoTracking().ToListAsync();
            var preview = _importService.Preview(bytes, sheetName, units);
            if (!preview.IsStructureValid)
                await RecordFailedImportAsync(file.FileName, preview.SelectedSheetName,
                    preview.TotalRows, string.Join("；", preview.Errors.Select(x => x.Message)));

            var token = Guid.NewGuid().ToString("N");
            _cache.Set(CacheKey(token), new PendingFundImport
            {
                UserId = UserManager.GetUserId(User) ?? string.Empty,
                FileName = Path.GetFileName(file.FileName),
                Content = bytes,
                Preview = preview
            }, TimeSpan.FromMinutes(30));
            return PreviewViewAsync(token, null);
        }
        catch (Exception ex)
        {
            await RecordFailedImportAsync(file.FileName, "未读取", 0, "Excel 文件读取失败：" + ex.Message);
            TempData["Message"] = "Excel 文件读取失败，请确认文件有效且未损坏。";
            return RedirectToAction(nameof(Import));
        }
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PreviewSheet(string token, string sheetName)
    {
        var pending = GetPending(token);
        if (pending is null || pending.UserId != UserManager.GetUserId(User))
        {
            TempData["Message"] = "预览已过期，请重新上传文件。";
            return RedirectToAction(nameof(Import));
        }

        try
        {
            var units = await Db.FundUnits.AsNoTracking().ToListAsync();
            pending.Preview = _importService.Preview(pending.Content, sheetName, units);
            _cache.Set(CacheKey(token), pending, TimeSpan.FromMinutes(30));
        }
        catch (Exception ex)
        {
            return PreviewViewAsync(token, "工作表读取失败：" + ex.Message);
        }
        return PreviewViewAsync(token, null);
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(string token)
    {
        var pending = GetPending(token);
        if (pending is null || pending.UserId != UserManager.GetUserId(User))
        {
            TempData["Message"] = "预览已过期，请重新上传文件。";
            return RedirectToAction(nameof(Import));
        }
        if (!pending.Preview.IsStructureValid || pending.Preview.Rows.Count == 0)
        {
            TempData["Message"] = "没有可导入的有效数据行，未写入资金流水。";
            _cache.Remove(CacheKey(token));
            return RedirectToAction(nameof(Import));
        }

        try
        {
            // 按「单位+日期+摘要+金额+凭证号」去重，重复上传不会把同一笔资金记两次。
            var existingKeys = await Db.FundFlows.AsNoTracking().Select(x =>
                new { x.FundUnitId, x.OccurredAt, x.Summary, x.IncomeAmount, x.ExpenseAmount, x.VoucherNo })
                .ToListAsync();
            var keySet = existingKeys.Select(x => $"{x.FundUnitId}|{x.OccurredAt:yyyy-MM-dd HH:mm:ss}|{x.Summary}|{x.IncomeAmount}|{x.ExpenseAmount}|{x.VoucherNo}")
                .ToHashSet(StringComparer.Ordinal);

            var rows = pending.Preview.Rows.Where(row =>
                keySet.Add($"{row.FundUnitId}|{row.OccurredAt:yyyy-MM-dd HH:mm:ss}|{row.Summary}|{row.IncomeAmount}|{row.ExpenseAmount}|{row.VoucherNo}"))
                .ToList();
            var skipped = pending.Preview.Rows.Count - rows.Count;

            await using var transaction = await Db.Database.BeginTransactionAsync();
            var importBatch = new FundImportBatch
            {
                FileName = pending.FileName,
                SheetName = pending.Preview.SelectedSheetName,
                TotalRows = pending.Preview.TotalRows,
                SuccessRows = rows.Count,
                FailedRows = pending.Preview.Errors.Count,
                ImportedBy = CurrentOperator(),
                ImportedAt = DateTime.Now,
                Status = pending.Preview.Errors.Count == 0 ? "成功" : "部分成功",
                ErrorSummary = pending.Preview.Errors.Count == 0 ? null
                    : string.Join(Environment.NewLine, pending.Preview.Errors.Select(x => $"第 {x.SourceRowNumber} 行：{x.Message}"))
            };
            Db.FundImportBatches.Add(importBatch);
            await Db.SaveChangesAsync();

            foreach (var row in rows)
            {
                Db.FundFlows.Add(new FundFlow
                {
                    FundUnitId = row.FundUnitId,
                    FundImportBatchId = importBatch.Id,
                    OccurredAt = row.OccurredAt,
                    FiscalYear = row.OccurredAt.Year,
                    FiscalMonth = row.OccurredAt.Month,
                    Summary = row.Summary,
                    BusinessType = row.BusinessType,
                    IncomeAmount = row.IncomeAmount,
                    ExpenseAmount = row.ExpenseAmount,
                    VoucherNo = row.VoucherNo,
                    Counterparty = row.Counterparty,
                    SourceRowNumber = row.SourceRowNumber,
                    ImportedBy = CurrentOperator()
                });
            }
            WriteLog("导入资金流水", pending.FileName,
                $"成功 {rows.Count} 行，重复跳过 {skipped} 行，错误 {pending.Preview.Errors.Count} 行");
            await Db.SaveChangesAsync();
            await transaction.CommitAsync();
            _cache.Remove(CacheKey(token));
            TempData["Message"] = $"资金流水导入完成：写入 {rows.Count} 行，重复跳过 {skipped} 行，错误 {pending.Preview.Errors.Count} 行。";
            if (pending.Preview.Errors.Count > 0)
                TempData["Errors"] = string.Join(Environment.NewLine,
                    pending.Preview.Errors.Take(50).Select(x => $"第 {x.SourceRowNumber} 行：{x.Message}"));
        }
        catch (Exception ex)
        {
            Db.ChangeTracker.Clear();
            TempData["Message"] = "导入失败，请检查数据后重试。" + ex.Message;
        }
        return RedirectToAction(nameof(Import));
    }

    // ---------------------------------------------------------------- 单位与账号

    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Units()
    {
        var model = await BuildUnitsViewModelAsync();
        model.Message = TempData["Message"] as string;
        model.OneTimePassword = TempData["OneTimePassword"] as string;
        model.CreatedAccountEmail = TempData["CreatedAccount"] as string;
        return View(model);
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveUnit(string name, string code, string level, int? parentId, int sortOrder)
    {
        name = (name ?? string.Empty).Trim();
        code = (code ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(code) ||
            !FundUnitLevels.All.Contains(level) || name.Length > 200 || code.Length > 50)
        {
            TempData["Message"] = "请填写有效的单位名称、编码与层级。";
            return RedirectToAction(nameof(Units));
        }
        if (await Db.FundUnits.AnyAsync(x => x.Name == name || x.Code == code))
        {
            TempData["Message"] = "单位名称或编码已存在。";
            return RedirectToAction(nameof(Units));
        }

        Db.FundUnits.Add(new FundUnit
        {
            Name = name,
            Code = code,
            Level = level,
            ParentId = parentId,
            SortOrder = sortOrder
        });
        WriteLog("新增资金单位", code, $"{name}（{level}）");
        await Db.SaveChangesAsync();
        TempData["Message"] = $"已新增资金单位「{name}」。";
        return RedirectToAction(nameof(Units));
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleUnit(int id)
    {
        var unit = await Db.FundUnits.FindAsync(id);
        if (unit is null)
        {
            TempData["Message"] = "资金单位不存在。";
            return RedirectToAction(nameof(Units));
        }
        unit.IsActive = !unit.IsActive;
        WriteLog(unit.IsActive ? "启用资金单位" : "停用资金单位", unit.Code, unit.Name);
        await Db.SaveChangesAsync();
        TempData["Message"] = $"「{unit.Name}」已{(unit.IsActive ? "启用" : "停用")}。";
        return RedirectToAction(nameof(Units));
    }

    [Authorize(Roles = AppRoles.Admin)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateAccount(string email, int fundUnitId)
    {
        email = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') ||
            !await Db.FundUnits.AnyAsync(x => x.Id == fundUnitId && x.IsActive))
        {
            TempData["Message"] = "请填写有效的登录邮箱并选择资金单位。";
            return RedirectToAction(nameof(Units));
        }
        if (await UserManager.FindByEmailAsync(email) is not null)
        {
            TempData["Message"] = "该邮箱已注册，不能重复创建。";
            return RedirectToAction(nameof(Units));
        }
        if (await Db.FundAccountBindings.AnyAsync(x => x.FundUnitId == fundUnitId))
        {
            TempData["Message"] = "该资金单位已绑定账号，一个单位只能有一个资金账号。";
            return RedirectToAction(nameof(Units));
        }

        var password = GeneratePassword();
        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        var created = await UserManager.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            TempData["Message"] = "创建账号失败：" + string.Join("；", created.Errors.Select(x => x.Description));
            return RedirectToAction(nameof(Units));
        }
        await UserManager.AddToRoleAsync(user, FundRoles.Viewer);
        Db.FundAccountBindings.Add(new FundAccountBinding { UserId = user.Id, FundUnitId = fundUnitId });
        WriteLog("创建资金账号", email, $"绑定资金单位 ID {fundUnitId}");
        await Db.SaveChangesAsync();

        TempData["CreatedAccount"] = email;
        TempData["OneTimePassword"] = password;
        TempData["Message"] = "资金账号已创建。请把下方初始密码复制给该单位，离开本页后不再显示。";
        return RedirectToAction(nameof(Units));
    }

    // ---------------------------------------------------------------- 内部方法

    /// <summary>最新一期日报的余额快照：账户行余额（本期/可用/不可用）+ 资金分布与银行标签。</summary>
    private async Task<FundBalanceViewModel> BuildBalanceAsync(HashSet<int> scopeIds, List<FundUnit> units)
    {
        var vm = new FundBalanceViewModel();
        var latest = await Db.DailyReports.AsNoTracking()
            .OrderByDescending(x => x.ReportDate)
            .Select(x => (DateTime?)x.ReportDate)
            .FirstOrDefaultAsync();
        if (latest is null) return vm;
        vm.AsOfDate = latest;

        var includeAll = User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Reviewer);
        var rows = await Db.DailyReportRows.AsNoTracking()
            .Where(x => x.Report.ReportDate == latest.Value
                        && x.BankBrief != null && x.BankBrief != ""
                        && (x.Company == null || !x.Company.StartsWith("合计")))
            .Select(x => new
            {
                x.FundUnitId, x.Company, x.BankBrief, x.AccountNature, x.DistributionRank,
                x.Segment, x.ClosingDetail, x.AvailableDetailAmount, x.UnavailableBalance
            })
            .ToListAsync();

        rows = rows.Where(x => x.FundUnitId.HasValue
                ? scopeIds.Contains(x.FundUnitId.Value)
                : includeAll)
            .ToList();

        var unitNames = units.ToDictionary(x => x.Id, x => x.Name);
        vm.Units = rows
            .GroupBy(x => x.FundUnitId)
            .Select(g => new FundBalanceUnitRow
            {
                UnitId = g.Key,
                UnitName = g.Key.HasValue && unitNames.TryGetValue(g.Key.Value, out var name)
                    ? name : (g.First().Company ?? "未归属单位"),
                Segment = g.Select(x => x.Segment).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)),
                Accounts = g
                    .OrderByDescending(x => x.ClosingDetail)
                    .Select(x => new FundBalanceAccountRow
                    {
                        Bank = x.BankBrief ?? string.Empty,
                        Nature = x.AccountNature,
                        Distribution = x.DistributionRank,
                        Closing = x.ClosingDetail,
                        Available = x.AvailableDetailAmount,
                        Unavailable = x.UnavailableBalance
                    })
                    .ToList()
            })
            .ToList();

        foreach (var unit in vm.Units)
        {
            unit.AccountCount = unit.Accounts.Count;
            unit.Closing = unit.Accounts.Sum(x => x.Closing);
            unit.Available = unit.Accounts.Sum(x => x.Available);
            unit.Unavailable = unit.Accounts.Sum(x => x.Unavailable);
        }
        vm.Units = vm.Units
            .Where(x => x.Closing != 0m || x.Accounts.Count > 0)
            .OrderByDescending(x => x.Closing)
            .ToList();

        vm.TotalClosing = vm.Units.Sum(x => x.Closing);
        vm.TotalAvailable = vm.Units.Sum(x => x.Available);
        vm.TotalUnavailable = vm.Units.Sum(x => x.Unavailable);
        vm.AccountCount = vm.Units.Sum(x => x.AccountCount);
        vm.Distributions = vm.Units.SelectMany(x => x.Accounts)
            .Select(x => x.Distribution).Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!).Distinct().OrderBy(x => x).ToList();
        vm.Banks = vm.Units.SelectMany(x => x.Accounts)
            .Select(x => x.Bank).Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct().OrderBy(x => x).ToList();
        return vm;
    }

    private async Task<List<FundUnit>> LoadVisibleUnitsAsync()
    {
        var all = await Db.FundUnits.AsNoTracking().OrderBy(x => x.SortOrder).ToListAsync();
        if (User.IsInRole(AppRoles.Admin) || User.IsInRole(AppRoles.Reviewer)) return all;

        var userId = UserManager.GetUserId(User);
        var binding = await Db.FundAccountBindings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.UserId == userId);
        if (binding is null) return new List<FundUnit>();
        var ids = WithDescendants(binding.FundUnitId, all);
        return all.Where(x => ids.Contains(x.Id)).ToList();
    }

    private static HashSet<int> WithDescendants(int rootId, List<FundUnit> all)
    {
        var result = new HashSet<int> { rootId };
        var queue = new Queue<int>();
        queue.Enqueue(rootId);
        while (queue.Count > 0)
        {
            var parent = queue.Dequeue();
            foreach (var child in all.Where(x => x.ParentId == parent))
            {
                if (result.Add(child.Id)) queue.Enqueue(child.Id);
            }
        }
        return result;
    }

    private static bool IsDescendantOf(FundUnit unit, int ancestorId, List<FundUnit> all)
        => WithDescendants(ancestorId, all).Contains(unit.Id);

    private async Task<FundUnitsViewModel> BuildUnitsViewModelAsync()
    {
        var units = await Db.FundUnits.OrderBy(x => x.SortOrder).ThenBy(x => x.Id).ToListAsync();
        var bindings = await Db.FundAccountBindings.Include(x => x.FundUnit).ToListAsync();
        var emails = bindings.Select(x => x.UserId).Distinct().ToList();
        var users = await UserManager.Users.Where(x => emails.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Email ?? string.Empty);

        return new FundUnitsViewModel
        {
            Units = units,
            AssignableUnits = units.Where(x => x.IsActive).OrderBy(x => x.SortOrder).ToList(),
            Accounts = bindings.Select(x => new FundAccountViewModel
            {
                Email = users.TryGetValue(x.UserId, out var email) ? email : x.UserId,
                UnitName = x.FundUnit.Name,
                UnitLevel = x.FundUnit.Level,
                UserId = x.UserId
            }).OrderBy(x => x.UnitLevel).ThenBy(x => x.UnitName).ToList()
        };
    }

    private IActionResult PreviewViewAsync(string token, string? message)
    {
        var pending = GetPending(token);
        if (pending is null)
        {
            TempData["Message"] = "预览已过期，请重新上传文件。";
            return RedirectToAction(nameof(Import));
        }
        var model = new FundImportPreviewViewModel
        {
            Token = token,
            FileName = pending.FileName,
            SelectedSheetName = pending.Preview.SelectedSheetName,
            SheetNames = pending.Preview.SheetNames,
            TotalRows = pending.Preview.TotalRows,
            SuccessRows = pending.Preview.Rows.Count,
            Rows = pending.Preview.Rows,
            Errors = pending.Preview.Errors,
            Message = message
        };
        return View("Preview", model);
    }

    private PendingFundImport? GetPending(string token)
        => _cache.TryGetValue(CacheKey(token), out PendingFundImport? pending) ? pending : null;

    private static string CacheKey(string token) => "fund-import:" + token;

    private static bool IsExcel(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        return ext.Equals(".xls", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase);
    }

    private static string GeneratePassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lower = "abcdefghjkmnpqrstuvwxyz";
        const string digits = "23456789";
        const string symbols = "@!#%";
        var chars = new List<char>
        {
            upper[RandomNumberGenerator.GetInt32(upper.Length)],
            lower[RandomNumberGenerator.GetInt32(lower.Length)],
            digits[RandomNumberGenerator.GetInt32(digits.Length)],
            symbols[RandomNumberGenerator.GetInt32(symbols.Length)]
        };
        var all = upper + lower + digits + symbols;
        for (var i = 0; i < 8; i++) chars.Add(all[RandomNumberGenerator.GetInt32(all.Length)]);
        // 洗牌，避免固定前四位是大小写数字符号
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars.ToArray());
    }

    private string CurrentOperator()
    {
        var name = User.Identity?.Name ?? "系统管理员";
        return name.Length <= 100 ? name : name[..100];
    }

    private async Task RecordFailedImportAsync(string? fileName, string sheetName, int totalRows, string error)
    {
        Db.FundImportBatches.Add(new FundImportBatch
        {
            FileName = string.IsNullOrWhiteSpace(fileName) ? "未命名文件" : Path.GetFileName(fileName)[..Math.Min(260, Path.GetFileName(fileName).Length)],
            SheetName = sheetName.Length > 100 ? sheetName[..100] : sheetName,
            TotalRows = totalRows,
            ImportedBy = CurrentOperator(),
            ImportedAt = DateTime.Now,
            Status = "失败",
            ErrorSummary = error
        });
        await Db.SaveChangesAsync();
    }

    private sealed class PendingFundImport
    {
        public string UserId { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public byte[] Content { get; set; } = Array.Empty<byte>();
        public FundWorkbookPreview Preview { get; set; } = new();
    }
}
