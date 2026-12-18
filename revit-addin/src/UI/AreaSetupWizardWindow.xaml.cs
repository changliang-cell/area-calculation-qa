using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AreaCalculationQA.Models;
using Microsoft.Win32;

namespace AreaCalculationQA.UI
{
    public partial class AreaSetupWizardWindow : Window
    {
        private class SetupRuleItem
        {
            public string DisplayName { get; set; }
            public string FilePath { get; set; }
        }

        private readonly Func<AreaSetupExecutionOptions, AreaSetupExecutionResult> _executeFunc;
        private readonly Func<long, AreaSetupPreflightState> _refreshFunc;
        private readonly List<SetupRuleItem> _ruleItems = new List<SetupRuleItem>();
        private AreaSetupPreflightState _state;
        private bool _suppressSchemeSelection;

        public AreaSetupWizardWindow(
            AreaSetupPreflightState initialState,
            Func<AreaSetupExecutionOptions, AreaSetupExecutionResult> executeFunc,
            Func<long, AreaSetupPreflightState> refreshFunc)
        {
            InitializeComponent();
            _state = initialState;
            _executeFunc = executeFunc;
            _refreshFunc = refreshFunc;
            LoadRulePresets();
            RenderState();
        }

        private void LoadRulePresets()
        {
            _ruleItems.Clear();
            string rulesDir = AreaAuditWindow.GetRulesDirectory();
            if (Directory.Exists(rulesDir))
            {
                foreach (string file in Directory.GetFiles(rulesDir, "*.json").OrderBy(f => f))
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
                    _ruleItems.Add(new SetupRuleItem { DisplayName = name, FilePath = file });
                }
            }

            CboSetupRules.ItemsSource = null;
            CboSetupRules.ItemsSource = _ruleItems;
            if (_ruleItems.Count > 0)
            {
                SetupRuleItem prefer = _ruleItems.FirstOrDefault(p => p.FilePath.IndexOf("national-standard", StringComparison.OrdinalIgnoreCase) >= 0) ?? _ruleItems[0];
                CboSetupRules.SelectedItem = prefer;
            }
        }

