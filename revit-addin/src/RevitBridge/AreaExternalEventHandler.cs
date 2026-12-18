using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using AreaCalculationQA.Engine;
using AreaCalculationQA.Models;

namespace AreaCalculationQA.RevitBridge
{
    public enum AreaActionKind
    {
        InspectSchemes,
        RunAudit,
        SelectAndZoom
    }

    public class AreaPendingRequest
    {
        public AreaActionKind Kind { get; set; }
        public AreaAuditRunOptions RunOptions { get; set; }
        public string RulesFilePath { get; set; } = "";
        public long ViewId { get; set; }
        public List<long> ElementIds { get; set; } = new List<long>();
        public Action<AreaSchemeDiscoveryResult, string> OnSchemesDone { get; set; }
        public Action<PermitAuditResult, string> OnAuditDone { get; set; }
        public Action<string> OnStatus { get; set; }
        public Dispatcher UiDispatcher { get; set; }
    }

    public class AreaExternalEventHandler : IExternalEventHandler
    {
        private readonly object _gate = new object();
        private AreaPendingRequest _pending;
        private ExternalEvent _externalEvent;

        public void AttachEvent(ExternalEvent externalEvent)
        {
            _externalEvent = externalEvent;
        }

        public void Enqueue(AreaPendingRequest req)
        {
            if (req == null || _externalEvent == null) return;
            lock (_gate)
            {
                _pending = req;
            }
            _externalEvent.Raise();
        }

        public void Execute(UIApplication app)
        {
            AreaPendingRequest req;
            lock (_gate)
            {
                req = _pending;
                _pending = null;
            }
            if (req == null) return;

            UIDocument uiDoc = app != null ? app.ActiveUIDocument : null;
            Document doc = uiDoc != null ? uiDoc.Document : null;

            if (doc == null)
            {
                const string noDoc = "目前沒有開啟中的 Revit 模型文件。";
                PostStatus(req, noDoc);
                if (req.Kind == AreaActionKind.InspectSchemes && req.OnSchemesDone != null && req.UiDispatcher != null)
                {
                    req.UiDispatcher.BeginInvoke(new Action(() => req.OnSchemesDone(null, noDoc)));
                }
                else if (req.Kind == AreaActionKind.RunAudit && req.OnAuditDone != null && req.UiDispatcher != null)
                {
                    req.UiDispatcher.BeginInvoke(new Action(() => req.OnAuditDone(null, noDoc)));
                }
                return;
            }

            try
            {
                switch (req.Kind)
                {
                    case AreaActionKind.InspectSchemes:
                    {
                        AreaCalculationRules r = !string.IsNullOrEmpty(req.RulesFilePath)
                            ? AreaCalculationRules.LoadFromFile(req.RulesFilePath)
                            : new AreaCalculationRules();
                        AreaSchemeDiscoveryResult sd = AreaCalculationAuditEngine.InspectAvailableAreaSchemes(doc, r);
                        if (req.OnSchemesDone != null && req.UiDispatcher != null)
                        {
                            req.UiDispatcher.BeginInvoke(new Action(() => req.OnSchemesDone(sd, null)));
                        }
                        break;
                    }
                    case AreaActionKind.RunAudit:
                    {
                        AreaCalculationRules r = !string.IsNullOrEmpty(req.RunOptions?.RulesFilePath)
                            ? AreaCalculationRules.LoadFromFile(req.RunOptions.RulesFilePath)
                            : new AreaCalculationRules();
                        PermitAuditResult res = AreaCalculationAuditEngine.Run(doc, r, req.RunOptions);
                        if (req.OnAuditDone != null && req.UiDispatcher != null)
                        {
                            req.UiDispatcher.BeginInvoke(new Action(() => req.OnAuditDone(res, null)));
                        }
                        break;
                    }
                    case AreaActionKind.SelectAndZoom:
                    {
                        ExecuteSelectAndZoom(uiDoc, doc, req);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                PostStatus(req, "執行失敗：" + ex.Message);
                if (req.Kind == AreaActionKind.InspectSchemes && req.OnSchemesDone != null && req.UiDispatcher != null)
                {
                    req.UiDispatcher.BeginInvoke(new Action(() => req.OnSchemesDone(null, ex.Message)));
                }
                else if (req.Kind == AreaActionKind.RunAudit && req.OnAuditDone != null && req.UiDispatcher != null)
                {
                    req.UiDispatcher.BeginInvoke(new Action(() => req.OnAuditDone(null, ex.Message)));
                }
            }
        }

        private static void ExecuteSelectAndZoom(UIDocument uiDoc, Document doc, AreaPendingRequest req)
        {
            if (req.ViewId > 0)
            {
                View targetView = doc.GetElement(RevitCompat.ToElementId(req.ViewId)) as View;
                if (targetView != null && !targetView.IsTemplate)
                {
                    try { uiDoc.ActiveView = targetView; }
                    catch { }
                }
            }

            List<ElementId> validIds = new List<ElementId>();
            if (req.ElementIds != null)
            {
                foreach (long idVal in req.ElementIds.Distinct())
                {
                    if (idVal <= 0) continue;
                    Element el = doc.GetElement(RevitCompat.ToElementId(idVal));
                    if (el != null) validIds.Add(el.Id);
                }
            }

            if (validIds.Count > 0)
            {
                uiDoc.Selection.SetElementIds(validIds);
                try { uiDoc.ShowElements(validIds); }
                catch { }
                PostStatus(req, "已於 Revit 選取並定位 " + validIds.Count + " 個建照面積元素（ID：" + string.Join(", ", validIds.Take(5).Select(x => x.GetIdVal())) + "）。");
            }
            else if (req.ViewId > 0)
            {
                PostStatus(req, "已切換至目標面積視圖（ID：" + req.ViewId + "）。");
            }
            else
            {
                PostStatus(req, "此檢核項目為全案指標，未綁定單一元素。");
            }
        }

        private static void PostStatus(AreaPendingRequest req, string msg)
        {
            if (req.OnStatus != null && req.UiDispatcher != null)
            {
                req.UiDispatcher.BeginInvoke(new Action(() => req.OnStatus(msg)));
            }
        }

        public string GetName()
        {
            return "AreaCalculationQA_ExternalEventHandler";
        }
    }
}
