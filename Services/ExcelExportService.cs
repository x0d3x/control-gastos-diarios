using System;
using System.Collections.Generic;
using System.Linq;
using ControlGastosDiarios.Models;
using ClosedXML.Excel;
using Microsoft.Win32;

namespace ControlGastosDiarios.Services
{
    public class ExcelExportService
    {
        private static readonly string[] DefaultPlateOrder = new[]
        {
            "Bencina - MORALES",
            "Bencina - JULIO PPU PRYS50",
            "Bencina - JULIO PPU KTDY25",
            "Bencina - BENJAMIN/ PPU RSGS10",
            "Bencina - EDUARDO/ PPU STLB43",
            "Bencina - VIÑA WFBV69"
        };

        public void ExportReport(
            DateTime start,
            DateTime end,
            IEnumerable<DailyTransaction> transactions,
            MonthlySummary summary,
            IEnumerable<TemplateConcept>? templateConcepts = null,
            string filterType = "Todos")
        {
            var saveFileDialog = new SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"RESULTADO_{start:MMMM_yyyy}.xlsx".ToUpper()
            };

            if (saveFileDialog.ShowDialog() != true)
                return;

            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("Hoja1");

            int daysInMonth = DateTime.DaysInMonth(start.Year, start.Month);
            int totalColumns = daysInMonth + 2;
            string numFormat = "_ * #,##0_ ;_ * \\-#,##0_ ;_ * \"-\"_ ;_ @_ ";

            // 1. Headers (Row 1)
            sheet.Cell(1, 2).Value = "TOTALES";
            sheet.Cell(1, 2).Style.Font.Bold = true;
            sheet.Cell(1, 2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            sheet.Cell(1, 2).Style.Fill.BackgroundColor = XLColor.FromTheme(XLThemeColor.Accent1);

            for (int i = 1; i <= daysInMonth; i++)
            {
                var cell = sheet.Cell(1, i + 2);
                cell.Value = i;
                cell.Style.Font.Bold = true;
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                DateTime currentDate = new DateTime(start.Year, start.Month, i);
                cell.Style.Font.FontColor = currentDate.DayOfWeek == DayOfWeek.Sunday
                    ? XLColor.Black
                    : XLColor.FromTheme(XLThemeColor.Text1);
            }

            // 2. Month and Days of Week (Row 2)
            string mesStr = $"MES {start.ToString("MMMM yyyy").ToUpper()}";
            sheet.Cell(2, 1).Value = mesStr;
            sheet.Cell(2, 1).Style.Font.Bold = true;

            for (int i = 1; i <= daysInMonth; i++)
            {
                DateTime currentDate = new DateTime(start.Year, start.Month, i);
                var cell = sheet.Cell(2, i + 2);

                string dayName = currentDate.ToString("dddd").ToUpper();
                cell.Value = dayName;
                cell.Style.Font.Bold = true;
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                if (currentDate.DayOfWeek == DayOfWeek.Wednesday ||
                    currentDate.DayOfWeek == DayOfWeek.Thursday ||
                    currentDate.DayOfWeek == DayOfWeek.Sunday)
                {
                    cell.Style.Fill.BackgroundColor = XLColor.FromTheme(XLThemeColor.Background1);
                    cell.Style.Font.FontColor = XLColor.Black;
                }
            }

            var headerRange = sheet.Range(1, 1, 2, totalColumns);
            headerRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            headerRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

            // 3. Merge Template Concepts + Actual Transactions
            var txList = transactions?.ToList() ?? new List<DailyTransaction>();
            var filteredTemplates = (templateConcepts ?? Enumerable.Empty<TemplateConcept>())
                .Where(tc => MatchesFilter(tc.Type, filterType))
                .ToList();

            var canonicalTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var conceptsByType = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var tc in filteredTemplates)
            {
                string typeKey = tc.Type?.Trim() ?? string.Empty;
                string conceptVal = tc.Concept?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(typeKey) || string.IsNullOrWhiteSpace(conceptVal))
                    continue;

                if (!canonicalTypes.ContainsKey(typeKey))
                    canonicalTypes[typeKey] = typeKey;

                if (!conceptsByType.TryGetValue(typeKey, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    conceptsByType[typeKey] = set;
                }
                set.Add(conceptVal);
            }

            // Normalize transactions (including legacy "." concepts on single-concept groups)
            var normalizedTransactions = new List<(string Type, string Concept, DateTime Date, double Amount)>();
            foreach (var t in txList)
            {
                string typeKey = t.Type?.Trim() ?? string.Empty;
                string conceptVal = t.Concept?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(typeKey))
                    continue;

                if (string.IsNullOrWhiteSpace(conceptVal))
                    conceptVal = typeKey;

                if (conceptVal == "." &&
                    conceptsByType.TryGetValue(typeKey, out var existingTemplateSet) &&
                    existingTemplateSet.Count == 1)
                {
                    conceptVal = existingTemplateSet.First();
                }

