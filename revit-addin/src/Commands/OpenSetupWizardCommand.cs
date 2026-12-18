using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using AreaCalculationQA.Engine;
using AreaCalculationQA.Models;
using AreaCalculationQA.UI;

namespace AreaCalculationQA.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class OpenSetupWizardCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uiDoc = commandData?.Application?.ActiveUIDocument;
            Document doc = uiDoc?.Document;

            if (doc == null)
            {
                TaskDialog.Show("AreaCalculationQA", "請先開啟一份 Revit 專案模型後，再執行執照面積底盤與圖面建置精靈。");
                return Result.Succeeded;
            }

            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show("AreaCalculationQA", "建照面積底盤與圖面建置僅適用專案檔 (.rvt)，不適用於族群文件 (.rfa)。");
                return Result.Succeeded;
            }

            AreaCalculationRules rules = new AreaCalculationRules();
            string rulesDir = AreaAuditWindow.GetRulesDirectory();
            if (Directory.Exists(rulesDir))
            {
                string defaultRule = Directory.GetFiles(rulesDir, "*.json")
                    .FirstOrDefault(f => f.IndexOf("national-standard", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? Directory.GetFiles(rulesDir, "*.json").FirstOrDefault();
                if (!string.IsNullOrEmpty(defaultRule))
                {
                    try { rules = AreaCalculationRules.LoadFromFile(defaultRule); }
                    catch { }
                }
            }

            string sharedParamsPath = AreaAuditWindow.GetSharedParamsFilePath();
            AreaSetupPreflightState preflight = AreaCalculationSetupEngine.InspectPreflight(doc, rules, sharedParamsPath);

            AreaSetupWizardWindow dlg = new AreaSetupWizardWindow(
                preflight,
                opts => AreaCalculationSetupEngine.ExecuteSetup(doc, rules, opts),
                schemeId => AreaCalculationSetupEngine.InspectPreflight(doc, rules, sharedParamsPath, schemeId));

            IntPtr revitHwnd = Process.GetCurrentProcess().MainWindowHandle;
            if (revitHwnd != IntPtr.Zero)
            {
                new WindowInteropHelper(dlg).Owner = revitHwnd;
            }

            dlg.ShowDialog();
            return Result.Succeeded;
        }
    }
}
