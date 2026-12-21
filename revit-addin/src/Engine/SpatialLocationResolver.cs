using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using AreaCalculationQA.Models;

namespace AreaCalculationQA.Engine
{
    public sealed class SpatialLocationResolver
    {
        private sealed class CachedRoom
        {
            public Room Room;
            public long LevelId;
            public string LevelName;
            public double ElevationFt;
            public string Label;
            public XYZ Center;
        }

        private sealed class CachedArea
        {
            public Area Area;
            public long LevelId;
            public string LevelName;
            public string Label;
            public List<double[]> LoopFt;
        }

        private readonly Document _doc;
        private readonly List<Phase> _phases = new List<Phase>();
        private readonly List<CachedRoom> _rooms = new List<CachedRoom>();
        private readonly List<CachedArea> _areas = new List<CachedArea>();
        private readonly List<Level> _levels;
        private readonly Dictionary<long, string> _levelNames = new Dictionary<long, string>();
        private readonly Dictionary<long, string> _viewToSheet = new Dictionary<long, string>();

        public SpatialLocationResolver(Document doc)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
            if (doc.Phases != null)
            {
                foreach (Phase p in doc.Phases) _phases.Add(p);
                _phases.Reverse();
            }
            _levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToList();
            foreach (Level lv in _levels) _levelNames[lv.Id.GetIdVal()] = lv.Name ?? "";

            foreach (ViewSheet sh in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>())
            {
                string shText = $"圖紙 {sh.SheetNumber} {sh.Name}".Trim();
                foreach (ElementId vpId in sh.GetAllViewports())
                {
                    if (doc.GetElement(vpId) is Viewport vp)
                    {
                        long vid = vp.ViewId.GetIdVal();
                        if (vid > 0 && !_viewToSheet.ContainsKey(vid)) _viewToSheet[vid] = shText;
                    }
                }
            }

            foreach (Room r in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().OfType<Room>())
            {
                if (r.Location == null || r.Area <= 1e-4) continue;
                long lid = r.LevelId.GetIdVal();
                Level lv = r.Level;
                string lvName = lv != null ? (lv.Name ?? "") : GetLevelName(lid);
                XYZ pt = (r.Location as LocationPoint)?.Point ?? GetCenter(r);
                _rooms.Add(new CachedRoom
                {
                    Room = r,
                    LevelId = lid,
                    LevelName = lvName,
                    ElevationFt = lv != null ? lv.Elevation : (pt != null ? pt.Z : 0),
                    Label = PrefixLevel(lvName, CleanRoomName(r)),
                    Center = pt
                });
            }