                if (!canonicalTypes.ContainsKey(typeKey))
                    canonicalTypes[typeKey] = typeKey;

                if (!conceptsByType.TryGetValue(typeKey, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    conceptsByType[typeKey] = set;
                }
                set.Add(conceptVal);

                normalizedTransactions.Add((canonicalTypes[typeKey], conceptVal, t.Date, t.Amount));
            }

            int currentRow = 3;

            var orderedTypes = conceptsByType.Keys
                .Select(k => canonicalTypes[k])
                .OrderBy(t => GetTypeCategoryRank(t))
                .ThenBy(t => GetTypeSubRank(t))
                .ThenBy(t => t.ToUpperInvariant())
                .ToList();

            foreach (var groupType in orderedTypes)
            {
                int blockStartRow = currentRow;

                // Group Header Row
                var headerCell = sheet.Cell(currentRow, 1);
                headerCell.Value = groupType.ToUpper();
                headerCell.Style.Font.Bold = true;
                headerCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                var groupHeaderRowRange = sheet.Range(currentRow, 1, currentRow, totalColumns);
                if (SalesConfig.IsSalesType(groupType))
                {
                    headerCell.Style.Fill.BackgroundColor = XLColor.FromHtml("#00B050");
                }
                else
                {
                    headerCell.Style.Fill.BackgroundColor = XLColor.FromTheme(XLThemeColor.Background1);
                }

                currentRow++;

                var orderedConcepts = conceptsByType[groupType]
                    .OrderBy(c => GetConceptRank(groupType, c))
                    .ThenBy(c => c.ToUpperInvariant())
                    .ToList();

                double categoryTotal = 0;
                double[] categoryDailyTotals = new double[daysInMonth];
                bool[] categoryHasDailyEntry = new bool[daysInMonth];

                var groupTransactions = normalizedTransactions
                    .Where(t => t.Type.Equals(groupType, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                foreach (var conceptName in orderedConcepts)
                {
                    sheet.Cell(currentRow, 1).Value = conceptName.ToUpper();
                    sheet.Cell(currentRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    var conceptTransactions = groupTransactions
                        .Where(t => t.Concept.Equals(conceptName, StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    double conceptTotal = conceptTransactions.Sum(t => t.Amount);
                    categoryTotal += conceptTotal;

                    // Total column (shows "-" when 0, or formatted amount when > 0)
                    var totalCell = sheet.Cell(currentRow, 2);
                    totalCell.Value = conceptTotal;
                    totalCell.Style.Font.Bold = true;
                    totalCell.Style.Fill.BackgroundColor = XLColor.FromTheme(XLThemeColor.Accent1);
                    totalCell.Style.NumberFormat.Format = numFormat;
                    totalCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                    // Daily columns: leave BLANK box if no entry on that day
                    for (int i = 1; i <= daysInMonth; i++)
                    {
                        DateTime currentDate = new DateTime(start.Year, start.Month, i);
                        var dailyCell = sheet.Cell(currentRow, i + 2);
                        dailyCell.Style.NumberFormat.Format = numFormat;
                        dailyCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.General;

                        var dayMatches = conceptTransactions
                            .Where(t => t.Date.Date == currentDate.Date)
                            .ToList();

                        if (dayMatches.Count > 0)
                        {
                            double dailyAmount = dayMatches.Sum(t => t.Amount);
                            if (dailyAmount != 0)
                            {
                                dailyCell.Value = dailyAmount;
                                categoryDailyTotals[i - 1] += dailyAmount;
                                categoryHasDailyEntry[i - 1] = true;
                            }
                        }
                    }

                    currentRow++;
                }

                // Category Total Row
                var catTotalHeader = sheet.Cell(currentRow, 1);
                catTotalHeader.Value = $"TOTAL {groupType.ToUpper()}";
                catTotalHeader.Style.Font.Bold = true;
                catTotalHeader.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                catTotalHeader.Style.Fill.BackgroundColor = XLColor.Yellow;

                var catTotalVal = sheet.Cell(currentRow, 2);
                catTotalVal.Value = categoryTotal;
                catTotalVal.Style.Font.Bold = true;
                catTotalVal.Style.Fill.BackgroundColor = XLColor.Yellow;
                catTotalVal.Style.NumberFormat.Format = numFormat;
                catTotalVal.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

                for (int i = 1; i <= daysInMonth; i++)
                {
                    var catDailyTotal = sheet.Cell(currentRow, i + 2);
                    catDailyTotal.Style.Fill.BackgroundColor = XLColor.Yellow;
                    catDailyTotal.Style.Font.Bold = true;
                    catDailyTotal.Style.NumberFormat.Format = numFormat;

                    if (categoryHasDailyEntry[i - 1] && categoryDailyTotals[i - 1] != 0)
                    {
                        catDailyTotal.Value = categoryDailyTotals[i - 1];
                    }
                }

                int blockEndRow = currentRow;
                var blockRange = sheet.Range(blockStartRow, 1, blockEndRow, totalColumns);
                blockRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                blockRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;

                currentRow += 2; // Extra spacing row between sections
            }

            // Column widths
            sheet.Column(1).Width = 38;
            sheet.Column(2).Width = 15;
            for (int i = 1; i <= daysInMonth; i++)
            {
                sheet.Column(i + 2).Width = 12;
            }

            workbook.SaveAs(saveFileDialog.FileName);
        }

        private static bool MatchesFilter(string type, string filterType)
        {
            if (string.IsNullOrWhiteSpace(filterType) || filterType == "Todos")
                return true;

            if (filterType == "Ventas")
                return SalesConfig.IsSalesType(type);

            if (filterType == "Remuneraciones")
                return type.Equals("Remuneraciones", StringComparison.OrdinalIgnoreCase) ||
                       type.StartsWith("Remuneraciones - ", StringComparison.OrdinalIgnoreCase);

            if (filterType == "IVA")
                return type.Equals("IVA", StringComparison.OrdinalIgnoreCase) ||
                       type.StartsWith("IVA - ", StringComparison.OrdinalIgnoreCase);

            if (filterType == "Cotizaciones")
                return type.Equals("Cotizaciones", StringComparison.OrdinalIgnoreCase) ||
                       type.StartsWith("Cotizaciones - ", StringComparison.OrdinalIgnoreCase);

            if (filterType == "Bencina")
                return type.Equals("Bencina", StringComparison.OrdinalIgnoreCase) ||
                       type.StartsWith("Bencina - ", StringComparison.OrdinalIgnoreCase);

            return type.Equals(filterType, StringComparison.OrdinalIgnoreCase);
        }

        private static int GetTypeCategoryRank(string type)
        {
            if (SalesConfig.IsSalesType(type)) return 1;
            if (type.Equals("Costos/compras", StringComparison.OrdinalIgnoreCase)) return 2;
            if (type.Equals("Gastos generales", StringComparison.OrdinalIgnoreCase)) return 3;
            if (type.Equals("Bencina", StringComparison.OrdinalIgnoreCase) || type.StartsWith("Bencina - ", StringComparison.OrdinalIgnoreCase)) return 4;
            if (type.Equals("Remuneraciones", StringComparison.OrdinalIgnoreCase) || type.StartsWith("Remuneraciones - ", StringComparison.OrdinalIgnoreCase)) return 5;
            if (type.Equals("Cotizaciones", StringComparison.OrdinalIgnoreCase) || type.StartsWith("Cotizaciones - ", StringComparison.OrdinalIgnoreCase)) return 6;
            if (type.Equals("IVA", StringComparison.OrdinalIgnoreCase) || type.StartsWith("IVA - ", StringComparison.OrdinalIgnoreCase)) return 7;
            if (type.Equals("Gastos extra", StringComparison.OrdinalIgnoreCase)) return 8;
            return 9;
        }

        private static int GetTypeSubRank(string type)
        {
            if (SalesConfig.IsSalesType(type))
            {
                int idx = SalesConfig.SalesTypes.FindIndex(s => s.Equals(type, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 ? idx : 99;
            }

            if (type.StartsWith("Bencina - ", StringComparison.OrdinalIgnoreCase))
            {
                int idx = Array.FindIndex(DefaultPlateOrder, p => p.Equals(type, StringComparison.OrdinalIgnoreCase));
                return idx >= 0 ? idx : 99;
            }

            return 0;
        }

        private static int GetConceptRank(string groupType, string concept)
        {
            if (groupType.Equals("Bencina", StringComparison.OrdinalIgnoreCase) ||
                groupType.StartsWith("Bencina - ", StringComparison.OrdinalIgnoreCase))
            {
                if (concept.Equals("Combustible", StringComparison.OrdinalIgnoreCase)) return 0;
                if (concept.StartsWith("Combustible - ", StringComparison.OrdinalIgnoreCase)) return 1;
                if (concept.Equals("Reparación", StringComparison.OrdinalIgnoreCase) || concept.Equals("Reparacion", StringComparison.OrdinalIgnoreCase)) return 2;
                if (concept.StartsWith("Reparación - ", StringComparison.OrdinalIgnoreCase) || concept.StartsWith("Reparacion - ", StringComparison.OrdinalIgnoreCase)) return 3;
                if (concept.Equals("Arriendo Camioneta", StringComparison.OrdinalIgnoreCase)) return 4;
                if (concept.StartsWith("Arriendo Camioneta - ", StringComparison.OrdinalIgnoreCase)) return 5;
                return 6;
            }

            return 0;
        }
    }
}
