using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AreaCalculationQA.Engine;
using AreaCalculationQA.Models;
using AreaCalculationQA.RevitBridge;
using Microsoft.Win32;

namespace AreaCalculationQA.UI
{
    public partial class AreaAuditWindow : Window
    {
        private class RulePresetItem
        {
            public string DisplayName { get; set; }
            public string FilePath { get; set; }
        }

        private readonly AreaExternalEventHandler _eventHandler;
        private readonly List<RulePresetItem> _presets = new List<RulePresetItem>();
        private PermitAuditResult _currentResult;

        public AreaAuditWindow(AreaExternalEventHandler eventHandler)
        {
            InitializeComponent();
            _eventHandler = eventHandler;
            LoadDefaultRulePresets();
        }

        public static string GetRulesDirectory()
        {
            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            string direct = Path.Combine(asmDir, "rules");
            if (Directory.Exists(direct)) return direct;
            return asmDir;
        }

        public static string GetSharedParamsFilePath()
        {
            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            string inTemplates = Path.Combine(asmDir, "templates", "AreaCalculation_SharedParams.txt");
            if (File.Exists(inTemplates)) return inTemplates;
            return Path.Combine(asmDir, "AreaCalculation_SharedParams.txt");
        }

        private void LoadDefaultRulePresets()
        {
            _presets.Clear();
            string rulesDir = GetRulesDirectory();
            if (Directory.Exists(rulesDir))
            {
                foreach (string file in Directory.GetFiles(rulesDir, "*.json")
                    .OrderBy(f => f.EndsWith(".template.json", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenBy(f => f))
                {
                    string name = Path.GetFileName(file);
                    try
                    {
                        AreaCalculationRules parsed = AreaCalculationRules.LoadFromFile(file);
                        if (!string.IsNullOrWhiteSpace(parsed.ProfileName))
                        {
                            name = parsed.ProfileName + " (" + Path.GetFileName(file) + ")";
                        }
                    }
                    catch { }
                    _presets.Add(new RulePresetItem { DisplayName = name, FilePath = file });
                }
            }

            CboRules.ItemsSource = null;
            CboRules.ItemsSource = _presets;
            if (_presets.Count > 0)
            {
                RulePresetItem prefer = _presets.FirstOrDefault(p => p.FilePath.IndexOf("national-standard", StringComparison.OrdinalIgnoreCase) >= 0) ?? _presets[0];
                CboRules.SelectedItem = prefer;
            }
        }

        private void CboRules_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            RulePresetItem item = CboRules.SelectedItem as RulePresetItem;
            if (item == null || !File.Exists(item.FilePath)) return;
            try
            {
                AreaCalculationRules r = AreaCalculationRules.LoadFromFile(item.FilePath);
                if (r.SiteConfig != null)
                {
                    TxtSiteArea.Text = r.SiteConfig.SiteAreaSqm.ToString("F2", CultureInfo.InvariantCulture);
                    TxtMaxCovPct.Text = r.SiteConfig.MaxBuildingCoveragePct.ToString("F1", CultureInfo.InvariantCulture);
                    TxtMaxFarPct.Text = r.SiteConfig.MaxFarPct.ToString("F1", CultureInfo.InvariantCulture);
                    TxtBonusFarPct.Text = r.SiteConfig.BonusFarPct.ToString("F1", CultureInfo.InvariantCulture);
                    TxtMaxExcPct.Text = r.SiteConfig.MaxExcavationRatePct.ToString("F1", CultureInfo.InvariantCulture);
                }
            }
            catch { }
        }

        public void RefreshModelSchemes()
        {
            RulePresetItem selected = CboRules.SelectedItem as RulePresetItem;
            _eventHandler.Enqueue(new AreaPendingRequest
            {
                Kind = AreaActionKind.InspectSchemes,
                RulesFilePath = selected != null ? selected.FilePath : "",
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg,
                OnSchemesDone = (sd, err) =>
                {
                    if (!string.IsNullOrEmpty(err) || sd == null) return;

                    List<AreaSchemeOption> farChoices = new List<AreaSchemeOption>
                    {
                        new AreaSchemeOption { Id = -1, Name = "自動偵測主容積方案", AreaCount = sd.Schemes.Sum(x => x.AreaCount) }
                    };
                    farChoices.AddRange(sd.Schemes);
                    CboFarScheme.ItemsSource = farChoices;
                    if (sd.SuggestedFarSchemeId > 0) CboFarScheme.SelectedValue = sd.SuggestedFarSchemeId;
                    else CboFarScheme.SelectedIndex = 0;

                    List<AreaSchemeOption> covChoices = new List<AreaSchemeOption>
                    {
                        new AreaSchemeOption { Id = -1, Name = "自動偵測 / 地上最大層推估", AreaCount = 0 }
                    };
                    covChoices.AddRange(sd.Schemes);
                    CboCovScheme.ItemsSource = covChoices;
                    if (sd.SuggestedCoverageSchemeId > 0) CboCovScheme.SelectedValue = sd.SuggestedCoverageSchemeId;
                    else CboCovScheme.SelectedIndex = 0;

                    List<AreaSchemeOption> refChoices = new List<AreaSchemeOption>
                    {
                        new AreaSchemeOption { Id = -1, Name = "自動偵測參考對照方案", AreaCount = 0 }
                    };
                    refChoices.AddRange(sd.Schemes);
                    CboRefScheme.ItemsSource = refChoices;
                    if (sd.SuggestedReferenceSchemeId > 0) CboRefScheme.SelectedValue = sd.SuggestedReferenceSchemeId;
                    else CboRefScheme.SelectedIndex = 0;

                    string siteNote = "";
                    if (sd.DetectedSiteAreaSqm.HasValue && sd.DetectedSiteAreaSqm.Value > 1.0)
                    {
                        TxtSiteArea.Text = sd.DetectedSiteAreaSqm.Value.ToString("F2", CultureInfo.InvariantCulture);
                        siteNote = "（已自動讀取模型基地面積 " + sd.DetectedSiteAreaSqm.Value.ToString("N2", CultureInfo.InvariantCulture) + " m²）";
                    }

                    TxtStatus.Text = "已讀取模型「" + sd.DocumentTitle + "」共有 " + sd.Schemes.Count + " 個面積方案。" + siteNote;
                }
            });
        }

        public void ClearOnDocumentClosed()
        {
            _currentResult = null;
            GridIssues.ItemsSource = null;
            GridMetrics.ItemsSource = null;
            GridFloors.ItemsSource = null;
            GridBalcony.ItemsSource = null;
            GridFormulas.ItemsSource = null;
            GridReconciliations.ItemsSource = null;
            CboFormulaFloorFilter.Items.Clear();
            TxtFormulaCount.Text = "顯示 0 筆";
            BtnExportHtml.IsEnabled = false;
            BtnExportXlsx.IsEnabled = false;
            KpiCov.Text = "-";
            KpiFar.Text = "-";
            Kpi15.Text = "-";
            KpiPhExc.Text = "-";
            KpiTotalFloor.Text = "-";
            KpiBlockerWarn.Text = "0 / 0";
            KpiGate.Text = "文件已關閉";
            TxtProjectMeta.Text = "原模型文件已關閉 — 請於新模型重新執行唯讀檢核";
            TxtStatus.Text = "已清除上一份模型之檢核結果。";
        }

        private void BtnRefreshSchemes_Click(object sender, RoutedEventArgs e)
        {
            RefreshModelSchemes();
        }

        private void BtnBrowseRule_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "選擇建照面積規則 JSON 檔",
                Filter = "規則設定檔 (*.json)|*.json|所有檔案 (*.*)|*.*",
                InitialDirectory = GetRulesDirectory()
            };
            if (dlg.ShowDialog(this) == true)
            {
                RulePresetItem existing = _presets.FirstOrDefault(p => string.Equals(p.FilePath, dlg.FileName, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    existing = new RulePresetItem
                    {
                        DisplayName = "[自訂] " + Path.GetFileName(dlg.FileName),
                        FilePath = dlg.FileName
                    };
                    _presets.Add(existing);
                    CboRules.ItemsSource = null;
                    CboRules.ItemsSource = _presets;
                }
                CboRules.SelectedItem = existing;
            }
        }

