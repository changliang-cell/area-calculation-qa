using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using AreaCalculationQA.Models;

namespace AreaCalculationQA.Engine
{
    public static class AreaCalculationAuditEngine
    {
        internal static bool MatchesAnyPattern(string name, IEnumerable<string> patterns)
        {
            if (string.IsNullOrWhiteSpace(name) || patterns == null) return false;
            foreach (string pat in patterns)
            {
                if (string.IsNullOrWhiteSpace(pat)) continue;
                try
                {
                    Regex rx = AreaCalculationRules.ToRegex(pat);
                    if (rx != null && rx.IsMatch(name)) return true;
                }
                catch
                {
                    if (name.IndexOf(pat, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            return false;
        }

        internal static string ReadCleanAreaName(Area a)
        {
            if (a == null) return "";
            string nm = a.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString()?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(nm))
            {
                nm = (a.Name ?? "").Trim();
            }
            string num = (a.Number ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(num) && nm.EndsWith(" " + num, StringComparison.OrdinalIgnoreCase))
            {
                string trimmed = nm.Substring(0, nm.Length - num.Length - 1).Trim();
                if (!string.IsNullOrWhiteSpace(trimmed)) nm = trimmed;
            }
            string[] parts = nm.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && string.Equals(parts[0], parts[1], StringComparison.OrdinalIgnoreCase))
            {
                nm = parts[0];
            }
            return string.IsNullOrWhiteSpace(nm) ? num : nm;
        }

        internal static string ReadFirstParamString(Element el, IEnumerable<string> candidateNames)
        {
            if (el == null || candidateNames == null) return "";
            foreach (string paramName in candidateNames)
            {
                if (string.IsNullOrWhiteSpace(paramName)) continue;
                Parameter p = el.LookupParameter(paramName);
                if (p != null)
                {
                    string v = p.AsString();
                    if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                    v = p.AsValueString();
                    if (!string.IsNullOrWhiteSpace(v)) return v.Trim();
                }
            }
            return "";
        }

        internal static bool IsParamBoundToAreas(Document doc, string paramName, Category areasCategory)
        {
            if (doc == null || areasCategory == null || string.IsNullOrWhiteSpace(paramName)) return false;
            BindingMap map = doc.ParameterBindings;
            DefinitionBindingMapIterator it = map.ForwardIterator();
            it.Reset();
            while (it.MoveNext())
            {
                Definition def = it.Key;
                if (def == null || !string.Equals(def.Name, paramName, StringComparison.OrdinalIgnoreCase)) continue;
                ElementBinding eb = it.Current as ElementBinding;
                if (eb != null && eb.Categories != null && eb.Categories.Contains(areasCategory))
                {
                    return true;
                }
            }
            return false;
        }

        internal static List<PermitAreaBoundaryLoop> ExtractBoundaryLoops(Area area, SpatialElementBoundaryOptions boundaryOpts)
        {
            List<PermitAreaBoundaryLoop> loops = new List<PermitAreaBoundaryLoop>();
            if (area == null || area.Location == null || area.Area <= 0.0) return loops;

            try
            {
                IList<IList<BoundarySegment>> segLoops = area.GetBoundarySegments(boundaryOpts);
                if (segLoops == null) return loops;

                foreach (IList<BoundarySegment> segLoop in segLoops)
                {
                    if (segLoop == null || segLoop.Count == 0) continue;
                    PermitAreaBoundaryLoop snapLoop = new PermitAreaBoundaryLoop();
                    foreach (BoundarySegment seg in segLoop)
                    {
                        Curve cv = seg.GetCurve();
                        if (cv == null) continue;
                        if (!(cv is Line)) snapLoop.HasNonLinearEdge = true;
                        XYZ p0 = cv.GetEndPoint(0);
                        snapLoop.PointsMm.Add(new[]
                        {
                            Math.Round(RevitCompat.FeetToMm(p0.X), 3),
                            Math.Round(RevitCompat.FeetToMm(p0.Y), 3)
                        });
                    }
                    if (snapLoop.PointsMm.Count >= 3)
                    {
                        loops.Add(snapLoop);
                    }
                }
            }
            catch
            {
                // Keep snapshot safe if Revit fails to tessellate a boundary
            }

            return loops;
        }

        private static double? TryDetectSiteAreaSqm(Document doc)
        {
            if (doc == null) return null;
            try
            {
                ProjectInfo pi = doc.ProjectInformation;
                if (pi != null)
                {
                    foreach (string name in new[] { "基地面積", "基地面積(㎡)", "基地面積(m²)", "Site Area", "SiteArea" })
                    {
                        Parameter p = pi.LookupParameter(name);
                        if (p == null) continue;
                        if (p.StorageType == StorageType.Double && p.AsDouble() > 1.0)
                        {
                            double sqm = RevitCompat.SqFtToSqm(p.AsDouble());
                            if (sqm > 1.0) return Math.Round(sqm, 2);
                        }
                        else if (p.StorageType == StorageType.String)
                        {
                            string s = (p.AsString() ?? "").Replace(",", "").Trim();
                            Match m = Regex.Match(s, @"(\d+(?:\.\d+)?)");
                            if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double v) && v > 1.0)
                            {
                                return Math.Round(v, 2);
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                List<PropertyLine> pls = new FilteredElementCollector(doc)
                    .OfClass(typeof(PropertyLine))
                    .Cast<PropertyLine>()
                    .ToList();
                if (pls.Count == 0) return null;

                double maxSqm = 0.0;
                Options gOpt = new Options { DetailLevel = ViewDetailLevel.Medium };
                foreach (PropertyLine pl in pls)
                {
                    double loopAreaSqm = 0.0;
                    // First try built-in HOST_AREA_COMPUTED or Area parameter if present
                    Parameter ap = pl.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED) ?? pl.LookupParameter("Area") ?? pl.LookupParameter("面積");
                    if (ap != null && ap.StorageType == StorageType.Double && ap.AsDouble() > 1.0)
                    {
                        loopAreaSqm = RevitCompat.SqFtToSqm(ap.AsDouble());
                    }
                    else
                    {
                        GeometryElement ge = pl.get_Geometry(gOpt);
                        if (ge != null)
                        {
                            List<Tuple<XYZ, XYZ>> segs = new List<Tuple<XYZ, XYZ>>();
                            foreach (GeometryObject go in ge)
                            {
                                if (go is Curve c)
                                {
                                    IList<XYZ> pts = c.Tessellate();
                                    for (int i = 0; i + 1 < pts.Count; i++)
                                        if (pts[i].DistanceTo(pts[i + 1]) > 1e-4) segs.Add(Tuple.Create(pts[i], pts[i + 1]));
                                }
                                else if (go is PolyLine poly)
                                {
                                    IList<XYZ> pts = poly.GetCoordinates();
                                    for (int i = 0; i + 1 < pts.Count; i++)
                                        if (pts[i].DistanceTo(pts[i + 1]) > 1e-4) segs.Add(Tuple.Create(pts[i], pts[i + 1]));
                                }
                            }
                            if (segs.Count >= 3)
                            {
                                // Chain segments into an ordered 2D polygon and compute Shoelace area
                                List<XYZ> chain = new List<XYZ> { segs[0].Item1, segs[0].Item2 };
                                bool[] used = new bool[segs.Count];
                                used[0] = true;
                                for (int step = 1; step < segs.Count; step++)
                                {
                                    XYZ tail = chain[chain.Count - 1];
                                    int bestIdx = -1;
                                    bool flip = false;
                                    double bestDist = 0.5;
                                    for (int j = 0; j < segs.Count; j++)
                                    {
                                        if (used[j]) continue;
                                        double d1 = Math.Sqrt(Math.Pow(tail.X - segs[j].Item1.X, 2) + Math.Pow(tail.Y - segs[j].Item1.Y, 2));
                                        if (d1 < bestDist) { bestDist = d1; bestIdx = j; flip = false; }
                                        double d2 = Math.Sqrt(Math.Pow(tail.X - segs[j].Item2.X, 2) + Math.Pow(tail.Y - segs[j].Item2.Y, 2));
                                        if (d2 < bestDist) { bestDist = d2; bestIdx = j; flip = true; }
                                    }
                                    if (bestIdx < 0) break;
                                    used[bestIdx] = true;
                                    chain.Add(flip ? segs[bestIdx].Item1 : segs[bestIdx].Item2);
                                }
                                double closeDist = Math.Sqrt(Math.Pow(chain[0].X - chain[chain.Count - 1].X, 2) + Math.Pow(chain[0].Y - chain[chain.Count - 1].Y, 2));
                                if (chain.Count >= 4 && closeDist < 1.0)
                                {
                                    double sum = 0.0;
                                    for (int i = 0; i < chain.Count - 1; i++)
                                        sum += chain[i].X * chain[i + 1].Y - chain[i + 1].X * chain[i].Y;
                                    loopAreaSqm = RevitCompat.SqFtToSqm(Math.Abs(sum) * 0.5);
                                }
                            }
                        }
                    }
                    if (loopAreaSqm > maxSqm) maxSqm = loopAreaSqm;
                }
                return maxSqm > 1.0 ? Math.Round(maxSqm, 2) : (double?)null;
            }
            catch { return null; }
        }

        public static AreaSchemeDiscoveryResult InspectAvailableAreaSchemes(Document doc, AreaCalculationRules rules)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) rules = new AreaCalculationRules();

            List<AreaScheme> schemes = new FilteredElementCollector(doc)
                .OfClass(typeof(AreaScheme))
                .Cast<AreaScheme>()
                .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<Area> allAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .ToList();

            Dictionary<long, int> countByScheme = new Dictionary<long, int>();
            foreach (Area a in allAreas)
            {
                long sid = a.AreaScheme != null ? a.AreaScheme.Id.GetIdVal() : -1;
                countByScheme[sid] = (countByScheme.TryGetValue(sid, out int c) ? c : 0) + 1;
            }

            AreaSchemeDiscoveryResult res = new AreaSchemeDiscoveryResult
            {
                DocumentTitle = doc.Title ?? "RevitProject"
            };

            AreaSchemePatternsConfig sp = rules.SchemePatterns ?? new AreaSchemePatternsConfig();
            long sugFar = -1;
            long sugCov = -1;
            long sugExc = -1;
            long sugRef = -1;

            foreach (AreaScheme sc in schemes)
            {
                long idVal = sc.Id.GetIdVal();
                int cnt = countByScheme.TryGetValue(idVal, out int c) ? c : 0;
                res.Schemes.Add(new AreaSchemeOption
                {
                    Id = idVal,
                    Name = sc.Name ?? "",
                    AreaCount = cnt,
                    IsGrossBuildingArea = sc.IsGrossBuildingArea
                });

                if (sugFar < 0 && MatchesAnyPattern(sc.Name, sp.FarAreaSchemePatterns))
                {
                    sugFar = idVal;
                }
                else if (sugCov < 0 && MatchesAnyPattern(sc.Name, sp.BuildingCoverageSchemePatterns))
                {
                    sugCov = idVal;
                }
                else if (sugExc < 0 && MatchesAnyPattern(sc.Name, sp.ExcavationSchemePatterns))
                {
                    sugExc = idVal;
                }
                else if (sugRef < 0 && MatchesAnyPattern(sc.Name, sp.ReferenceSchemePatterns))
                {
                    sugRef = idVal;
                }
            }

            if (sugFar < 0 && schemes.Count > 0)
            {
                AreaScheme gross = schemes.FirstOrDefault(s => s.IsGrossBuildingArea);
                sugFar = gross != null ? gross.Id.GetIdVal() : schemes[0].Id.GetIdVal();
            }

            if (sugRef < 0)
            {
                AreaScheme alt = schemes.FirstOrDefault(s => s.Id.GetIdVal() != sugFar && MatchesAnyPattern(s.Name, sp.ReferenceSchemePatterns))
                                 ?? schemes.FirstOrDefault(s => s.Id.GetIdVal() != sugFar && s.IsGrossBuildingArea);
                if (alt != null) sugRef = alt.Id.GetIdVal();
            }

            res.SuggestedFarSchemeId = sugFar;
            res.SuggestedCoverageSchemeId = sugCov;
            res.SuggestedExcavationSchemeId = sugExc;
            res.SuggestedReferenceSchemeId = sugRef;
            res.DetectedSiteAreaSqm = TryDetectSiteAreaSqm(doc);

            Category areasCat = Category.GetCategory(doc, BuiltInCategory.OST_Areas);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("模型：" + doc.Title);
            sb.AppendLine("面積方案：" + (schemes.Count == 0 ? "無" : string.Join(", ", schemes.Select(s => s.Name))));
            if (areasCat != null)
            {
                foreach (string pname in new[] { "執照面積分類", "容積計入狀態", "免計法條代碼", "建照面積棟別", "建照計算式", "面積算式編號" })
                {
                    sb.AppendLine(pname + "：" + (IsParamBoundToAreas(doc, pname, areasCat) ? "已綁定" : "未綁定"));
                }
            }
            res.ParameterSummary = sb.ToString();
            return res;
        }

        public static PermitAuditResult Run(Document doc, AreaCalculationRules rules, AreaAuditRunOptions options)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (options == null) options = new AreaAuditRunOptions();

            Stopwatch sw = Stopwatch.StartNew();

            List<AreaScheme> schemes = new FilteredElementCollector(doc)
                .OfClass(typeof(AreaScheme))
                .Cast<AreaScheme>()
                .ToList();

            AreaSchemePatternsConfig sp = rules.SchemePatterns ?? new AreaSchemePatternsConfig();

            AreaScheme farScheme = options.SelectedFarSchemeId > 0
                ? schemes.FirstOrDefault(s => s.Id.GetIdVal() == options.SelectedFarSchemeId)
                : schemes.FirstOrDefault(s => MatchesAnyPattern(s.Name, sp.FarAreaSchemePatterns))
                  ?? schemes.FirstOrDefault(s => s.IsGrossBuildingArea);

            AreaScheme covScheme = options.SelectedCoverageSchemeId > 0
                ? schemes.FirstOrDefault(s => s.Id.GetIdVal() == options.SelectedCoverageSchemeId)
                : schemes.FirstOrDefault(s => (farScheme == null || s.Id != farScheme.Id) && MatchesAnyPattern(s.Name, sp.BuildingCoverageSchemePatterns));

            AreaScheme excScheme = options.SelectedExcavationSchemeId > 0
                ? schemes.FirstOrDefault(s => s.Id.GetIdVal() == options.SelectedExcavationSchemeId)
                : schemes.FirstOrDefault(s => (farScheme == null || s.Id != farScheme.Id) && MatchesAnyPattern(s.Name, sp.ExcavationSchemePatterns));

            AreaScheme refScheme = null;
            if (options.CheckReconciliation)
            {
                refScheme = options.SelectedReferenceSchemeId > 0
                    ? schemes.FirstOrDefault(s => s.Id.GetIdVal() == options.SelectedReferenceSchemeId)
                    : schemes.FirstOrDefault(s => (farScheme == null || s.Id != farScheme.Id) && MatchesAnyPattern(s.Name, sp.ReferenceSchemePatterns))
                      ?? schemes.FirstOrDefault(s => (farScheme == null || s.Id != farScheme.Id) && s.IsGrossBuildingArea);
            }

            PermitModelSnapshot snap = new PermitModelSnapshot
            {
                DocumentTitle = doc.Title ?? "RevitProject",
                FarSchemeFound = farScheme != null,
                FarSchemeName = farScheme != null ? farScheme.Name : "",
                CoverageSchemeFound = covScheme != null,
                CoverageSchemeName = covScheme != null ? covScheme.Name : "",
                ExcavationSchemeFound = excScheme != null,
                ExcavationSchemeName = excScheme != null ? excScheme.Name : "",
                ReferenceSchemeFound = refScheme != null,
                ReferenceSchemeName = refScheme != null ? refScheme.Name : "",
                DetectedSiteAreaSqm = TryDetectSiteAreaSqm(doc),
                RunDrawingCheck = options.CheckDrawingStandards,
                RunReconciliationCheck = options.CheckReconciliation
            };

            Category areasCat = Category.GetCategory(doc, BuiltInCategory.OST_Areas);
            if (areasCat != null)
            {
                foreach (string reqParam in new[] { "執照面積分類", "容積計入狀態", "免計法條代碼", "建照面積棟別", "建照計算式", "面積算式編號" })
                {
                    if (!IsParamBoundToAreas(doc, reqParam, areasCat))
                    {
                        snap.MissingSharedParams.Add(reqParam);
                    }
                }
            }

            List<Level> modelLevels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();
            foreach (Level lv in modelLevels)
            {
                snap.ModelLevels.Add(new PermitLevelSnapshot
                {
                    LevelId = lv.Id.GetIdVal(),
                    Name = lv.Name ?? "",
                    ElevationM = Math.Round(RevitCompat.FeetToMm(lv.Elevation) / 1000.0, 2)
                });
            }

            List<ViewPlan> allAreaPlans = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(v => !v.IsTemplate && v.ViewType == ViewType.AreaPlan)
                .ToList();

            Dictionary<string, long> viewIdByLevel = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            List<ViewPlan> farViews = new List<ViewPlan>();
            if (farScheme != null)
            {
                foreach (ViewPlan vp in allAreaPlans)
                {
                    if (vp.AreaScheme != null && vp.AreaScheme.Id == farScheme.Id)
                    {
                        farViews.Add(vp);
                        string lvName = vp.GenLevel != null ? vp.GenLevel.Name : "";
                        if (!string.IsNullOrEmpty(lvName) && !viewIdByLevel.ContainsKey(lvName))
                        {
                            viewIdByLevel[lvName] = vp.Id.GetIdVal();
                        }
                    }
                }
            }

            List<Area> allAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .ToList();

            AreaParameterAliases aliases = rules.ParameterAliases ?? new AreaParameterAliases();
            SpatialElementBoundaryOptions boundaryOpts = new SpatialElementBoundaryOptions
            {
                SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Center
            };

            Dictionary<long, int> placedCountByLevelId = new Dictionary<long, int>();

            PermitAreaSnapshot BuildSnapshot(Area a, bool extractGeometry)
            {
                string lvlName = a.Level != null ? a.Level.Name : "未指定樓層";
                double elevM = a.Level != null ? Math.Round(RevitCompat.FeetToMm(a.Level.Elevation) / 1000.0, 2) : 0.0;
                bool isPlaced = a.Location != null;
                double areaSqm = RevitCompat.SqFtToSqm(a.Area);
                bool isEnclosed = isPlaced && areaSqm > 0.0001;

                Parameter cmtParam = a.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
                string comments = cmtParam != null ? (cmtParam.AsString() ?? "") : "";
                long vid = viewIdByLevel.TryGetValue(lvlName, out long mappedVid) ? mappedVid : -1;

                return new PermitAreaSnapshot
                {
                    ElementId = a.Id.GetIdVal(),
                    Name = ReadCleanAreaName(a),
                    Number = a.Number ?? "",
                    Level = lvlName,
                    LevelElevationM = elevM,
                    Building = ReadFirstParamString(a, aliases.Building),
                    ExplicitCategory = ReadFirstParamString(a, aliases.Category),
                    FarStatusParam = ReadFirstParamString(a, aliases.FarStatus),
                    CodeArticleParam = ReadFirstParamString(a, aliases.CodeArticle),
                    StoredFormulaText = ReadFirstParamString(a, aliases.FormulaText),
                    FormulaCode = ReadFirstParamString(a, aliases.FormulaCode),
                    Comments = comments,
                    AreaSqm = areaSqm,
                    IsPlaced = isPlaced,
                    IsEnclosed = isEnclosed,
                    ViewId = vid,
                    BoundaryLoops = extractGeometry ? ExtractBoundaryLoops(a, boundaryOpts) : new List<PermitAreaBoundaryLoop>()
                };
            }

            foreach (Area a in allAreas)
            {
                if (a.AreaScheme == null) continue;
                long sid = a.AreaScheme.Id.GetIdVal();

                if (farScheme != null && sid == farScheme.Id.GetIdVal())
                {
                    snap.FarAreas.Add(BuildSnapshot(a, true));
                    if (a.Location != null && a.Area > 0.0 && a.LevelId != null)
                    {
                        long lid = a.LevelId.GetIdVal();
                        placedCountByLevelId[lid] = (placedCountByLevelId.TryGetValue(lid, out int c) ? c : 0) + 1;
                    }
                }
                else if (covScheme != null && sid == covScheme.Id.GetIdVal())
                {
                    snap.CoverageAreas.Add(BuildSnapshot(a, false));
                }
                else if (excScheme != null && sid == excScheme.Id.GetIdVal())
                {
                    snap.ExcavationAreas.Add(BuildSnapshot(a, false));
                }

                if (refScheme != null && sid == refScheme.Id.GetIdVal() && a.Location != null && a.Area > 0.0)
                {
                    string rl = a.Level != null ? a.Level.Name : "未指定樓層";
                    snap.ReferenceLevelTotalsSqm[rl] = (snap.ReferenceLevelTotalsSqm.TryGetValue(rl, out double cur) ? cur : 0.0) + RevitCompat.SqFtToSqm(a.Area);
                }
            }

            // Collect tags per view
            Dictionary<long, HashSet<long>> taggedAreasByViewId = new Dictionary<long, HashSet<long>>();
            foreach (AreaTag tag in new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_AreaTags)
                .WhereElementIsNotElementType()
                .OfType<AreaTag>())
            {
                if (tag.Area == null || tag.OwnerViewId == null) continue;
                long vid = tag.OwnerViewId.GetIdVal();
                if (!taggedAreasByViewId.TryGetValue(vid, out HashSet<long> set))
                {
                    set = new HashSet<long>();
                    taggedAreasByViewId[vid] = set;
                }
                set.Add(tag.Area.Id.GetIdVal());
            }

