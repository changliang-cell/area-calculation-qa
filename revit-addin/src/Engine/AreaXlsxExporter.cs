using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using AreaCalculationQA.Models;

namespace AreaCalculationQA.Engine
{
    public static class AreaXlsxExporter
    {
        private sealed class XlsxFormulaCell
        {
            public string Formula { get; }
            public double CachedValue { get; }
            public int StyleIndex { get; }

            public XlsxFormulaCell(string formula, double cachedValue, int styleIndex = 6)
            {
                Formula = formula ?? "";
                CachedValue = cachedValue;
                StyleIndex = styleIndex;
            }
        }

        private sealed class XlsxStyledNumber
        {
            public double Value { get; }
            public int StyleIndex { get; }

            public XlsxStyledNumber(double value, int styleIndex = 6)
            {
                Value = value;
                StyleIndex = styleIndex;
            }
        }

        private sealed class ColumnSpec
        {
            public string Header { get; }
            public int Width { get; }

            public ColumnSpec(string header, int width)
            {
                Header = header;
                Width = width;
            }
        }

        private sealed class SheetSpec
        {
            public string Name { get; set; } = "";
            public string SafeName { get; set; } = "";
            public List<ColumnSpec> Columns { get; set; } = new List<ColumnSpec>();
            public List<object[]> Rows { get; set; } = new List<object[]>();
            public int? RowSeverityColIndex { get; set; }
            public bool EnableAutoFilter { get; set; } = true;
            public int? AutoFilterLastRowOverride { get; set; }
            public int? SummaryRowExcelIndex { get; set; }
        }

        public static string SanitizeXmlText(object val)
        {
            if (val == null) return string.Empty;
            string s = Convert.ToString(val, CultureInfo.InvariantCulture) ?? string.Empty;
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '\r') continue;
                if (ch < 0x20 && ch != '\n' && ch != '\t') continue;
                if (ch == '&') sb.Append("&amp;");
                else if (ch == '<') sb.Append("&lt;");
                else if (ch == '>') sb.Append("&gt;");
                else if (ch == '"') sb.Append("&quot;");
                else if (ch == '\'') sb.Append("&apos;");
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        private static string SanitizeSheetName(string name, HashSet<string> usedNames)
        {
            string raw = string.IsNullOrWhiteSpace(name) ? "Sheet" : name;
            StringBuilder sb = new StringBuilder(raw.Length);
            foreach (char ch in raw)
            {
                if (ch < 0x20 || ch == ':' || ch == '\\' || ch == '/' || ch == '?' || ch == '*' || ch == '[' || ch == ']')
                    sb.Append('_');
                else
                    sb.Append(ch);
            }
            string clean = sb.ToString().Trim();
            if (clean.Length == 0) clean = "Sheet";
            if (clean.Length > 31) clean = clean.Substring(0, 31);

            string candidate = clean;
            int idx = 1;
            while (usedNames.Contains(candidate))
            {
                string suffix = "_" + idx++;
                int maxPrefix = Math.Max(1, 31 - suffix.Length);
                candidate = (clean.Length > maxPrefix ? clean.Substring(0, maxPrefix) : clean) + suffix;
            }
            usedNames.Add(candidate);
            return candidate;
        }

        private static string ColLetter(int colIndexZeroBased)
        {
            int n = colIndexZeroBased + 1;
            string s = "";
            while (n > 0)
            {
                int rem = (n - 1) % 26;
                s = (char)('A' + rem) + s;
                n = (n - 1) / 26;
            }
            return s;
        }

        private static int ResolveSeverityStyle(object val)
        {
            if (val == null) return 0;
            string s = Convert.ToString(val, CultureInfo.InvariantCulture)?.Trim().ToUpperInvariant() ?? "";
            if (s == "BLOCKER" || s == "FAIL") return 2;
            if (s == "WARNING" || s == "WARN") return 3;
            if (s == "INFO") return 4;
            if (s == "PASS" || s == "OK") return 5;
            return 0;
        }

        private static bool TryGetNumeric(object val, out double num)
        {
            if (val is int i) { num = i; return true; }
            if (val is long l) { num = l; return true; }
            if (val is double d && !double.IsNaN(d) && !double.IsInfinity(d)) { num = d; return true; }
            if (val is float f && !float.IsNaN(f) && !float.IsInfinity(f)) { num = f; return true; }
            if (val is decimal dec) { num = (double)dec; return true; }
            num = 0;
            return false;
        }

        public static void Export(PermitAuditResult result, AreaCalculationRules rules, string filePath)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException(nameof(filePath));
            if (rules == null) rules = new AreaCalculationRules();

            List<SheetSpec> sheets = BuildWorkbookSheets(result, rules);
            WriteWorkbook(filePath, sheets);
        }