        private static double? TryParseNullableDouble(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            {
                return v;
            }
            return null;
        }

        private void BtnRunAudit_Click(object sender, RoutedEventArgs e)
        {
            RulePresetItem selectedRule = CboRules.SelectedItem as RulePresetItem;
            long farId = CboFarScheme.SelectedValue is long fl ? fl : -1;
            long covId = CboCovScheme.SelectedValue is long cl ? cl : -1;
            long refId = CboRefScheme.SelectedValue is long rl ? rl : -1;

            AreaAuditRunOptions opts = new AreaAuditRunOptions
            {
                RulesFilePath = selectedRule != null ? selectedRule.FilePath : "",
                SelectedFarSchemeId = farId,
                SelectedCoverageSchemeId = covId,
                SelectedReferenceSchemeId = refId,
                SiteAreaSqmOverride = TryParseNullableDouble(TxtSiteArea.Text),
                MaxCoveragePctOverride = TryParseNullableDouble(TxtMaxCovPct.Text),
                MaxFarPctOverride = TryParseNullableDouble(TxtMaxFarPct.Text),
                BonusFarPctOverride = TryParseNullableDouble(TxtBonusFarPct.Text),
                MaxExcavationPctOverride = TryParseNullableDouble(TxtMaxExcPct.Text),
                CheckDrawingStandards = ChkDrawing.IsChecked == true,
                CheckReconciliation = ChkRecon.IsChecked == true
            };

            BtnRunAudit.IsEnabled = false;
            TxtStatus.Text = "正在執行唯讀建照面積／容積與幾何計算式檢核...";

            _eventHandler.Enqueue(new AreaPendingRequest
            {
                Kind = AreaActionKind.RunAudit,
                RunOptions = opts,
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg,
                OnAuditDone = (res, err) =>
                {
                    BtnRunAudit.IsEnabled = true;
                    if (!string.IsNullOrEmpty(err) || res == null)
                    {
                        TxtStatus.Text = "檢核失敗：" + (err ?? "未知錯誤");
                        return;
                    }
                    RenderResult(res);
                }
            });
        }

