using System;
using System.Diagnostics;
using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AreaCalculationQA.Commands
{
    [Transaction(TransactionMode.ReadOnly)]
    public class OpenLastReportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            string path = App.LastExportedHtmlPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                TaskDialog.Show("AreaCalculationQA", "本次 Revit 工作階段尚未匯出 HTML 儀表板報告。\n請先於「建照面積 法規檢核」儀表板中點選「匯出 HTML」。");
                return Result.Succeeded;
            }

            try
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                TaskDialog.Show("AreaCalculationQA", "無法開啟報告：" + ex.Message);
            }
            return Result.Succeeded;
        }
    }
}