        private static List<SheetSpec> BuildWorkbookSheets(PermitAuditResult result, AreaCalculationRules rules)
        {
            PermitAuditMeta meta = result.Meta ?? new PermitAuditMeta();
            PermitAuditSummary s = result.Summary ?? new PermitAuditSummary();
            Exemption15Breakdown e15 = result.Exemption15 ?? new Exemption15Breakdown();
            PermitRegulatoryLimits lim = rules.RegulatoryLimits ?? new PermitRegulatoryLimits();
            SitePermitConfig site = rules.SiteConfig ?? new SitePermitConfig();

            bool carryBack = lim.CarryBackExcessToFar;
            bool useTotalAllowedBase = string.Equals(site.ExemptionBaseMode, "total_allowed", StringComparison.OrdinalIgnoreCase);

            List<FloorAreaBreakdownRow> floors = result.FloorRows ?? new List<FloorAreaBreakdownRow>();
            int floorCount = floors.Count;
            int floorLastDataRow = floorCount + 1;
            int floorTotalRow = floorCount + 2;
            const string sheet2Name = "02_分層面積統計表";

            // Sheet 1: 01_執照面積總表 (Live formulas referencing C4..C23 and Sheet 2 totals!)
            double maxAllowedCovSqm = s.SiteAreaSqm * s.MaxCoveragePct / 100.0;
            double maxAllowedExcSqm = s.SiteAreaSqm * s.MaxExcavationPct / 100.0;
            double utilCov = maxAllowedCovSqm > 0 ? s.BuildingCoverageAreaSqm / maxAllowedCovSqm : 0.0;
            double utilFar = s.MaxAllowedFarSqm > 0 ? s.EffectiveFarAreaSqm / s.MaxAllowedFarSqm : 0.0;
            double util15 = e15.Cap15Sqm > 0 ? e15.TotalExempt15Sqm / e15.Cap15Sqm : 0.0;
            double utilPh = s.PenthouseAllowedSqm > 0 ? s.PenthouseProjectedSqm / s.PenthouseAllowedSqm : 0.0;
            double utilExc = maxAllowedExcSqm > 0 ? s.ExcavationAreaSqm / maxAllowedExcSqm : 0.0;

            string rawFarRef = floorCount > 0 ? $"'{sheet2Name}'!C{floorTotalRow}" : s.RawFarAreaSqm.ToString(CultureInfo.InvariantCulture);
            string excessBalRef = floorCount > 0 ? $"'{sheet2Name}'!I{floorTotalRow}" : s.ExcessBalconyCarryBackSqm.ToString(CultureInfo.InvariantCulture);
            string actual15Ref = floorCount > 0 ? $"SUM('{sheet2Name}'!D{floorTotalRow}:F{floorTotalRow})" : e15.TotalExempt15Sqm.ToString(CultureInfo.InvariantCulture);
            string totalFloorRef = floorCount > 0 ? $"'{sheet2Name}'!M{floorTotalRow}" : s.TotalFloorAreaSqm.ToString(CultureInfo.InvariantCulture);
            string cap15BaseCell = useTotalAllowedBase ? "C13" : "C11";
            string effFarFormula = carryBack ? "C14+C15+C18" : "C14";
            string phRatioStr = lim.PenthouseMaxRatioOfBuildingArea.ToString(CultureInfo.InvariantCulture);
            string phMinStr = lim.PenthouseMinAllowedSqm.ToString(CultureInfo.InvariantCulture);
            string ex15RatioStr = lim.Exemption15CapRatio.ToString(CultureInfo.InvariantCulture);

            List<object[]> s1Rows = new List<object[]>
            {
                new object[] { "專案名稱", "-", meta.DocumentTitle, "", "", "目前開啟之 Revit 模型" },
                new object[] { "套用規則基準", "-", meta.ProfileName, "", "", "建照面積檢討預設或自訂規則" },
                new object[] { "基地面積 (m²)", "權狀／地籍", new XlsxStyledNumber(s.SiteAreaSqm, 6), "", "", "請依地籍謄本或都市計畫分割面積確認" },
                new object[] { "法定建蔽率上限", "都計分區管制", new XlsxStyledNumber(s.MaxCoveragePct / 100.0, 7), "", "", "可於面板即時調整" },
                new object[] { "最大允許建築面積 (m²)", "建技規 §1 第3款", new XlsxFormulaCell("C4*C5", maxAllowedCovSqm, 6), "", "", "基地面積 × 法定建蔽率" },
                new object[] { "實設建築面積 (m²)", "建技規 §1 第3款", new XlsxStyledNumber(s.BuildingCoverageAreaSqm, 6), new XlsxFormulaCell("C6", maxAllowedCovSqm, 6), new XlsxFormulaCell("IF(D7>0,C7/D7,0)", utilCov, 7), s.BuildingCoverageBasis },
                new object[] { "實設建蔽率", "建技規 §1 第3款", new XlsxFormulaCell("IF(C4>0,C7/C4,0)", s.ActualCoveragePct / 100.0, 7), new XlsxFormulaCell("C5", s.MaxCoveragePct / 100.0, 7), s.ActualCoveragePct <= s.MaxCoveragePct ? "PASS" : "BLOCKER", "實設建築面積 / 基地面積" },
                new object[] { "法定基準容積率", "建技規 §161", new XlsxStyledNumber(s.MaxFarPct / 100.0, 7), "", "", "都市計畫法定基準容積率" },
                new object[] { "獎勵容積率合計", "獎勵容積", new XlsxStyledNumber(s.BonusFarPct / 100.0, 7), "", "", "都更／危老／容移／綠建築等獎勵合計" },
                new object[] { "法定基準容積面積 (m²)", "建技規 §161", new XlsxFormulaCell("C4*C9", s.StatutoryFarSqm, 6), "", "", "基地面積 × 基準容積率" },
                new object[] { "獎勵容積面積 (m²)", "獎勵容積", new XlsxFormulaCell("C4*C10", s.BonusFarSqm, 6), "", "", "基地面積 × 獎勵容積率" },
                new object[] { "總允建容積上限 (m²)", "建技規 §161", new XlsxFormulaCell("C11+C12", s.MaxAllowedFarSqm, 6), "", "", "基準容積 + 獎勵容積" },
                new object[] { "一般計入容積樓地板 (m²)", "建技規 §161", new XlsxFormulaCell(rawFarRef, s.RawFarAreaSqm, 6), "", "", "彙總自「02_分層面積統計表」一般容積欄" },
                new object[] { "陽台超限回計容積 (m²)", "建技規 §162-1(1)", new XlsxFormulaCell(excessBalRef, s.ExcessBalconyCarryBackSqm, 6), "", "", "各層陽台超過免計上限自動回計容積" },
                new object[] { "§162 免計 15% 法定上限 (m²)", "建技規 §162-1(2)(3)", new XlsxFormulaCell($"{cap15BaseCell}*{ex15RatioStr}", e15.Cap15Sqm, 6), "", "", useTotalAllowedBase ? "總允建容積 × 15%" : "基準容積 × 15%" },
                new object[] { "§162 免計 15% 實設合計 (m²)", "建技規 §162-1(2)(3)", new XlsxFormulaCell(actual15Ref, e15.TotalExempt15Sqm, 6), new XlsxFormulaCell("C16", e15.Cap15Sqm, 6), new XlsxFormulaCell("IF(D17>0,C17/D17,0)", util15, 7), "機電空間 + 安全梯梯廳 + 管委會空間" },
                new object[] { "§162 免計 15% 超標回計 (m²)", "建技規 §162", new XlsxFormulaCell("MAX(0,C17-C16)", e15.ExcessExempt15Sqm, 6), "", "", "免計15%超標部分自動回計容積" },
                new object[] { "實設容積樓地板總面積 (m²)", "建技規 §161·§162", new XlsxFormulaCell(effFarFormula, s.EffectiveFarAreaSqm, 8), new XlsxFormulaCell("C13", s.MaxAllowedFarSqm, 8), new XlsxFormulaCell("IF(D19>0,C19/D19,0)", utilFar, 7), "一般容積 + 陽台回計 + 免計15%回計" },
                new object[] { "實設容積率", "建技規 §161", new XlsxFormulaCell("IF(C4>0,C19/C4,0)", s.ActualFarPct / 100.0, 7), new XlsxFormulaCell("C9+C10", s.MaxAllowedFarPct / 100.0, 7), s.EffectiveFarAreaSqm <= s.MaxAllowedFarSqm + 0.01 ? "PASS" : "BLOCKER", "實設容積 / 基地面積" },
                new object[] { "屋頂突出物水平投影 (m²)", "建技規 §1 第10款", new XlsxStyledNumber(s.PenthouseProjectedSqm, 6), new XlsxFormulaCell($"MAX(C7*{phRatioStr},{phMinStr})", s.PenthouseAllowedSqm, 6), new XlsxFormulaCell("IF(D21>0,C21/D21,0)", utilPh, 7), "Max(實設建築面積×1/8, 25 m²)" },
                new object[] { "地下室最大開挖面積 (m²)", "開挖率管制", new XlsxStyledNumber(s.ExcavationAreaSqm, 6), new XlsxFormulaCell("C4*D23", maxAllowedExcSqm, 6), new XlsxFormulaCell("IF(D22>0,C22/D22,0)", utilExc, 7), "最大地下開挖投影面積" },
                new object[] { "實設地下開挖率", "開挖率管制", new XlsxFormulaCell("IF(C4>0,C22/C4,0)", s.ActualExcavationPct / 100.0, 7), new XlsxStyledNumber(s.MaxExcavationPct / 100.0, 7), s.ActualExcavationPct <= s.MaxExcavationPct + 0.01 ? "PASS" : "BLOCKER", "地下最大開挖面積 / 基地面積" },
                new object[] { "全棟總樓地板面積 (m²)", "建照申請書總面積", new XlsxFormulaCell(totalFloorRef, s.TotalFloorAreaSqm, 8), "", "", "彙總自「02_分層面積統計表」全層總計" }
            };

            SheetSpec sheet1 = new SheetSpec
            {
                Name = "01_執照面積總表",
                RowSeverityColIndex = 4,
                EnableAutoFilter = false,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("執照檢核項目", 28),
                    new ColumnSpec("法規依據", 20),
                    new ColumnSpec("實測 / 設定值", 18),
                    new ColumnSpec("法定上限", 18),
                    new ColumnSpec("使用率 / 判定", 16),
                    new ColumnSpec("計算說明與備註", 46)
                },
                Rows = s1Rows
            };