        private void RenderResult(PermitAuditResult res)
        {
            _currentResult = res;
            PermitAuditMeta m = res.Meta ?? new PermitAuditMeta();
            PermitAuditSummary s = res.Summary ?? new PermitAuditSummary();
            Exemption15Breakdown e15 = res.Exemption15 ?? new Exemption15Breakdown();

            TxtProjectMeta.Text = "專案：" + m.DocumentTitle +
                                  " ｜ 規則：" + m.ProfileName +
                                  " ｜ 主容積方案：" + (string.IsNullOrEmpty(m.FarSchemeName) ? "未找到" : m.FarSchemeName) +
                                  " ｜ 耗時 " + m.ElapsedMs + " ms";

            KpiCov.Text = s.ActualCoveragePct.ToString("F2", CultureInfo.InvariantCulture) + "%";
            KpiCovSub.Text = s.BuildingCoverageAreaSqm.ToString("N1") + " / 上限 " + s.MaxCoveragePct.ToString("F1") + "%";

            KpiFar.Text = s.ActualFarPct.ToString("F2", CultureInfo.InvariantCulture) + "%";
            KpiFarSub.Text = s.EffectiveFarAreaSqm.ToString("N1") + " / " + s.MaxAllowedFarSqm.ToString("N1") + " m²";

            Kpi15.Text = e15.UtilizationPct.ToString("F1", CultureInfo.InvariantCulture) + "%";
            Kpi15Sub.Text = e15.TotalExempt15Sqm.ToString("N1") + " / " + e15.Cap15Sqm.ToString("N1") + " m²";

            KpiPhExc.Text = s.PenthouseProjectedSqm.ToString("N1") + " · " + s.ActualExcavationPct.ToString("F1") + "%";
            KpiPhExcSub.Text = "屋突上限 " + s.PenthouseAllowedSqm.ToString("N1") + " m² ｜ 開挖限 " + s.MaxExcavationPct.ToString("F0") + "%";

            KpiTotalFloor.Text = s.TotalFloorAreaSqm.ToString("N2");
            KpiTotalFloorSub.Text = "有效 " + s.TotalAreaCount + " 區 / 可展式 " + s.FormulaDecomposedCount + " 筆";

            KpiBlockerWarn.Text = s.BlockerCount + " / " + s.WarningCount;
            KpiGate.Text = s.BlockerCount > 0 ? "禁止送審 (有 BLOCKER)" : (s.WarningCount > 0 ? "須複核 (WARNING)" : "合規通過 (PASS)");

            List<string> groups = res.Issues.Select(i => i.Group).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct().OrderBy(g => g).ToList();
            CboGroup.Items.Clear();
            CboGroup.Items.Add("全部");
            foreach (string g in groups) CboGroup.Items.Add(g);
            CboGroup.SelectedIndex = 0;

            ApplyIssueFilter();

            GridMetrics.ItemsSource = res.MetricRows;
            GridFloors.ItemsSource = res.FloorRows;
            GridBalcony.ItemsSource = res.BalconyRows;
            GridReconciliations.ItemsSource = res.Reconciliations;

            CboFormulaFloorFilter.Items.Clear();
            CboFormulaFloorFilter.Items.Add("全部樓層");
            if (res.FormulaItems != null)
            {
                foreach (string lv in res.FormulaItems.Select(fi => fi.Level).Where(l => !string.IsNullOrWhiteSpace(l)).Distinct())
                {
                    CboFormulaFloorFilter.Items.Add(lv);
                }
            }
            CboFormulaFloorFilter.SelectedIndex = 0;
            ApplyFormulaFilter();

            BtnExportHtml.IsEnabled = true;
            BtnExportXlsx.IsEnabled = true;
            PublishToSuiteBus(res);
            TxtStatus.Text = "檢核完成（零模型寫入）：BLOCKER " + s.BlockerCount + " 筆、WARNING " + s.WarningCount + " 筆、INFO " + s.InfoCount + " 筆。";
        }

