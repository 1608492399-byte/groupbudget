using System.Globalization;
using GroupBudget.Models;
using NPOI.SS.UserModel;

namespace GroupBudget.Services;

/// <summary>
/// 资金流水 Excel 导入解析。三条规则全部在服务端执行，前端无法绕过：
/// 1) 有摘要必须写金额；2) 有金额必须写摘要；3) 收费/预收必须填在收款列。
/// 校验不通过的行只进错误清单，不写入数据库。
/// </summary>
public sealed class FundImportService
{
    public static readonly string[] RequiredHeaders =
        { "单位名称", "日期", "摘要", "业务类别", "收款金额", "付款金额" };

    private static readonly string[] OptionalHeaders = { "凭证号", "对方单位" };
    private static readonly string[] AllHeaders = RequiredHeaders.Concat(OptionalHeaders).ToArray();

    public FundWorkbookPreview Preview(byte[] content, string? requestedSheet, List<FundUnit> units)
    {
        using var stream = new MemoryStream(content);
        using var workbook = WorkbookFactory.Create(stream);
        var preview = new FundWorkbookPreview
        {
            SheetNames = Enumerable.Range(0, workbook.NumberOfSheets)
                .Select(workbook.GetSheetName).ToList()
        };

        if (preview.SheetNames.Count == 0)
        {
            preview.Errors.Add(new FundRowError { SourceRowNumber = 0, Message = "工作簿中没有可读取的工作表。" });
            return preview;
        }

        var selectedSheet = string.IsNullOrWhiteSpace(requestedSheet)
            ? preview.SheetNames.FirstOrDefault(x => x.Contains("资金", StringComparison.Ordinal)) ?? preview.SheetNames[0]
            : requestedSheet;
        var sheet = workbook.GetSheet(selectedSheet);
        if (sheet is null)
        {
            preview.Errors.Add(new FundRowError { SourceRowNumber = 0, Message = $"找不到工作表「{selectedSheet}」。" });
            return preview;
        }
        preview.SelectedSheetName = selectedSheet;

        var formatter = new DataFormatter(CultureInfo.GetCultureInfo("zh-CN"));
        var evaluator = workbook.GetCreationHelper().CreateFormulaEvaluator();
        var headerRowIndex = FindHeaderRow(sheet, formatter, evaluator);
        if (headerRowIndex < 0)
        {
            preview.Errors.Add(new FundRowError
            {
                SourceRowNumber = 0,
                Message = "未找到同时包含「摘要」「收款金额」「付款金额」的表头行。"
            });
            return preview;
        }

        var header = sheet.GetRow(headerRowIndex)!;
        var columns = FindColumns(header, formatter, evaluator);
        var missing = RequiredHeaders.Where(x => !columns.ContainsKey(x)).ToList();
        if (missing.Count > 0)
        {
            preview.Errors.Add(new FundRowError
            {
                SourceRowNumber = 0,
                Message = "表头缺少必需列：" + string.Join("、", missing)
            });
            return preview;
        }
        preview.IsStructureValid = true;

        // 按名称和编码两种写法都能匹配；同名节点视为配置问题，不猜用哪一个。
        var unitsByName = new Dictionary<string, FundUnit>(StringComparer.OrdinalIgnoreCase);
        foreach (var unit in units)
        {
            foreach (var key in new[] { unit.Name, unit.Code }.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                var normalized = NormalizeName(key);
                if (!unitsByName.TryAdd(normalized, unit))
                    unitsByName[normalized] = null!; // 冲突标记
            }
        }

        for (var rowIndex = headerRowIndex + 1; rowIndex <= sheet.LastRowNum; rowIndex++)
        {
            var row = sheet.GetRow(rowIndex);
            if (row is null || IsBlankRow(row, formatter, evaluator)) continue;

            var sourceRow = rowIndex + 1;
            preview.TotalRows++;
            var rowErrors = new List<string>();

            var unitText = CellText(row, columns["单位名称"], formatter, evaluator).Trim();
            var hasUnit = unitsByName.TryGetValue(NormalizeName(unitText), out var unit);
            if (!hasUnit || unit is null)
                rowErrors.Add($"单位「{(string.IsNullOrEmpty(unitText) ? "空白" : unitText)}」未在资金组织清单中配置，或存在同名节点。");

            var summary = CellText(row, columns["摘要"], formatter, evaluator).Trim();
            if (string.IsNullOrWhiteSpace(summary))
                rowErrors.Add("缺少摘要（有金额必须写摘要）。");
            else if (summary.Length > 200)
                rowErrors.Add("摘要超过 200 字。");

            var businessType = columns.TryGetValue("业务类别", out var typeCol)
                ? CellText(row, typeCol, formatter, evaluator).Trim()
                : string.Empty;
            if (businessType.Length > 50) rowErrors.Add("业务类别超过 50 字。");

            if (!TryParseDate(row.GetCell(columns["日期"]), formatter, evaluator, out var occurredAt))
                rowErrors.Add("日期为空或无法识别（请填 YYYY-MM-DD 或 Excel 日期）。");

            if (!TryParseAmount(CellText(row, columns["收款金额"], formatter, evaluator), out var income))
                rowErrors.Add("收款金额格式无效、为负数或超出 decimal(18,2) 范围。");
            if (!TryParseAmount(CellText(row, columns["付款金额"], formatter, evaluator), out var expense))
                rowErrors.Add("付款金额格式无效、为负数或超出 decimal(18,2) 范围。");

            if (rowErrors.Count == 0)
            {
                // 规则一：有摘要必须写金额
                if (income == 0m && expense == 0m)
                    rowErrors.Add("有摘要必须写金额：收款和付款金额不能同时为空或 0。");

                // 补充规则：一行一笔，避免同一摘要既收又付导致余额口径不清
                if (income > 0m && expense > 0m)
                    rowErrors.Add("同一行只能填写收款或付款其中一列。");

                // 规则三：收费/预收必须进收款列
                if (FundBusinessTypes.MustBeIncome(businessType))
                {
                    if (income <= 0m)
                        rowErrors.Add("收费、预收必须填写收款金额。");
                    if (expense > 0m)
                        rowErrors.Add("收费、预收不能填写付款金额。");
                }
            }

            if (rowErrors.Count > 0)
            {
                foreach (var error in rowErrors)
                    preview.Errors.Add(new FundRowError { SourceRowNumber = sourceRow, Message = error });
                continue;
            }

            preview.Rows.Add(new ParsedFundRow
            {
                FundUnitId = unit!.Id,
                FundUnitName = unit.Name,
                OccurredAt = occurredAt,
                Summary = summary,
                BusinessType = string.IsNullOrWhiteSpace(businessType) ? null : businessType,
                IncomeAmount = income,
                ExpenseAmount = expense,
                VoucherNo = OptionalText(row, columns, "凭证号", formatter, evaluator),
                Counterparty = OptionalText(row, columns, "对方单位", formatter, evaluator),
                SourceRowNumber = sourceRow
            });
        }

        return preview;
    }