            // Sheet 2: 02_分層面積統計表
            List<object[]> s2Rows = new List<object[]>();
            for (int i = 0; i < floors.Count; i++)
            {
                FloorAreaBreakdownRow fr = floors[i];
                int r = i + 2;
                s2Rows.Add(new object[]
                {
                    fr.Building,
                    fr.Level,
                    new XlsxStyledNumber(fr.FarAreaSqm, 6),
                    new XlsxStyledNumber(fr.MepExemptSqm, 6),
                    new XlsxStyledNumber(fr.StairExemptSqm, 6),
                    new XlsxStyledNumber(fr.CommitteeExemptSqm, 6),
                    new XlsxStyledNumber(fr.BalconyAreaSqm, 6),
                    new XlsxStyledNumber(fr.BalconyAllowedSqm, 6),
                    new XlsxFormulaCell($"MAX(0,G{r}-H{r})", fr.BalconyExcessSqm, 6),
                    new XlsxStyledNumber(fr.PenthouseAreaSqm, 6),
                    new XlsxStyledNumber(fr.BasementParkingSqm, 6),
                    new XlsxStyledNumber(fr.VoidAreaSqm, 6),
                    new XlsxFormulaCell($"SUM(C{r}:G{r},J{r}:K{r})", fr.TotalFloorAreaSqm, 6),
                    new XlsxFormulaCell(carryBack ? $"C{r}+I{r}" : $"C{r}", fr.EffectiveFarSqm, 6),
                    fr.Status
                });
            }