        private void BtnBrowseRule_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Title = "選擇建照面積規則 JSON 檔",
                Filter = "規則設定檔 (*.json)|*.json|所有檔案 (*.*)|*.*",
                InitialDirectory = AreaAuditWindow.GetRulesDirectory()
            };
            if (dlg.ShowDialog(this) == true)
            {
                SetupRuleItem existing = _ruleItems.FirstOrDefault(p => string.Equals(p.FilePath, dlg.FileName, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    existing = new SetupRuleItem
                    {
                        DisplayName = "[自訂] " + Path.GetFileName(dlg.FileName),
                        FilePath = dlg.FileName
                    };
                    _ruleItems.Add(existing);
                    CboSetupRules.ItemsSource = null;
                    CboSetupRules.ItemsSource = _ruleItems;
                }
                CboSetupRules.SelectedItem = existing;
            }
        }

        private static SolidColorBrush GreenBrush() => new SolidColorBrush(Color.FromRgb(22, 101, 52));
        private static SolidColorBrush AmberBrush() => new SolidColorBrush(Color.FromRgb(180, 83, 9));

        private void RenderState()
        {
            if (_state == null) return;
            TxtModelName.Text = "模型：" + _state.DocumentTitle;

            _suppressSchemeSelection = true;
            try
            {
                CboTargetScheme.ItemsSource = _state.AvailableSchemes;
                if (_state.FarSchemeId > 0)
                {
                    CboTargetScheme.SelectedValue = _state.FarSchemeId;
                }
            }
            finally
            {
                _suppressSchemeSelection = false;
            }

            if (_state.FarSchemeExists)
            {
                TxtSchemeStatus.Text = "已就緒（" + _state.FarSchemeName + "）";
                TxtSchemeStatus.Foreground = GreenBrush();
                BoxMissingSchemeHint.Visibility = Visibility.Collapsed;
            }
            else
            {
                TxtSchemeStatus.Text = "尚未建立任何可用 AreaScheme";
                TxtSchemeStatus.Foreground = AmberBrush();
                BoxMissingSchemeHint.Visibility = Visibility.Visible;
            }

            int boundCnt = _state.BoundParamCount;
            TxtParamStatus.Text = boundCnt == 6 ? "已全部綁定 (6/6)" : ("已綁定 " + boundCnt + "/6 項（將自動補齊）");
            TxtParamStatus.Foreground = boundCnt == 6 ? GreenBrush() : AmberBrush();

            bool bothSched = _state.DetailScheduleExists && _state.SummaryScheduleExists;
            TxtSchedulesStatus.Text = bothSched
                ? "雙明細表皆已就緒"
                : (_state.DetailScheduleExists || _state.SummaryScheduleExists ? "部分就緒（將補建缺漏表）" : "待建置雙建照明細表");
            TxtSchedulesStatus.Foreground = bothSched ? GreenBrush() : AmberBrush();

            TxtColorStatus.Text = _state.ColorFillSchemeExists
                ? "已存在（" + _state.ExistingColorFillName + "）"
                : "待建置 8 類標準配色";
            TxtColorStatus.Foreground = _state.ColorFillSchemeExists ? GreenBrush() : AmberBrush();

            int missingCnt = _state.MissingAreaPlanLevels != null ? _state.MissingAreaPlanLevels.Count : 0;
            TxtAreaPlansStatus.Text = "已有 " + _state.FarAreaPlanViewCount + " 張 / 共 " + _state.TotalModelLevelCount + " 層（缺 " + missingCnt + " 層）";
            TxtAreaPlansStatus.Foreground = (missingCnt == 0 && _state.FarAreaPlanViewCount > 0) ? GreenBrush() : AmberBrush();

            ListMissingLevels.ItemsSource = _state.MissingAreaPlanLevels;
            BoxMissingLevels.Visibility = missingCnt > 0 ? Visibility.Visible : Visibility.Collapsed;

            string tmplTxt = _state.ViewTemplateExists ? "樣板✓" : "樣板待建";
            string tagTxt = _state.AreaTagExists ? "標籤✓" : "標籤待建";
            TxtTemplateTagStatus.Text = tmplTxt + " / " + tagTxt;
            TxtTemplateTagStatus.Foreground = (_state.ViewTemplateExists && _state.AreaTagExists) ? GreenBrush() : AmberBrush();

            TxtLegendStatus.Text = _state.PureLegendViewExists
                ? "已存在（" + _state.ExistingPureLegendName + "）"
                : (_state.HasAnyBaseLegendInModel ? "待建純 Legend 圖例" : "待建（模型無既有 Legend，改建製圖視圖）");
            TxtLegendStatus.Foreground = _state.PureLegendViewExists ? GreenBrush() : AmberBrush();

            TxtSummaryViewStatus.Text = (_state.SummaryFormulaViewExists ? "總表已存在" : "待建總表視圖") + "｜已有 " + _state.PlacedFarAreaCount + " 區";
            TxtSummaryViewStatus.Foreground = (_state.SummaryFormulaViewExists && _state.PlacedFarAreaCount > 0) ? GreenBrush() : AmberBrush();

            TxtSharedFileStatus.Text = _state.SharedParamsFileExists
                ? _state.SharedParamsFilePath
                : "找不到參數檔：" + _state.SharedParamsFilePath;

            CboTitleBlocks.ItemsSource = _state.TitleBlocks;
            if (_state.TitleBlocks != null && _state.TitleBlocks.Count > 0 && CboTitleBlocks.SelectedIndex < 0)
            {
                CboTitleBlocks.SelectedIndex = 0;
            }
        }

        private void CboTargetScheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSchemeSelection || _refreshFunc == null) return;
            if (CboTargetScheme.SelectedValue is long sid && sid > 0)
            {
                _state = _refreshFunc(sid);
                RenderState();
            }
        }

        private void BtnSelectAllLevels_Click(object sender, RoutedEventArgs e)
        {
            if (_state?.MissingAreaPlanLevels == null) return;
            foreach (MissingPermitLevelItem lv in _state.MissingAreaPlanLevels) lv.IsSelected = true;
            ListMissingLevels.Items.Refresh();
        }

        private void BtnClearLevels_Click(object sender, RoutedEventArgs e)
        {
            if (_state?.MissingAreaPlanLevels == null) return;
            foreach (MissingPermitLevelItem lv in _state.MissingAreaPlanLevels) lv.IsSelected = false;
            ListMissingLevels.Items.Refresh();
        }

        private void BtnRefreshPreflight_Click(object sender, RoutedEventArgs e)
        {
            if (_refreshFunc != null)
            {
                long sid = CboTargetScheme.SelectedValue is long v ? v : -1;
                _state = _refreshFunc(sid);
                RenderState();
                TxtLogs.Text = "已重新預檢目前模型狀態。";
            }
        }

        private void BtnExecuteSetup_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(
                this,
                "確認要在目前開啟的 Revit 模型中執行「建照面積標準底盤與執照圖面一鍵建置」嗎？\n（所有變更於單一 Transaction 內執行，完成後可隨時以 Ctrl+Z 復原）",
                "確認寫入模型",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            int selectedScale = 200;
            if (CboViewScale.SelectedItem is ComboBoxItem sci && int.TryParse(sci.Tag?.ToString(), out int parsedScale))
            {
                selectedScale = parsedScale;
            }

            string formulaStyle = (CboFormulaStyle.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "permit_detailed";
            SetupRuleItem selRule = CboSetupRules.SelectedItem as SetupRuleItem;
            long targetSchemeId = CboTargetScheme.SelectedValue is long tsid ? tsid : (_state?.FarSchemeId ?? -1);
            long tbId = CboTitleBlocks.SelectedValue is long tbid ? tbid : -1;

            List<long> missingIds = _state?.MissingAreaPlanLevels?
                .Where(m => m.IsSelected)
                .Select(m => m.LevelId)
                .ToList() ?? new List<long>();

            AreaSetupExecutionOptions opts = new AreaSetupExecutionOptions
            {
                RulesFilePath = selRule?.FilePath ?? "",
                SharedParamsFilePath = _state?.SharedParamsFilePath ?? AreaAuditWindow.GetSharedParamsFilePath(),
                TargetAreaSchemeId = targetSchemeId,
                BindSharedParameters = ChkBindParams.IsChecked == true,
                CreateMissingAreaPlans = ChkCreateAreaPlans.IsChecked == true,
                DefaultViewScale = selectedScale,
                SelectedMissingLevelIds = missingIds,
                WriteAreaFormulaParameters = ChkWriteFormulaParams.IsChecked == true,
                OverwriteExistingFormulaCodes = ChkOverwriteFormulaCodes.IsChecked == true,
                CreatePermitAreaTag = ChkCreatePermitTag.IsChecked == true,
                AutoPlaceMissingAreaTags = ChkAutoPlaceTags.IsChecked == true,
                CreateSchedules = ChkCreateSchedules.IsChecked == true,
                ConfigureColorFill = ChkConfigureColor.IsChecked == true,
                ApplyColorFillToExistingViews = ChkApplyColorViews.IsChecked == true,
                CreateOrUpdateViewTemplate = ChkCreateViewTemplate.IsChecked == true,
                HideBoundaryLinesInTemplate = ChkHideBoundaries.IsChecked == true,
                ApplyTemplateToAreaViews = ChkApplyTemplateViews.IsChecked == true,
                CreatePureLegendView = ChkCreatePureLegend.IsChecked == true,
                OverwriteLegendContent = ChkOverwriteLegend.IsChecked == true,
                CreateSummaryFormulaView = ChkCreateSummaryView.IsChecked == true,
                WriteFloorFormulaTextNotes = ChkWriteFloorNotes.IsChecked == true,
                FormulaStyle = formulaStyle,
                CreatePermitSheet = ChkCreatePermitSheet.IsChecked == true,
                SelectedTitleBlockId = tbId,
                SheetNumberPrefix = TxtSheetPrefix.Text
            };

            BtnExecuteSetup.IsEnabled = false;
            AreaSetupExecutionResult res = _executeFunc(opts);
            BtnExecuteSetup.IsEnabled = true;

            if (res != null)
            {
                TxtLogs.Text = string.Join(Environment.NewLine, res.Logs ?? new List<string>());
                if (!res.Succeeded && !string.IsNullOrEmpty(res.ErrorMessage))
                {
                    MessageBox.Show(this, "底盤建置失敗：" + res.ErrorMessage, "AreaCalculationQA", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                else
                {
                    if (_refreshFunc != null)
                    {
                        _state = _refreshFunc(targetSchemeId);
                        RenderState();
                    }
                    MessageBox.Show(this, "建照面積標準底盤與執照圖面建置完成！", "AreaCalculationQA", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