    private static int FindHeaderRow(ISheet sheet, DataFormatter formatter, IFormulaEvaluator evaluator)
    {
        for (var rowIndex = sheet.FirstRowNum; rowIndex <= sheet.LastRowNum; rowIndex++)
        {
            var row = sheet.GetRow(rowIndex);
            if (row is null) continue;
            var firstCell = (int)row.FirstCellNum;
            if (firstCell < 0) firstCell = 0;
            var values = Enumerable.Range(firstCell, Math.Max(0, (int)row.LastCellNum - firstCell))
                .Select(x => NormalizeHeader(CellText(row, x, formatter, evaluator)))
                .ToList();
            if (values.Any(x => x.Contains("摘要")) &&
                values.Any(x => x.Contains("收款金额")) &&
                values.Any(x => x.Contains("付款金额")))
                return rowIndex;
        }
        return -1;
    }

    private static Dictionary<string, int> FindColumns(IRow row, DataFormatter formatter, IFormulaEvaluator evaluator)
    {
        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = Math.Max(0, (int)row.FirstCellNum); i < row.LastCellNum; i++)
        {
            var header = NormalizeHeader(CellText(row, i, formatter, evaluator));
            foreach (var required in AllHeaders)
            {
                if (!columns.ContainsKey(required) && header.Contains(NormalizeHeader(required), StringComparison.Ordinal))
                    columns[required] = i;
            }
        }
        return columns;
    }

    private static bool IsBlankRow(IRow row, DataFormatter formatter, IFormulaEvaluator evaluator)
    {
        for (var i = Math.Max(0, (int)row.FirstCellNum); i < row.LastCellNum; i++)
            if (!string.IsNullOrWhiteSpace(CellText(row, i, formatter, evaluator))) return false;
        return true;
    }

    private static string CellText(IRow row, int columnIndex, DataFormatter formatter, IFormulaEvaluator evaluator)
    {
        var cell = row.GetCell(columnIndex);
        return cell is null ? string.Empty : formatter.FormatCellValue(cell, evaluator).Trim();
    }

    private static string? OptionalText(IRow row, Dictionary<string, int> columns, string header,
        DataFormatter formatter, IFormulaEvaluator evaluator)
    {
        if (!columns.TryGetValue(header, out var index)) return null;
        var text = CellText(row, index, formatter, evaluator);
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    private static string NormalizeHeader(string value)
        => string.Concat(value.Where(x => !char.IsWhiteSpace(x) && x != '：' && x != ':' && x != '（' && x != '）' && x != '(' && x != ')'));

    private static string NormalizeName(string value)
        => string.Concat(value.Where(x => !char.IsWhiteSpace(x))).Trim();

    private static bool TryParseDate(ICell? cell, DataFormatter formatter, IFormulaEvaluator evaluator, out DateTime date)
    {
        date = default;
        if (cell is null || cell.CellType == CellType.Blank) return false;
        // 文本单元格不能直接调 IsCellDateFormatted，NPOI 会抛「Cannot get a numeric value from a text cell」
        if (cell.CellType == CellType.Numeric && DateUtil.IsCellDateFormatted(cell))
        {
            var cellDate = cell.DateCellValue;
            if (cellDate is null) return false;
            date = cellDate.Value;
            return true;
        }
        var text = formatter.FormatCellValue(cell, evaluator).Trim();
        return DateTime.TryParse(text, CultureInfo.GetCultureInfo("zh-CN"), DateTimeStyles.None, out date)
               || DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static bool TryParseAmount(string value, out decimal amount)
    {
        amount = 0m;
        var trimmed = value.Trim();
        if (string.IsNullOrWhiteSpace(trimmed) || trimmed is "-" or "—") return true;

        const decimal maxAmount = 9999999999999999.99m;
        if (!decimal.TryParse(trimmed, NumberStyles.Number | NumberStyles.AllowCurrencySymbol,
                CultureInfo.GetCultureInfo("zh-CN"), out amount) &&
            !decimal.TryParse(trimmed, NumberStyles.Number | NumberStyles.AllowCurrencySymbol,
                CultureInfo.InvariantCulture, out amount))
            return false;

        return amount >= 0m && amount <= maxAmount && decimal.Round(amount, 2) == amount;
    }
}