            if (floorCount > 0)
            {
                s2Rows.Add(new object[]
                {
                    "合計",
                    $"共 {floorCount} 層",
                    new XlsxFormulaCell($"SUM(C2:C{floorLastDataRow})", s.RawFarAreaSqm, 8),
                    new XlsxFormulaCell($"SUM(D2:D{floorLastDataRow})", e15.MepSqm, 8),
                    new XlsxFormulaCell($"SUM(E2:E{floorLastDataRow})", e15.StairSqm, 8),
                    new XlsxFormulaCell($"SUM(F2:F{floorLastDataRow})", e15.CommitteeSqm, 8),
                    new XlsxFormulaCell($"SUM(G2:G{floorLastDataRow})", floorsSum(floors, x => x.BalconyAreaSqm), 8),
                    new XlsxFormulaCell($"SUM(H2:H{floorLastDataRow})", floorsSum(floors, x => x.BalconyAllowedSqm), 8),
                    new XlsxFormulaCell($"SUM(I2:I{floorLastDataRow})", s.ExcessBalconyCarryBackSqm, 8),
                    new XlsxFormulaCell($"SUM(J2:J{floorLastDataRow})", s.PenthouseTotalFloorSqm, 8),
                    new XlsxFormulaCell($"SUM(K2:K{floorLastDataRow})", floorsSum(floors, x => x.BasementParkingSqm), 8),
                    new XlsxFormulaCell($"SUM(L2:L{floorLastDataRow})", floorsSum(floors, x => x.VoidAreaSqm), 8),
                    new XlsxFormulaCell($"SUM(M2:M{floorLastDataRow})", s.TotalFloorAreaSqm, 8),
                    new XlsxFormulaCell($"SUM(N2:N{floorLastDataRow})", s.RawFarAreaSqm + (carryBack ? s.ExcessBalconyCarryBackSqm : 0.0), 8),
                    "PASS"
                });
            }

