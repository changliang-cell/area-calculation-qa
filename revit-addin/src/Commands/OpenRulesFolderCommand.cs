using System;
using System.Diagnostics;
using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using AreaCalculationQA.UI;

namespace AreaCalculationQA.Commands
{
    [Transaction(TransactionMode.ReadOnly)]
    public class OpenRulesFolderCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            string rulesDir = AreaAuditWindow.GetRulesDirectory();
            if (!Directory.Exists(rulesDir))
            {
                TaskDialog.Show("AreaCalculationQA", "找不到規則資料夾：" + rulesDir);
                return Result.Succeeded;
            }

            try
            {
                Process.Start(new ProcessStartInfo(rulesDir) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                TaskDialog.Show("AreaCalculationQA", "無法開啟資料夾：" + ex.Message);
            }
            return Result.Succeeded;
        }
    }
}