        private static void PublishToSuiteBus(PermitAuditResult res)
        {
            if (res == null) return;
            try
            {
                string proj = res.Meta?.DocumentTitle ?? "Untitled";
                string safe = System.Text.RegularExpressions.Regex.Replace(proj, @"[\\/:*?""<>|]+", "_");
                if (safe.Length > 60) safe = safe.Substring(0, 60);
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArchQASuite", "runs", safe);
                Directory.CreateDirectory(dir);
                var payload = new
                {
                    moduleId = "area-calculation",
                    moduleTitle = "建照面積與容積 QA",
                    projectName = proj,
                    generatedAt = res.Meta?.GeneratedAt ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    blockerCount = res.Summary?.BlockerCount ?? 0,
                    warningCount = res.Summary?.WarningCount ?? 0,
                    passSummary = string.Format("總樓地板 {0:N1} m²｜容積率 {1:F1}%/{2:F1}%｜共 {3} 區",
                        res.Summary?.TotalFloorAreaSqm ?? 0,
                        res.Summary?.ActualFarPct ?? 0,
                        res.Summary?.MaxAllowedFarPct ?? 0,
                        res.Summary?.TotalAreaCount ?? 0),
                    issues = (res.Issues ?? new List<PermitIssueItem>())
                        .Where(i => string.Equals(i.Severity, "BLOCKER", StringComparison.OrdinalIgnoreCase) || string.Equals(i.Severity, "WARNING", StringComparison.OrdinalIgnoreCase))
                        .Select(i => new
                        {
                            severity = (i.Severity ?? "WARNING").ToUpperInvariant(),
                            location = string.IsNullOrWhiteSpace(i.SpaceLocation) ? (i.Level ?? "") : i.SpaceLocation,
                            target = i.TargetName ?? i.ElementName ?? "",
                            summary = i.Message ?? "",
                            action = i.Suggestion ?? ""
                        }).ToList()
                };
                File.WriteAllText(Path.Combine(dir, "area-calculation.summary.json"), Newtonsoft.Json.JsonConvert.SerializeObject(payload, Newtonsoft.Json.Formatting.Indented), System.Text.Encoding.UTF8);
            }
            catch { }
        }