            SheetSpec sheet2 = new SheetSpec
            {
                Name = sheet2Name,
                RowSeverityColIndex = 14,
                EnableAutoFilter = floorCount > 0,
                AutoFilterLastRowOverride = floorCount > 0 ? floorLastDataRow : 1,
                SummaryRowExcelIndex = floorCount > 0 ? (int?)floorTotalRow : null,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("棟別", 12),
                    new ColumnSpec("樓層", 12),
                    new ColumnSpec("一般容積(m²)", 14),
                    new ColumnSpec("免計-機電(m²)", 14),
                    new ColumnSpec("免計-梯廳安全梯(m²)", 16),
                    new ColumnSpec("免計-管委會(m²)", 14),
                    new ColumnSpec("陽台實設(m²)", 14),
                    new ColumnSpec("陽台上限(m²)", 14),
                    new ColumnSpec("陽台超限(m²)", 14),
                    new ColumnSpec("屋突(m²)", 13),
                    new ColumnSpec("地下停車避難(m²)", 16),
                    new ColumnSpec("挑空不計(m²)", 13),
                    new ColumnSpec("樓地板合計(m²)", 15),
                    new ColumnSpec("實計容積(m²)", 15),
                    new ColumnSpec("狀態", 11)
                },
                Rows = s2Rows
            };

            // Sheet 3: 03_免計15%與陽台檢討
            List<object[]> s3Rows = new List<object[]>
            {
                new object[] { "§162 免計 15% 計算基準容積 (m²)", new XlsxStyledNumber(e15.BaseFarFor15Sqm, 6), "", "", "", "基準容積或總允建容積" },
                new object[] { "§162 免計 15% 法定上限 (m²)", new XlsxFormulaCell($"B2*{ex15RatioStr}", e15.Cap15Sqm, 6), "", "", "", "不得超過計算基準之 15%" },
                new object[] { "  1) 機電設備空間合計 (m²)", new XlsxStyledNumber(e15.MepSqm, 6), "", "", "", "建技規 §162-1(2)" },
                new object[] { "  2) 安全梯／梯廳／排煙室 (m²)", new XlsxStyledNumber(e15.StairSqm, 6), "", "", "", "建技規 §162-1(2)" },
                new object[] { "  3) 管理委員會使用空間 (m²)", new XlsxStyledNumber(e15.CommitteeSqm, 6), new XlsxStyledNumber(e15.CommitteeLimitSqm, 6), "", "", "建技規 §162-1(3) 管委會子上限檢核" },
                new object[] { "§162 免計 15% 實設總計 (m²)", new XlsxFormulaCell("SUM(B4:B6)", e15.TotalExempt15Sqm, 8), new XlsxFormulaCell("B3", e15.Cap15Sqm, 8), new XlsxFormulaCell("MAX(0,B7-B3)", e15.ExcessExempt15Sqm, 8), e15.Status, "B7=實設合計 / C7=法定上限 / D7=超限回計" },
                new object[] { "", "", "", "", "", "" },
                new object[] { "各層陽台檢討明細（樓層）", "計算基準面積(m²)", "陽台實設(m²)", "陽台免計上限(m²)", "陽台超限(m²)", "最大短邊深(m)／備註" }
            };

            List<BalconyFloorCheckRow> bals = result.BalconyRows ?? new List<BalconyFloorCheckRow>();
            for (int i = 0; i < bals.Count; i++)
            {
                BalconyFloorCheckRow br = bals[i];
                int r = s3Rows.Count + 2;
                s3Rows.Add(new object[]
                {
                    br.Level,
                    new XlsxStyledNumber(br.FloorBaseSqm, 6),
                    new XlsxStyledNumber(br.BalconyAreaSqm, 6),
                    new XlsxStyledNumber(br.AllowedSqm, 6),
                    new XlsxFormulaCell($"MAX(0,C{r}-D{r})", br.ExcessSqm, 6),
                    $"深 {br.MaxDepthM:F2}m｜{br.Status}｜{br.Notes}"
                });
            }

            SheetSpec sheet3 = new SheetSpec
            {
                Name = "03_免計15%與陽台檢討",
                RowSeverityColIndex = 4,
                EnableAutoFilter = false,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("檢討項目 / 樓層", 30),
                    new ColumnSpec("實測值 / 基準面積", 18),
                    new ColumnSpec("子上限 / 陽台實設", 18),
                    new ColumnSpec("超標回計 / 陽台上限", 18),
                    new ColumnSpec("判定 / 超限面積", 16),
                    new ColumnSpec("法規說明與實測深", 48)
                },
                Rows = s3Rows
            };

            // Sheet 4: 04_建照幾何計算式清冊
            List<PermitFormulaItem> fis = result.FormulaItems ?? new List<PermitFormulaItem>();
            List<object[]> s4Rows = new List<object[]>();
            for (int i = 0; i < fis.Count; i++)
            {
                PermitFormulaItem fi = fis[i];
                int r = i + 2;
                s4Rows.Add(new object[]
                {
                    fi.Building,
                    fi.Level,
                    fi.FormulaCode,
                    fi.CategoryName,
                    fi.Name,
                    fi.ShapeType,
                    fi.GeometricFormula,
                    fi.MeasuredShortSideM,
                    new XlsxStyledNumber(fi.FormulaAreaSqm, 6),
                    new XlsxStyledNumber(fi.ModelAreaSqm, 6),
                    new XlsxFormulaCell($"ABS(I{r}-J{r})", fi.DeltaSqm, 6),
                    fi.CodeArticle,
                    fi.Status
                });
            }

            SheetSpec sheet4 = new SheetSpec
            {
                Name = "04_建照幾何計算式清冊",
                RowSeverityColIndex = 12,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("棟別", 12),
                    new ColumnSpec("樓層", 10),
                    new ColumnSpec("算式編號", 14),
                    new ColumnSpec("執照面積分類", 20),
                    new ColumnSpec("空間名稱", 20),
                    new ColumnSpec("形狀判別", 14),
                    new ColumnSpec("幾何詳列計算式(m)", 36),
                    new ColumnSpec("短邊實測(m)", 12),
                    new ColumnSpec("算式面積(m²)", 14),
                    new ColumnSpec("模型實測(m²)", 14),
                    new ColumnSpec("對帳差(m²)", 12),
                    new ColumnSpec("法規依據", 18),
                    new ColumnSpec("判定", 11)
                },
                Rows = s4Rows
            };

            // Sheet 5: 05_待修正簽核清單
            List<object[]> s5Rows = new List<object[]>();
            foreach (PermitIssueItem iss in (result.Issues ?? new List<PermitIssueItem>()))
            {
                s5Rows.Add(new object[]
                {
                    iss.Code, iss.Group, iss.Severity, iss.CodeArticle,
                    iss.Building, iss.Level, iss.SpaceLocation, iss.ElementName, iss.ElementIdText,
                    iss.MeasuredValue, iss.LimitValue, iss.Message, iss.Suggestion,
                    "", "待處理", ""
                });
            }

            SheetSpec sheet5 = new SheetSpec
            {
                Name = "05_待修正簽核清單",
                RowSeverityColIndex = 2,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("規則碼", 22),
                    new ColumnSpec("群組", 9),
                    new ColumnSpec("等級", 11),
                    new ColumnSpec("法規依據", 20),
                    new ColumnSpec("棟別", 12),
                    new ColumnSpec("樓層", 10),
                    new ColumnSpec("所在空間", 26),
                    new ColumnSpec("元件名稱", 26),
                    new ColumnSpec("ElementId", 16),
                    new ColumnSpec("實測值", 20),
                    new ColumnSpec("基準值", 20),
                    new ColumnSpec("異常說明", 46),
                    new ColumnSpec("建議處置", 42),
                    new ColumnSpec("責任人", 12),
                    new ColumnSpec("修正狀態", 12),
                    new ColumnSpec("覆核確認", 12)
                },
                Rows = s5Rows
            };

            // Sheet 6: 06_跨方案對帳表
            List<AreaReconciliationRow> recons = result.Reconciliations ?? new List<AreaReconciliationRow>();
            List<object[]> s6Rows = new List<object[]>();
            for (int i = 0; i < recons.Count; i++)
            {
                AreaReconciliationRow rc = recons[i];
                int r = i + 2;
                s6Rows.Add(new object[]
                {
                    rc.Level,
                    new XlsxStyledNumber(rc.PermitTotalSqm, 6),
                    new XlsxStyledNumber(rc.ReferenceAreaSqm, 6),
                    new XlsxFormulaCell($"B{r}-C{r}", rc.DiffSqm, 6),
                    new XlsxFormulaCell($"IF(MAX(B{r},C{r})>0,ABS(D{r})/MAX(B{r},C{r}),0)", rc.DiffPercent / 100.0, 7),
                    rc.Status,
                    rc.Notes
                });
            }

            SheetSpec sheet6 = new SheetSpec
            {
                Name = "06_跨方案對帳表",
                RowSeverityColIndex = 5,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("樓層", 14),
                    new ColumnSpec("建照總面積(m²)", 16),
                    new ColumnSpec("參考方案面積(m²)", 18),
                    new ColumnSpec("面積差(m²)", 14),
                    new ColumnSpec("偏差率", 12),
                    new ColumnSpec("狀態", 12),
                    new ColumnSpec("說明", 46)
                },
                Rows = s6Rows
            };

            return new List<SheetSpec> { sheet1, sheet2, sheet3, sheet4, sheet5, sheet6 };
        }

        private static double floorsSum(List<FloorAreaBreakdownRow> rows, Func<FloorAreaBreakdownRow, double> sel)
        {
            double tot = 0.0;
            foreach (FloorAreaBreakdownRow r in rows) tot += sel(r);
            return PermitAreaFormulaEngine.RoundHalfUp(tot, 2);
        }

        private static void WriteWorkbook(string filePath, List<SheetSpec> sheets)
        {
            HashSet<string> usedNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (SheetSpec sh in sheets)
            {
                sh.SafeName = SanitizeSheetName(sh.Name, usedNames);
            }

            List<string> sharedStrings = new List<string>();
            Dictionary<string, int> stringMap = new Dictionary<string, int>(StringComparer.Ordinal);

            int InternString(string str)
            {
                string clean = SanitizeXmlText(str);
                if (stringMap.TryGetValue(clean, out int existing)) return existing;
                int idx = sharedStrings.Count;
                sharedStrings.Add(clean);
                stringMap[clean] = idx;
                return idx;
            }

            List<KeyValuePair<string, string>> sheetFiles = new List<KeyValuePair<string, string>>();

            for (int sIdx = 0; sIdx < sheets.Count; sIdx++)
            {
                SheetSpec sh = sheets[sIdx];
                int colCount = Math.Max(sh.Columns.Count, 1);
                string lastCol = ColLetter(colCount - 1);
                int lastRow = sh.AutoFilterLastRowOverride ?? (sh.Rows.Count + 1);

                StringBuilder colsSb = new StringBuilder();
                if (sh.Columns.Count > 0)
                {
                    colsSb.Append("<cols>");
                    for (int idx = 0; idx < sh.Columns.Count; idx++)
                    {
                        int width = sh.Columns[idx].Width > 0 ? sh.Columns[idx].Width : 18;
                        colsSb.Append("<col min=\"").Append(idx + 1).Append("\" max=\"").Append(idx + 1)
                              .Append("\" width=\"").Append(width).Append("\" customWidth=\"1\"/>");
                    }
                    colsSb.Append("</cols>");
                }

                StringBuilder headerCellsSb = new StringBuilder();
                for (int cIdx = 0; cIdx < sh.Columns.Count; cIdx++)
                {
                    string refCell = ColLetter(cIdx) + "1";
                    int sId = InternString(sh.Columns[cIdx].Header ?? "");
                    headerCellsSb.Append("<c r=\"").Append(refCell).Append("\" t=\"s\" s=\"1\"><v>").Append(sId).Append("</v></c>");
                }
                string headerRowXml = "<row r=\"1\" ht=\"24\" customHeight=\"1\">" + headerCellsSb + "</row>";

                StringBuilder bodyRowsSb = new StringBuilder();
                for (int rIdx = 0; rIdx < sh.Rows.Count; rIdx++)
                {
                    object[] row = sh.Rows[rIdx];
                    int excelRow = rIdx + 2;
                    int sevStyle = (sh.RowSeverityColIndex.HasValue && sh.RowSeverityColIndex.Value < row.Length)
                        ? ResolveSeverityStyle(row[sh.RowSeverityColIndex.Value])
                        : 0;
                    bool isSumRow = sh.SummaryRowExcelIndex.HasValue && excelRow == sh.SummaryRowExcelIndex.Value;

                    bodyRowsSb.Append("<row r=\"").Append(excelRow).Append("\">");
                    for (int cIdx = 0; cIdx < sh.Columns.Count; cIdx++)
                    {
                        string refCell = ColLetter(cIdx) + excelRow;
                        object rawVal = cIdx < row.Length ? row[cIdx] : "";
                        int baseStyle = isSumRow ? 8 : 0;

                        if (rawVal is XlsxFormulaCell fc)
                        {
                            int st = fc.StyleIndex;
                            bodyRowsSb.Append("<c r=\"").Append(refCell).Append("\" s=\"").Append(st).Append("\"><f>")
                                      .Append(SanitizeXmlText(fc.Formula))
                                      .Append("</f><v>")
                                      .Append(fc.CachedValue.ToString(CultureInfo.InvariantCulture))
                                      .Append("</v></c>");
                        }
                        else if (rawVal is XlsxStyledNumber sn)
                        {
                            bodyRowsSb.Append("<c r=\"").Append(refCell).Append("\" s=\"").Append(sn.StyleIndex).Append("\"><v>")
                                      .Append(sn.Value.ToString(CultureInfo.InvariantCulture))
                                      .Append("</v></c>");
                        }
                        else if (TryGetNumeric(rawVal, out double num))
                        {
                            bodyRowsSb.Append("<c r=\"").Append(refCell).Append("\" s=\"").Append(baseStyle).Append("\"><v>")
                                      .Append(num.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        }
                        else
                        {
                            int cellStyle = (sh.RowSeverityColIndex.HasValue && cIdx == sh.RowSeverityColIndex.Value && sevStyle != 0)
                                ? sevStyle
                                : baseStyle;
                            int sId = InternString(rawVal == null ? "" : Convert.ToString(rawVal, CultureInfo.InvariantCulture));
                            bodyRowsSb.Append("<c r=\"").Append(refCell).Append("\" t=\"s\" s=\"").Append(cellStyle).Append("\"><v>")
                                      .Append(sId).Append("</v></c>");
                        }
                    }
                    bodyRowsSb.Append("</row>");
                }

                string autoFilterXml = (sh.EnableAutoFilter && sh.Columns.Count > 0 && lastRow >= 1)
                    ? "<autoFilter ref=\"A1:" + lastCol + lastRow + "\"/>"
                    : "";

                string sheetXml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
                    + "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/relationships\">\n"
                    + "  <sheetViews>\n"
                    + "    <sheetView workbookViewId=\"0\">\n"
                    + "      <pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/>\n"
                    + "    </sheetView>\n"
                    + "  </sheetViews>\n"
                    + "  <sheetFormatPr defaultRowHeight=\"20\"/>\n"
                    + "  " + colsSb + "\n"
                    + "  <sheetData>" + headerRowXml + bodyRowsSb + "</sheetData>\n"
                    + "  " + autoFilterXml + "\n"
                    + "</worksheet>";

                sheetFiles.Add(new KeyValuePair<string, string>("xl/worksheets/sheet" + (sIdx + 1) + ".xml", sheetXml));
            }

            StringBuilder sstSb = new StringBuilder();
            sstSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            sstSb.Append("<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" count=\"")
                 .Append(sharedStrings.Count).Append("\" uniqueCount=\"").Append(sharedStrings.Count).Append("\">\n");
            foreach (string s in sharedStrings)
            {
                sstSb.Append("  <si><t xml:space=\"preserve\">").Append(s).Append("</t></si>\n");
            }
            sstSb.Append("</sst>");

            const string stylesXml = @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<styleSheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
  <fonts count=""7"">
    <font><sz val=""10""/><color rgb=""FF0F172A""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FFFFFFFF""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF991B1B""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF92400E""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF1E40AF""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF166534""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF0F172A""/><name val=""Microsoft JhengHei""/></font>
  </fonts>
  <fills count=""8"">
    <fill><patternFill patternType=""none""/></fill>
    <fill><patternFill patternType=""gray125""/></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FF1E293B""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFFEE2E2""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFFEF3C7""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFDBEAFE""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFDCFCE7""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFF1F5F9""/></patternFill></fill>
  </fills>
  <borders count=""2"">
    <border><left/><right/><top/><bottom/><diagonal/></border>
    <border>
      <left style=""thin""><color rgb=""FFE2E8F0""/></left>
      <right style=""thin""><color rgb=""FFE2E8F0""/></right>
      <top style=""thin""><color rgb=""FFE2E8F0""/></top>
      <bottom style=""thin""><color rgb=""FFE2E8F0""/></bottom>
      <diagonal/>
    </border>
  </borders>
  <cellStyleXfs count=""1"">
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0""/>
  </cellStyleXfs>
  <cellXfs count=""9"">
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyBorder=""1"" applyAlignment=""1""><alignment vertical=""top"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""1"" fillId=""2"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""2"" fillId=""3"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""3"" fillId=""4"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""4"" fillId=""5"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""5"" fillId=""6"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""4"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyNumberFormat=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""right"" vertical=""center""/></xf>
    <xf numFmtId=""10"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyNumberFormat=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""right"" vertical=""center""/></xf>
    <xf numFmtId=""4"" fontId=""6"" fillId=""7"" borderId=""1"" xfId=""0"" applyNumberFormat=""1"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""right"" vertical=""center""/></xf>
  </cellXfs>
  <cellStyles count=""1"">
    <cellStyle name=""Normal"" xfId=""0"" builtinId=""0""/>
  </cellStyles>
</styleSheet>";

            StringBuilder wbSb = new StringBuilder();
            wbSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            wbSb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/relationships\">\n");
            wbSb.Append("  <calcPr fullCalcOnLoad=\"1\"/>\n  <sheets>\n");
            for (int i = 0; i < sheets.Count; i++)
            {
                wbSb.Append("    <sheet name=\"").Append(SanitizeXmlText(sheets[i].SafeName)).Append("\" sheetId=\"")
                    .Append(i + 1).Append("\" r:id=\"rId").Append(i + 1).Append("\"/>\n");
            }
            wbSb.Append("  </sheets>\n</workbook>");

            StringBuilder wbRelsSb = new StringBuilder();
            wbRelsSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            wbRelsSb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n");
            for (int i = 0; i < sheets.Count; i++)
            {
                wbRelsSb.Append("  <Relationship Id=\"rId").Append(i + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/worksheet\" Target=\"worksheets/sheet")
                        .Append(i + 1).Append(".xml\"/>\n");
            }
            wbRelsSb.Append("  <Relationship Id=\"rId").Append(sheets.Count + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/styles\" Target=\"styles.xml\"/>\n");
            wbRelsSb.Append("  <Relationship Id=\"rId").Append(sheets.Count + 2).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/sharedStrings\" Target=\"sharedStrings.xml\"/>\n");
            wbRelsSb.Append("</Relationships>");

            const string rootRelsXml = @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
  <Relationship Id=""rId1"" Type=""http://schemas.openxmlformats.org/officeDocument/relationships/officeDocument"" Target=""xl/workbook.xml""/>