            // Collect TextNotes per view for floor formula check
            HashSet<long> viewsWithFormulaNote = new HashSet<long>();
            foreach (TextNote tn in new FilteredElementCollector(doc).OfClass(typeof(TextNote)).Cast<TextNote>())
            {
                string t = tn.Text ?? "";
                if (t.IndexOf("建照面積檢討", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.IndexOf("樓地板合計", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    viewsWithFormulaNote.Add(tn.OwnerViewId.GetIdVal());
                }
            }

            foreach (ViewPlan vp in farViews)
            {
                long vid = vp.Id.GetIdVal();
                string lvlName = vp.GenLevel != null ? vp.GenLevel.Name : "";
                long lvlId = vp.GenLevel != null ? vp.GenLevel.Id.GetIdVal() : -1;
                int placedCnt = (lvlId > 0 && placedCountByLevelId.TryGetValue(lvlId, out int pc)) ? pc : 0;
                int taggedCnt = taggedAreasByViewId.TryGetValue(vid, out HashSet<long> tset) ? tset.Count : 0;

                string tmplName = "";
                bool hasTmpl = vp.ViewTemplateId != null && vp.ViewTemplateId != ElementId.InvalidElementId;
                if (hasTmpl)
                {
                    View tView = doc.GetElement(vp.ViewTemplateId) as View;
                    tmplName = tView != null ? tView.Name : "";
                }

                string cfName = "";
                bool hasCf = false;
                if (areasCat != null)
                {
                    try
                    {
                        ElementId cfId = vp.GetColorFillSchemeId(areasCat.Id);
                        if (cfId != null && cfId != ElementId.InvalidElementId)
                        {
                            hasCf = true;
                            ColorFillScheme cfs = doc.GetElement(cfId) as ColorFillScheme;
                            cfName = cfs != null ? (cfs.Title ?? cfs.Name ?? "") : "";
                        }
                    }
                    catch { }
                }

                snap.FarAreaViews.Add(new PermitAreaViewSnapshot
                {
                    ViewId = vid,
                    ViewName = vp.Name ?? "",
                    LevelName = lvlName,
                    Scale = vp.Scale,
                    HasTemplate = hasTmpl,
                    TemplateName = tmplName,
                    HasColorFillScheme = hasCf,
                    ColorFillSchemeName = cfName,
                    PlacedAreaCountInLevel = placedCnt,
                    TaggedAreaCountInView = taggedCnt,
                    HasFormulaTextNote = viewsWithFormulaNote.Contains(vid)
                });
            }

            // Check Schedule & Legend presence
            PermitDrawingStandardsConfig ds = rules.DrawingStandards ?? new PermitDrawingStandardsConfig();
            ViewSchedule permitSched = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .FirstOrDefault(vs =>
                    (farScheme != null && vs.Definition != null && vs.Definition.AreaSchemeId == farScheme.Id) ||
                    MatchesAnyPattern(vs.Name, ds.ExpectedSchedulePatterns));
            if (permitSched != null)
            {
                snap.HasPermitSchedule = true;
                snap.PermitScheduleName = permitSched.Name ?? "";
            }

            View legendView = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .FirstOrDefault(v => !v.IsTemplate &&
                    (v.ViewType == ViewType.Legend || v.ViewType == ViewType.DraftingView) &&
                    MatchesAnyPattern(v.Name, ds.ExpectedLegendNamePatterns));
            if (legendView != null)
            {
                snap.HasLegendView = true;
                snap.LegendViewName = legendView.Name ?? "";
            }

            PermitAuditResult result = AreaRuleEvaluator.Evaluate(snap, rules, options);
            new SpatialLocationResolver(doc).EnrichResult(result);
            sw.Stop();
            result.Meta.ElapsedMs = sw.ElapsedMilliseconds;
            return result;
        }
    }
}