        private void FilterIssues_Changed(object sender, EventArgs e)
        {
            ApplyIssueFilter();
        }

        private void ApplyIssueFilter()
        {
            if (_currentResult == null) return;
            string q = (TxtSearch.Text ?? "").Trim().ToLowerInvariant();
            string sev = (CboSeverity.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            string grp = CboGroup.SelectedItem as string;
            if (grp == "全部") grp = "";

            List<PermitIssueItem> filtered = _currentResult.Issues.Where(i =>
            {
                if (!string.IsNullOrEmpty(sev) && !string.Equals(i.Severity, sev, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrEmpty(grp) && !string.Equals(i.Group, grp, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrEmpty(q))
                {
                    string blob = (i.Code + " " + i.Group + " " + i.CodeArticle + " " + i.Building + " " + i.Level + " " + i.SpaceLocation + " " + i.ElementName + " " + i.TargetName + " " + i.Message + " " + i.Suggestion).ToLowerInvariant();
                    if (!blob.Contains(q)) return false;
                }
                return true;
            }).ToList();

            GridIssues.ItemsSource = filtered;
            TxtIssueCount.Text = "顯示 " + filtered.Count + " / " + _currentResult.Issues.Count + " 筆";
        }

        private void FilterFormulas_Changed(object sender, EventArgs e)
        {
            ApplyFormulaFilter();
        }

        private void ApplyFormulaFilter()
        {
            if (_currentResult == null || _currentResult.FormulaItems == null) return;
            string lv = CboFormulaFloorFilter.SelectedItem as string;
            if (lv == "全部樓層") lv = "";
            string q = (TxtFormulaSearch.Text ?? "").Trim().ToLowerInvariant();

            List<PermitFormulaItem> filtered = _currentResult.FormulaItems.Where(fi =>
            {
                if (!string.IsNullOrEmpty(lv) && !string.Equals(fi.Level, lv, StringComparison.OrdinalIgnoreCase)) return false;
                if (!string.IsNullOrEmpty(q))
                {
                    string blob = (fi.Building + " " + fi.Level + " " + fi.FormulaCode + " " + fi.CategoryName + " " + fi.Name + " " + fi.GeometricFormula).ToLowerInvariant();
                    if (!blob.Contains(q)) return false;
                }
                return true;
            }).ToList();

            GridFormulas.ItemsSource = filtered;
            TxtFormulaCount.Text = "顯示 " + filtered.Count + " / " + _currentResult.FormulaItems.Count + " 筆";
        }

        private void GridIssues_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            PermitIssueItem item = GridIssues.SelectedItem as PermitIssueItem;
            if (item == null) return;
            _eventHandler.Enqueue(new AreaPendingRequest
            {
                Kind = AreaActionKind.SelectAndZoom,
                ViewId = item.ViewId,
                ElementIds = item.ElementIds ?? new List<long>(),
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg
            });
        }

        private void GridFormulas_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            PermitFormulaItem fi = GridFormulas.SelectedItem as PermitFormulaItem;
            if (fi == null || fi.ElementId <= 0) return;
            _eventHandler.Enqueue(new AreaPendingRequest
            {
                Kind = AreaActionKind.SelectAndZoom,
                ViewId = fi.ViewId,
                ElementIds = new List<long> { fi.ElementId },
                UiDispatcher = Dispatcher,
                OnStatus = msg => TxtStatus.Text = msg
            });
        }

        private AreaCalculationRules GetCurrentEffectiveRules()
        {
            RulePresetItem selectedRule = CboRules.SelectedItem as RulePresetItem;
            AreaCalculationRules r = (selectedRule != null && File.Exists(selectedRule.FilePath))
                ? AreaCalculationRules.LoadFromFile(selectedRule.FilePath)
                : new AreaCalculationRules();

            double? sa = TryParseNullableDouble(TxtSiteArea.Text);
            double? cov = TryParseNullableDouble(TxtMaxCovPct.Text);
            double? far = TryParseNullableDouble(TxtMaxFarPct.Text);
            double? bon = TryParseNullableDouble(TxtBonusFarPct.Text);
            double? exc = TryParseNullableDouble(TxtMaxExcPct.Text);
            if (sa.HasValue) r.SiteConfig.SiteAreaSqm = sa.Value;
            if (cov.HasValue) r.SiteConfig.MaxBuildingCoveragePct = cov.Value;
            if (far.HasValue) r.SiteConfig.MaxFarPct = far.Value;
            if (bon.HasValue) r.SiteConfig.BonusFarPct = bon.Value;
            if (exc.HasValue) r.SiteConfig.MaxExcavationRatePct = exc.Value;
            return r;
        }

        private void BtnExportHtml_Click(object sender, RoutedEventArgs e)
        {
            if (_currentResult == null) return;
            SaveFileDialog dlg = new SaveFileDialog
            {
                Title = "匯出建照面積離線互動式 HTML 儀表板",
                Filter = "HTML 儀表板 (*.html)|*.html",
                FileName = SanitizeFileName(_currentResult.Meta?.DocumentTitle ?? "PermitArea") + "_area-qa-report.html"
            };
            if (dlg.ShowDialog(this) == true)
            {
                try
                {
                    AreaHtmlExporter.Export(_currentResult, dlg.FileName);
                    App.LastExportedHtmlPath = dlg.FileName;
                    TxtStatus.Text = "已匯出 HTML 報告：" + dlg.FileName;
                    Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "匯出 HTML 失敗：" + ex.Message, "AreaCalculationQA", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void BtnExportXlsx_Click(object sender, RoutedEventArgs e)
        {
            if (_currentResult == null) return;
            SaveFileDialog dlg = new SaveFileDialog
            {
                Title = "匯出台灣建照面積計算總表 Excel (含活公式 .xlsx)",
                Filter = "Excel 活頁簿 (*.xlsx)|*.xlsx",
                FileName = SanitizeFileName(_currentResult.Meta?.DocumentTitle ?? "PermitArea") + "_建照面積計算總表.xlsx"
            };
            if (dlg.ShowDialog(this) == true)
            {
                try
                {
                    AreaXlsxExporter.Export(_currentResult, GetCurrentEffectiveRules(), dlg.FileName);
                    TxtStatus.Text = "已匯出建照 Excel 總表（含 6 工作表與活公式）：" + dlg.FileName;
                    Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "匯出 Excel 失敗：" + ex.Message, "AreaCalculationQA", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private static string SanitizeFileName(string name)
        {
            string s = string.IsNullOrWhiteSpace(name) ? "PermitArea" : name;
            foreach (char ch in Path.GetInvalidFileNameChars()) s = s.Replace(ch, '_');
            return s;
        }
    }
}
