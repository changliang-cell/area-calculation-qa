using System;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using AreaCalculationQA.Commands;
using AreaCalculationQA.UI;

namespace AreaCalculationQA
{
    public class App : IExternalApplication
    {
        public static string LastExportedHtmlPath { get; set; } = "";

        public Result OnStartup(UIControlledApplication application)
        {
            const string tabName = "建照面積 QA";
            const string qaPanelName = "法規與面積檢核";
            const string setupPanelName = "執照圖面建置";

            try
            {
                application.CreateRibbonTab(tabName);
            }
            catch
            {
                // Tab may already exist
            }

            RibbonPanel qaPanel = application.GetRibbonPanels(tabName)
                .FirstOrDefault(p => p.Name == qaPanelName)
                ?? application.CreateRibbonPanel(tabName, qaPanelName);

            RibbonPanel setupPanel = application.GetRibbonPanels(tabName)
                .FirstOrDefault(p => p.Name == setupPanelName)
                ?? application.CreateRibbonPanel(tabName, setupPanelName);

            string assemblyPath = Assembly.GetExecutingAssembly().Location;

            PushButtonData auditBtnData = new PushButtonData(
                "AreaCalculationQA_OpenDashboard",
                "建照面積\n法規檢核",
                assemblyPath,
                "AreaCalculationQA.Commands.OpenAuditWindowCommand")
            {
                ToolTip = "開啟台灣建造執照面積／容積與免計上限唯讀檢核儀表板（免 AI／免 MCP／零模型修改）",
                LongDescription = "依據台灣《建築技術規則》§1、§161、§162 執行 AC-01 ~ AC-08 檢核：建蔽率、法定／獎勵容積率、§162 免計 15% 上限與管委會子上限、各層陽台免計上限與 2.0 m 突出深度、屋突 1/8、地下開挖率、幾何計算式與跨方案對帳，並可匯出含活公式的台灣建照 Excel 總表。",
                LargeImage = IconFactory.CreateAreaAuditIcon(32),
                Image = IconFactory.CreateAreaAuditIcon(16)
            };
            qaPanel.AddItem(auditBtnData);

            PushButtonData rulesBtnData = new PushButtonData(
                "AreaCalculationQA_OpenRules",
                "規則檔\n資料夾",
                assemblyPath,
                "AreaCalculationQA.Commands.OpenRulesFolderCommand")
            {
                ToolTip = "開啟建照面積 JSON 規則範本資料夾（全國標準版／台北市從嚴版／新專案範本）",
                LargeImage = IconFactory.CreateRulesFolderIcon(32),
                Image = IconFactory.CreateRulesFolderIcon(16)
            };
            qaPanel.AddItem(rulesBtnData);

            PushButtonData reportBtnData = new PushButtonData(
                "AreaCalculationQA_OpenReport",
                "開啟上次\nHTML報告",
                assemblyPath,
                "AreaCalculationQA.Commands.OpenLastReportCommand")
            {
                ToolTip = "以預設瀏覽器開啟本次工作階段最新匯出的建照面積離線互動式 HTML 儀表板",
                LargeImage = IconFactory.CreateReportIcon(32),
                Image = IconFactory.CreateReportIcon(16)
            };
            qaPanel.AddItem(reportBtnData);

            PushButtonData setupBtnData = new PushButtonData(
                "AreaCalculationQA_OpenSetupWizard",
                "底盤與圖面\n一鍵建置",
                assemblyPath,
                "AreaCalculationQA.Commands.OpenSetupWizardCommand")
            {
                ToolTip = "開啟建照面積標準底盤與執照圖面建置精靈（單一 Transaction 寫入：共用參數、AreaPlan、算式編號回寫、標籤自動放置、雙明細表、8類配色、圖例、總表與建照圖紙）",
                LongDescription = "先唯讀偵測模型現況，經二次確認後於單一 Revit Transaction 內完成 6 項共用參數綁定、批次建立缺漏面積平面視圖、自動寫入幾何建照計算式與算式編號、補齊區域標籤、建立算式與彙總雙明細表、8 類填滿配色方案、標準樣板、純圖例視圖、法規與計算式總表、各層 TextNote 及選用建照圖紙排版。",
                LargeImage = IconFactory.CreateSetupWizardIcon(32),
                Image = IconFactory.CreateSetupWizardIcon(16)
            };
            setupPanel.AddItem(setupBtnData);

            application.ControlledApplication.DocumentClosing += OnDocumentClosing;
            return Result.Succeeded;
        }

        private void OnDocumentClosing(object sender, DocumentClosingEventArgs e)
        {
            AreaAuditWindowManager.ClearOnDocumentClosing();
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            application.ControlledApplication.DocumentClosing -= OnDocumentClosing;
            AreaAuditWindowManager.Shutdown();
            return Result.Succeeded;
        }
    }
}