            var bOpts = new SpatialElementBoundaryOptions();
            foreach (Area a in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Areas).WhereElementIsNotElementType().OfType<Area>())
            {
                if (a.Location == null || a.Area <= 1e-4) continue;
                long lid = a.LevelId.GetIdVal();
                string lvName = GetLevelName(lid);
                List<double[]> loop = null;
                try
                {
                    IList<IList<BoundarySegment>> segs = a.GetBoundarySegments(bOpts);
                    if (segs != null && segs.Count > 0 && segs[0].Count >= 3)
                    {
                        loop = segs[0].Select(s => { XYZ ep = s.GetCurve()?.GetEndPoint(0); return ep == null ? null : new[] { ep.X, ep.Y }; }).Where(x => x != null).ToList();
                    }
                }
                catch { }
                _areas.Add(new CachedArea { Area = a, LevelId = lid, LevelName = lvName, Label = PrefixLevel(lvName, CleanAreaName(a)), LoopFt = loop });
            }
        }

        public string ResolveElementName(Element el)
        {
            if (el == null) return "";
            if (el is Room r) return $"房間「{CleanRoomName(r)}」";
            if (el is Area a)
            {
                string sc = a.AreaScheme?.Name ?? "";
                string nm = CleanAreaName(a);
                return string.IsNullOrWhiteSpace(sc) ? $"面積「{nm}」" : $"面積「{nm}」({sc})";
            }
            if (el is ViewSheet vs) return $"圖紙 {vs.SheetNumber} {vs.Name}".Trim();
            if (el is View v) return $"視圖「{v.Name}」";
            string cat = el.Category?.Name ?? el.GetType().Name;
            string mark = el.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
            if (el is FamilyInstance fi)
            {
                string fam = fi.Symbol?.FamilyName ?? "";
                string typ = fi.Symbol?.Name ?? fi.Name ?? "";
                string ft = string.IsNullOrWhiteSpace(fam) ? typ : $"{fam} : {typ}";
                return string.IsNullOrWhiteSpace(mark) ? $"{cat} ({ft})" : $"{cat} {mark} ({ft})";
            }
            string typeName = _doc.GetElement(el.GetTypeId())?.Name ?? el.Name ?? "";
            if (!string.IsNullOrWhiteSpace(mark)) return $"{cat} {mark} ({typeName})";
            return !string.IsNullOrWhiteSpace(typeName) ? $"{cat} ({typeName})" : cat;
        }

        public string ResolveSpaceLocation(Element el, string fallbackBldg = "", string fallbackLevel = "")
        {
            string bldgLv = FormatBldgLevel(fallbackBldg, fallbackLevel);
            if (el == null) return !string.IsNullOrWhiteSpace(bldgLv) ? bldgLv : "全棟 / 專案模型";
            if (el is Room r) return PrefixLevel(r.Level?.Name ?? GetLevelName(r.LevelId.GetIdVal()), CleanRoomName(r));
            if (el is Area a)
            {
                long lid = a.LevelId.GetIdVal();
                string lvName = GetLevelName(lid);
                string areaLabel = PrefixLevel(string.IsNullOrWhiteSpace(lvName) ? fallbackLevel : lvName, CleanAreaName(a));
                if (!string.IsNullOrWhiteSpace(fallbackBldg) && fallbackBldg != "-" && areaLabel.IndexOf(fallbackBldg, StringComparison.OrdinalIgnoreCase) < 0)
                    areaLabel = $"{fallbackBldg} {areaLabel}";

                // Check overlapping rooms inside this Area
                List<string> innerRooms = FindRoomsInsideArea(a, lid);
                if (innerRooms.Count > 0)
                {
                    return $"{areaLabel}（含：{JoinLimited(innerRooms)}）";
                }
                return areaLabel;
            }
            if (el is ViewSheet vs) return $"圖紙 {vs.SheetNumber} {vs.Name}".Trim();
            if (el is View v)
            {
                string sh = _viewToSheet.TryGetValue(v.Id.GetIdVal(), out string sn) ? $" / {sn}" : "";
                string lv = v.GenLevel != null ? $"{v.GenLevel.Name} " : "";
                return $"{lv}（視圖：{v.Name}{sh}）".Trim();
            }
            if (el is FamilyInstance fi)
            {
                string lv = GetLevelName(fi.LevelId.GetIdVal());
                foreach (Phase ph in _phases)
                {
                    try
                    {
                        Room fr = fi.get_FromRoom(ph);
                        Room tr = fi.get_ToRoom(ph);
                        if (fr != null && tr != null && fr.Id != tr.Id) return PrefixLevel(lv, $"{CleanRoomName(fr)} ↔ {CleanRoomName(tr)}");
                        if (fr != null) return PrefixLevel(lv, CleanRoomName(fr));
                        if (tr != null) return PrefixLevel(lv, CleanRoomName(tr));
                        Room rm = fi.get_Room(ph);
                        if (rm != null) return PrefixLevel(lv, CleanRoomName(rm));
                    }
                    catch { }
                }
            }
            if (el.OwnerViewId != null && el.OwnerViewId != ElementId.InvalidElementId && _doc.GetElement(el.OwnerViewId) is View ov)
            {
                string sh = _viewToSheet.TryGetValue(ov.Id.GetIdVal(), out string sn) ? $" / {sn}" : "";
                string lv = ov.GenLevel != null ? $"{ov.GenLevel.Name} " : "";
                return $"{lv}（視圖：{ov.Name}{sh}）".Trim();
            }
            return !string.IsNullOrWhiteSpace(bldgLv) ? bldgLv : "全棟 / 專案模型";
        }

        public void EnrichResult(PermitAuditResult result)
        {
            if (result?.Issues == null) return;
            foreach (PermitIssueItem iss in result.Issues)
            {
                var spaces = new List<string>();
                var names = new List<string>();
                if (iss.ElementIds != null)
                {
                    foreach (long id in iss.ElementIds.Take(6))
                    {
                        Element el = _doc.GetElement(RevitCompat.ToElementId(id));
                        if (el == null) continue;
                        string sp = ResolveSpaceLocation(el, iss.Building, iss.Level);
                        string nm = ResolveElementName(el);
                        if (!string.IsNullOrWhiteSpace(sp) && !spaces.Contains(sp)) spaces.Add(sp);
                        if (!string.IsNullOrWhiteSpace(nm) && !names.Contains(nm)) names.Add(nm);
                    }
                }
                if (iss.ViewId > 0 && _doc.GetElement(RevitCompat.ToElementId(iss.ViewId)) is View v)
                {
                    string vsp = ResolveSpaceLocation(v, iss.Building, iss.Level);
                    string vnm = ResolveElementName(v);
                    if (spaces.Count == 0 && !string.IsNullOrWhiteSpace(vsp)) spaces.Add(vsp);
                    if (names.Count == 0 && !string.IsNullOrWhiteSpace(vnm)) names.Add(vnm);
                }

                if (spaces.Count > 0) iss.SpaceLocation = JoinLimited(spaces);
                else if (string.IsNullOrWhiteSpace(iss.SpaceLocation))
                {
                    string bl = FormatBldgLevel(iss.Building, iss.Level);
                    iss.SpaceLocation = !string.IsNullOrWhiteSpace(bl) ? bl : "全棟 / 專案模型";
                }

                if (names.Count > 0) iss.ElementName = JoinLimited(names);
                else if (string.IsNullOrWhiteSpace(iss.ElementName))
                    iss.ElementName = !string.IsNullOrWhiteSpace(iss.TargetName) ? iss.TargetName : "專案模型";
            }
        }

        private List<string> FindRoomsInsideArea(Area a, long lid)
        {
            var matched = new List<string>();
            CachedArea ca = _areas.FirstOrDefault(x => x.Area.Id == a.Id);
            if (ca?.LoopFt == null || ca.LoopFt.Count < 3) return matched;
            foreach (CachedRoom cr in _rooms)
            {
                if (lid > 0 && cr.LevelId != lid) continue;
                if (cr.Center != null && PointInPoly(cr.Center.X, cr.Center.Y, ca.LoopFt))
                {
                    string rn = CleanRoomName(cr.Room);
                    if (!string.IsNullOrWhiteSpace(rn) && !matched.Contains(rn)) matched.Add(rn);
                    if (matched.Count >= 4) break;
                }
            }
            return matched;
        }

        private string GetLevelName(long lid) => lid > 0 && _levelNames.TryGetValue(lid, out string n) ? n : "";
        private static XYZ GetCenter(Element el)
        {
            if (el.Location is LocationPoint lp) return lp.Point;
            if (el.Location is LocationCurve lc && lc.Curve != null) return lc.Curve.Evaluate(0.5, true);
            try { BoundingBoxXYZ bb = el.get_BoundingBox(null); if (bb != null) return (bb.Min + bb.Max) * 0.5; } catch { }
            return null;
        }
        private static string CleanRoomName(Room r)
        {
            string nm = r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? r.Name ?? "";
            string num = r.Number ?? "";
            return string.IsNullOrWhiteSpace(num) ? nm.Trim() : $"{nm.Trim()} ({num.Trim()})";
        }
        private static string CleanAreaName(Area a) => (a.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? a.Name ?? "").Trim();
        private static string PrefixLevel(string lv, string nm)
        {
            if (string.IsNullOrWhiteSpace(lv)) return nm;
            if (string.IsNullOrWhiteSpace(nm)) return lv;
            return nm.IndexOf(lv, StringComparison.OrdinalIgnoreCase) >= 0 ? nm : $"{lv} {nm}";
        }
        private static string FormatBldgLevel(string bldg, string lvl)
        {
            string b = (bldg ?? "").Trim();
            string l = (lvl ?? "").Trim();
            if (b == "-") b = "";
            if (l == "-") l = "";
            return $"{b} {l}".Trim();
        }
        private static string JoinLimited(List<string> list) => list.Count <= 3 ? string.Join("、", list) : $"{string.Join("、", list.Take(3))} 等 {list.Count} 處";
        private static bool PointInPoly(double x, double y, List<double[]> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                double xi = poly[i][0], yi = poly[i][1], xj = poly[j][0], yj = poly[j][1];
                if (((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / ((yj - yi) == 0 ? 1e-9 : (yj - yi)) + xi)) inside = !inside;
            }
            return inside;
        }
    }
}