</Relationships>";

            StringBuilder ctSb = new StringBuilder();
            ctSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            ctSb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n");
            ctSb.Append("  <Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>\n");
            ctSb.Append("  <Default Extension=\"xml\" ContentType=\"application/xml\"/>\n");
            ctSb.Append("  <Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>\n");
            ctSb.Append("  <Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>\n");
            ctSb.Append("  <Override PartName=\"/xl/sharedStrings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml\"/>\n");
            for (int i = 0; i < sheets.Count; i++)
            {
                ctSb.Append("  <Override PartName=\"/xl/worksheets/sheet").Append(i + 1).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>\n");
            }
            ctSb.Append("</Types>");

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(filePath)) File.Delete(filePath);

            Encoding utf8NoBom = new UTF8Encoding(false);
            using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create, false, utf8NoBom))
            {
                void AddTextEntry(string entryName, string text)
                {
                    ZipArchiveEntry entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
                    using (Stream st = entry.Open())
                    using (StreamWriter sw = new StreamWriter(st, utf8NoBom))
                    {
                        sw.Write(text);
                    }
                }

                AddTextEntry("[Content_Types].xml", ctSb.ToString());
                AddTextEntry("_rels/.rels", rootRelsXml);
                AddTextEntry("xl/workbook.xml", wbSb.ToString());
                AddTextEntry("xl/_rels/workbook.xml.rels", wbRelsSb.ToString());
                AddTextEntry("xl/styles.xml", stylesXml);
                AddTextEntry("xl/sharedStrings.xml", sstSb.ToString());
                foreach (KeyValuePair<string, string> kv in sheetFiles)
                {
                    AddTextEntry(kv.Key, kv.Value);
                }
            }
        }
    }
}
