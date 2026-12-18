using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AreaCalculationQA.Models;

namespace AreaCalculationQA.Engine
{
    public static class PermitAreaFormulaEngine
    {
        private sealed class RectPiece
        {
            public double WidthMm;
            public double HeightMm;
        }

        private sealed class PolygonDecomposeResult
        {
            public bool Success;
            public string ShapeType = "不規則多邊形實測";
            public List<string> Terms = new List<string>();
            public List<RectPiece> RectPieces = new List<RectPiece>();
            public double FormulaAreaSqm;
            public double GeometricAreaSqm;
            public string Reason = "";
        }

        public static double RoundHalfUp(double value, int decimals)
        {
            int dec = Math.Max(0, Math.Min(6, decimals));
            return Math.Round(value, dec, MidpointRounding.AwayFromZero);
        }

        public static string Fmt(double value, int decimals)
        {
            return value.ToString("F" + Math.Max(0, Math.Min(6, decimals)).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        public static string FmtComma(double value, int decimals)
        {
            return value.ToString("N" + Math.Max(0, Math.Min(6, decimals)).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        private static double Distance(double[] a, double[] b)
        {
            double dx = a[0] - b[0];
            double dy = a[1] - b[1];
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public static List<double[]> SimplifyPolygon(List<double[]> points, double duplicateToleranceMm = 1.0, double collinearToleranceMm = 1.0)
        {
            List<double[]> cleaned = new List<double[]>();
            if (points == null || points.Count == 0) return cleaned;

            foreach (double[] p in points)
            {
                if (p == null || p.Length < 2) continue;
                if (cleaned.Count == 0)
                {
                    cleaned.Add(new[] { p[0], p[1] });
                    continue;
                }
                double[] last = cleaned[cleaned.Count - 1];
                if (Distance(last, p) > duplicateToleranceMm)
                {
                    cleaned.Add(new[] { p[0], p[1] });
                }
            }

            while (cleaned.Count > 1 && Distance(cleaned[0], cleaned[cleaned.Count - 1]) <= duplicateToleranceMm)
            {
                cleaned.RemoveAt(cleaned.Count - 1);
            }

            if (cleaned.Count < 3) return cleaned;

            bool removed = true;
            while (removed && cleaned.Count > 3)
            {
                removed = false;
                for (int i = 0; i < cleaned.Count; i++)
                {
                    double[] prev = cleaned[(i - 1 + cleaned.Count) % cleaned.Count];
                    double[] cur = cleaned[i];
                    double[] next = cleaned[(i + 1) % cleaned.Count];

                    double baseLength = Distance(prev, next);
                    if (baseLength <= duplicateToleranceMm)
                    {
                        cleaned.RemoveAt(i);
                        removed = true;
                        break;
                    }

                    double cross = Math.Abs((next[0] - prev[0]) * (cur[1] - prev[1]) - (next[1] - prev[1]) * (cur[0] - prev[0]));
                    double deviation = cross / baseLength;
                    if (deviation <= collinearToleranceMm)
                    {
                        cleaned.RemoveAt(i);
                        removed = true;
                        break;
                    }
                }
            }

            return cleaned;
        }

        public static double PolygonAreaSqm(List<double[]> points)
        {
            if (points == null || points.Count < 3) return 0.0;
            double sum = 0.0;
            for (int i = 0; i < points.Count; i++)
            {
                double[] a = points[i];
                double[] b = points[(i + 1) % points.Count];
                sum += a[0] * b[1] - b[0] * a[1];
            }
            return Math.Abs(sum) / 2.0 / 1000000.0;
        }

        public static int SelectOuterLoopIndex(List<List<double[]>> loopPointSets)
        {
            if (loopPointSets == null || loopPointSets.Count == 0) return 0;
            int best = 0;
            double bestArea = double.NegativeInfinity;
            for (int i = 0; i < loopPointSets.Count; i++)
            {
                double area = Math.Abs(PolygonAreaSqm(loopPointSets[i]));
                if (area > bestArea)
                {
                    bestArea = area;
                    best = i;
                }
            }
            return best;
        }

        public static double EstimateMinimumBoundingDepthM(List<double[]> pointsMm)
        {
            if (pointsMm == null || pointsMm.Count < 3) return 0.0;
            double minSpanMm = double.MaxValue;
            int n = pointsMm.Count;
            for (int i = 0; i < n; i++)
            {
                double[] a = pointsMm[i];
                double[] b = pointsMm[(i + 1) % n];
                double dx = b[0] - a[0];
                double dy = b[1] - a[1];
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len <= 1e-6) continue;

                double nx = -dy / len;
                double ny = dx / len;
                double minProj = double.MaxValue;
                double maxProj = double.MinValue;
                for (int j = 0; j < n; j++)
                {
                    double proj = pointsMm[j][0] * nx + pointsMm[j][1] * ny;
                    if (proj < minProj) minProj = proj;
                    if (proj > maxProj) maxProj = proj;
                }
                double span = maxProj - minProj;
                if (span < minSpanMm) minSpanMm = span;
            }
            if (minSpanMm == double.MaxValue) return 0.0;
            return RoundHalfUp(minSpanMm / 1000.0, 3);
        }

        private static double InteriorAngleDeg(double[] prev, double[] cur, double[] next)
        {
            double ux = prev[0] - cur[0];
            double uy = prev[1] - cur[1];
            double vx = next[0] - cur[0];
            double vy = next[1] - cur[1];
            double lu = Math.Sqrt(ux * ux + uy * uy);
            double lv = Math.Sqrt(vx * vx + vy * vy);
            if (lu <= 1e-9 || lv <= 1e-9) return 0.0;
            double cos = (ux * vx + uy * vy) / (lu * lv);
            if (cos > 1.0) cos = 1.0;
            if (cos < -1.0) cos = -1.0;
            return Math.Acos(cos) * 180.0 / Math.PI;
        }

        private static bool AreSegmentsParallel(double[] a0, double[] a1, double[] b0, double[] b1, double angleToleranceDeg)
        {
            double ax = a1[0] - a0[0];
            double ay = a1[1] - a0[1];
            double bx = b1[0] - b0[0];
            double by = b1[1] - b0[1];
            double la = Math.Sqrt(ax * ax + ay * ay);
            double lb = Math.Sqrt(bx * bx + by * by);
            if (la <= 1e-6 || lb <= 1e-6) return false;
            double cos = Math.Abs((ax * bx + ay * by) / (la * lb));
            if (cos > 1.0) cos = 1.0;
            double deg = Math.Acos(cos) * 180.0 / Math.PI;
            return deg <= angleToleranceDeg;
        }

        private static List<double> ClusterSortedCoords(List<double> raw, double tolMm)
        {
            List<double> sorted = raw.OrderBy(v => v).ToList();
            List<double> clustered = new List<double>();
            foreach (double v in sorted)
            {
                if (clustered.Count == 0 || Math.Abs(v - clustered[clustered.Count - 1]) > tolMm)
                {
                    clustered.Add(v);
                }
            }
            return clustered;
        }

        private static double SnapToCluster(double value, List<double> clusters, double tolMm)
        {
            foreach (double c in clusters)
            {
                if (Math.Abs(value - c) <= tolMm) return c;
            }
            return value;
        }

        private static List<RectPiece> TryDecomposeOrthogonal(List<double[]> points, double angleToleranceDeg)
        {
            if (points == null || points.Count < 6 || points.Count % 2 != 0) return null;

            int n = points.Count;
            for (int i = 0; i < n; i++)
            {
                double ang = InteriorAngleDeg(points[(i - 1 + n) % n], points[i], points[(i + 1) % n]);
                if (Math.Abs(ang - 90.0) > angleToleranceDeg) return null;
            }

            int bestIdx = 0;
            double bestLen = -1.0;
            for (int i = 0; i < n; i++)
            {
                double d = Distance(points[i], points[(i + 1) % n]);
                if (d > bestLen)
                {
                    bestLen = d;
                    bestIdx = i;
                }
            }

            double[] origin = points[0];
            double[] pA = points[bestIdx];
            double[] pB = points[(bestIdx + 1) % n];
            double theta = Math.Atan2(pB[1] - pA[1], pB[0] - pA[0]);
            double cosT = Math.Cos(-theta);
            double sinT = Math.Sin(-theta);

            List<double[]> rot = new List<double[]>(n);
            for (int i = 0; i < n; i++)
            {
                double dx = points[i][0] - origin[0];
                double dy = points[i][1] - origin[1];
                rot.Add(new[] { dx * cosT - dy * sinT, dx * sinT + dy * cosT });
            }

            const double snapTolMm = 2.0;
            List<double> xs = ClusterSortedCoords(rot.Select(p => p[0]).ToList(), snapTolMm);
            List<double> ys = ClusterSortedCoords(rot.Select(p => p[1]).ToList(), snapTolMm);
            if (xs.Count < 2 || ys.Count < 2) return null;

            for (int i = 0; i < n; i++)
            {
                rot[i][0] = SnapToCluster(rot[i][0], xs, snapTolMm);
                rot[i][1] = SnapToCluster(rot[i][1], ys, snapTolMm);
            }

            for (int i = 0; i < n; i++)
            {
                double[] a = rot[i];
                double[] b = rot[(i + 1) % n];
                bool horiz = Math.Abs(a[1] - b[1]) <= snapTolMm;
                bool vert = Math.Abs(a[0] - b[0]) <= snapTolMm;
                if (!horiz && !vert) return null;
            }

            double polyAreaSqm = PolygonAreaSqm(rot);
            List<RectPiece> xRects = SweepHorizontalStrips(rot, xs, true);
            List<RectPiece> yRects = SweepHorizontalStrips(rot, ys, false);

            List<RectPiece> chosen = null;
            if (xRects != null && yRects != null)
                chosen = xRects.Count <= yRects.Count ? xRects : yRects;
            else
                chosen = xRects ?? yRects;

            if (chosen == null || chosen.Count == 0 || chosen.Count > 12) return null;

            double sumSqm = chosen.Sum(r => (r.WidthMm / 1000.0) * (r.HeightMm / 1000.0));
            if (Math.Abs(sumSqm - polyAreaSqm) > 0.05) return null;

            return chosen;
        }

        private static List<RectPiece> SweepHorizontalStrips(List<double[]> rot, List<double> axisCoords, bool xSweep)
        {
            int n = rot.Count;
            List<Tuple<double, double, List<double[]>>> strips = new List<Tuple<double, double, List<double[]>>>();

            for (int s = 0; s < axisCoords.Count - 1; s++)
            {
                double c0 = axisCoords[s];
                double c1 = axisCoords[s + 1];
                double span = c1 - c0;
                if (span <= 1.0) continue;
                double mid = (c0 + c1) / 2.0;

                List<double> crossings = new List<double>();
                for (int i = 0; i < n; i++)
                {
                    double[] a = rot[i];
                    double[] b = rot[(i + 1) % n];
                    double ac = xSweep ? a[0] : a[1];
                    double bc = xSweep ? b[0] : b[1];
                    double ao = xSweep ? a[1] : a[0];
                    double bo = xSweep ? b[1] : b[0];

                    if (Math.Abs(ao - bo) <= 2.0)
                    {
                        double minC = Math.Min(ac, bc);
                        double maxC = Math.Max(ac, bc);
                        if (minC < mid && maxC > mid)
                        {
                            crossings.Add((ao + bo) / 2.0);
                        }
                    }
                }

                crossings.Sort();
                if (crossings.Count == 0 || crossings.Count % 2 != 0) return null;

                List<double[]> intervals = new List<double[]>();
                for (int k = 0; k < crossings.Count; k += 2)
                {
                    double y0 = crossings[k];
                    double y1 = crossings[k + 1];
                    if (y1 - y0 > 1.0) intervals.Add(new[] { y0, y1 });
                }

                if (strips.Count > 0 && Math.Abs(strips[strips.Count - 1].Item2 - c0) <= 2.0 && SameIntervals(strips[strips.Count - 1].Item3, intervals))
                {
                    Tuple<double, double, List<double[]>> prev = strips[strips.Count - 1];
                    strips[strips.Count - 1] = Tuple.Create(prev.Item1, c1, prev.Item3);
                }
                else
                {
                    strips.Add(Tuple.Create(c0, c1, intervals));
                }
            }

            List<RectPiece> rects = new List<RectPiece>();
            foreach (Tuple<double, double, List<double[]>> st in strips)
            {
                double wMm = st.Item2 - st.Item1;
                foreach (double[] iv in st.Item3)
                {
                    double hMm = iv[1] - iv[0];
                    rects.Add(new RectPiece { WidthMm = wMm, HeightMm = hMm });
                }
            }
            return rects;
        }

        private static bool SameIntervals(List<double[]> a, List<double[]> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (Math.Abs(a[i][0] - b[i][0]) > 2.0 || Math.Abs(a[i][1] - b[i][1]) > 2.0) return false;
            }
            return true;
        }

        private static PolygonDecomposeResult DecomposeSingleLoop(List<double[]> rawPoints, PermitFormulaStandardsConfig cfg)
        {
            int dec = cfg != null ? cfg.Decimals : 2;
            double angleTol = cfg != null && cfg.AngleToleranceDeg > 0 ? cfg.AngleToleranceDeg : 1.0;

            List<double[]> pts = SimplifyPolygon(rawPoints, 1.0, 1.0);
            double geoSqm = PolygonAreaSqm(pts);

            PolygonDecomposeResult res = new PolygonDecomposeResult
            {
                GeometricAreaSqm = geoSqm
            };

            if (pts.Count < 3 || geoSqm <= 0.0001)
            {
                res.Reason = "輪廓頂點不足 3 點或面積為 0。";
                return res;
            }

            if (pts.Count == 3)
            {
                res.Success = true;
                res.ShapeType = "三角形";
                for (int i = 0; i < 3; i++)
                {
                    double[] prev = pts[(i - 1 + 3) % 3];
                    double[] cur = pts[i];
                    double[] next = pts[(i + 1) % 3];
                    double ang = InteriorAngleDeg(prev, cur, next);
                    if (Math.Abs(ang - 90.0) <= angleTol)
                    {
                        double l1 = Distance(prev, cur) / 1000.0;
                        double l2 = Distance(cur, next) / 1000.0;
                        double a = RoundHalfUp(Math.Max(l1, l2), dec);
                        double b = RoundHalfUp(Math.Min(l1, l2), dec);
                        res.FormulaAreaSqm = RoundHalfUp(a * b / 2.0, dec);
                        res.Terms.Add(Fmt(a, dec) + "×" + Fmt(b, dec) + "÷2");
                        return res;
                    }
                }

                double s0 = Distance(pts[0], pts[1]) / 1000.0;
                double s1 = Distance(pts[1], pts[2]) / 1000.0;
                double s2 = Distance(pts[2], pts[0]) / 1000.0;
                double baseM = Math.Max(s0, Math.Max(s1, s2));
                double heightM = 2.0 * geoSqm / baseM;
                double rBase = RoundHalfUp(baseM, dec);
                double rH = RoundHalfUp(heightM, dec);
                res.FormulaAreaSqm = RoundHalfUp(rBase * rH / 2.0, dec);
                res.Terms.Add(Fmt(rBase, dec) + "×" + Fmt(rH, dec) + "÷2");
                return res;
            }

            if (pts.Count == 4)
            {
                bool allRight = true;
                for (int i = 0; i < 4; i++)
                {
                    double ang = InteriorAngleDeg(pts[(i - 1 + 4) % 4], pts[i], pts[(i + 1) % 4]);
                    if (Math.Abs(ang - 90.0) > angleTol)
                    {
                        allRight = false;
                        break;
                    }
                }

                if (allRight)
                {
                    double d1 = Distance(pts[0], pts[1]);
                    double d2 = Distance(pts[1], pts[2]);
                    double lMm = Math.Max(d1, d2);
                    double wMm = Math.Min(d1, d2);
                    double l = RoundHalfUp(lMm / 1000.0, dec);
                    double w = RoundHalfUp(wMm / 1000.0, dec);
                    res.Success = true;
                    res.ShapeType = "矩形";
                    res.RectPieces.Add(new RectPiece { WidthMm = lMm, HeightMm = wMm });
                    res.FormulaAreaSqm = RoundHalfUp(l * w, dec);
                    res.Terms.Add(Fmt(l, dec) + "×" + Fmt(w, dec));
                    return res;
                }

                bool p02 = AreSegmentsParallel(pts[0], pts[1], pts[2], pts[3], angleTol);
                bool p13 = AreSegmentsParallel(pts[1], pts[2], pts[3], pts[0], angleTol);
                if (p02 || p13)
                {
                    double b1 = (p02 ? Distance(pts[0], pts[1]) : Distance(pts[1], pts[2])) / 1000.0;
                    double b2 = (p02 ? Distance(pts[2], pts[3]) : Distance(pts[3], pts[0])) / 1000.0;
                    double shortB = RoundHalfUp(Math.Min(b1, b2), dec);
                    double longB = RoundHalfUp(Math.Max(b1, b2), dec);
                    double h = (b1 + b2) > 1e-6 ? (2.0 * geoSqm / (b1 + b2)) : 0.0;
                    double rH = RoundHalfUp(h, dec);
                    res.Success = true;
                    res.ShapeType = "梯形";
                    res.FormulaAreaSqm = RoundHalfUp((shortB + longB) * rH / 2.0, dec);
                    res.Terms.Add("(" + Fmt(shortB, dec) + "+" + Fmt(longB, dec) + ")×" + Fmt(rH, dec) + "÷2");
                    return res;
                }

                res.Reason = "四頂點非矩形亦非梯形，依實測面積計入。";
                return res;
            }

            if (cfg == null || cfg.EnableOrthogonalDecomposition)
            {
                List<RectPiece> rects = TryDecomposeOrthogonal(pts, angleTol);
                if (rects != null && rects.Count > 0)
                {
                    res.Success = true;
                    res.ShapeType = "正交分解矩形";
                    res.RectPieces = rects;
                    double sum = 0.0;
                    foreach (RectPiece r in rects)
                    {
                        double l = RoundHalfUp(Math.Max(r.WidthMm, r.HeightMm) / 1000.0, dec);
                        double w = RoundHalfUp(Math.Min(r.WidthMm, r.HeightMm) / 1000.0, dec);
                        double ra = RoundHalfUp(l * w, dec);
                        sum += ra;
                        res.Terms.Add(Fmt(l, dec) + "×" + Fmt(w, dec));
                    }
                    res.FormulaAreaSqm = RoundHalfUp(sum, dec);
                    return res;
                }
            }

            res.Reason = "外環化簡後為 " + pts.Count + " 頂點不規則多邊形，依實測面積計入。";
            return res;
        }

        public static bool TryParseFormulaTrailingArea(string storedFormulaText, out double parsedAreaSqm)
        {
            parsedAreaSqm = 0.0;
            if (string.IsNullOrWhiteSpace(storedFormulaText)) return false;

            Match eqMatch = Regex.Match(storedFormulaText, @"=\s*([0-9][0-9,]*(?:\.[0-9]+)?)\s*(?:m²|m2|㎡)?\s*$", RegexOptions.IgnoreCase);
            if (!eqMatch.Success) return false;
            string clean = eqMatch.Groups[1].Value.Replace(",", "");
            return double.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out parsedAreaSqm);
        }

        public static PermitFormulaItem BuildPermitFormulaItem(
            PermitAreaSnapshot area,
            string categoryKey,
            string assignedCode,
            AreaCalculationRules rules)
        {
            PermitFormulaStandardsConfig cfg = rules != null && rules.FormulaStandards != null
                ? rules.FormulaStandards
                : new PermitFormulaStandardsConfig();
            int dec = Math.Max(0, Math.Min(6, cfg.Decimals));
            double areaTol = cfg.AreaToleranceSqm > 0 ? cfg.AreaToleranceSqm : 0.05;

            string building = string.IsNullOrWhiteSpace(area.Building) ? "全區" : area.Building.Trim();
            string level = string.IsNullOrWhiteSpace(area.Level) ? "未指定樓層" : area.Level.Trim();
            double modelSqm = RoundHalfUp(area.AreaSqm, dec);
            string bucket = rules != null ? rules.GetCategoryBucket(categoryKey) : "UNKNOWN";

            PermitFormulaItem item = new PermitFormulaItem
            {
                ElementId = area.ElementId,
                ViewId = area.ViewId,
                Building = building,
                Level = level,
                FormulaCode = string.IsNullOrWhiteSpace(assignedCode) ? (area.FormulaCode ?? "") : assignedCode,
                Name = string.IsNullOrWhiteSpace(area.Name) ? "(未命名)" : area.Name.Trim(),
                CategoryKey = categoryKey ?? "UNKNOWN",
                CategoryName = rules != null ? rules.GetCategoryCanonicalName(categoryKey) : "未分類",
                FarBucket = bucket,
                Comments = area.Comments ?? "",
                ModelAreaSqm = modelSqm,
                CodeArticle = !string.IsNullOrWhiteSpace(area.CodeArticleParam)
                    ? area.CodeArticleParam.Trim()
                    : (rules != null ? rules.GetCategoryArticle(categoryKey) : "")
            };

            if (area.BoundaryLoops == null || area.BoundaryLoops.Count == 0)
            {
                item.ShapeType = "模型面積實測";
                item.GeometricFormula = "Revit面積實測 = " + Fmt(modelSqm, dec);
                item.FormulaAreaSqm = modelSqm;
                item.DeltaSqm = 0.0;
                item.IsDecomposed = false;
                item.WithinTolerance = true;
                item.UndecomposedReason = "未提供幾何邊界頂點";
                item.Status = bucket == "UNKNOWN" ? "BLOCKER" : "PASS";
                return item;
            }

            List<List<double[]>> pointSets = area.BoundaryLoops.Select(l => l.PointsMm ?? new List<double[]>()).ToList();
            int outerIdx = SelectOuterLoopIndex(pointSets);
            PermitAreaBoundaryLoop outerLoop = area.BoundaryLoops[outerIdx];

            if (outerLoop.HasNonLinearEdge)
            {
                List<double[]> simplifiedPts = SimplifyPolygon(outerLoop.PointsMm, 1.0, 1.0);
                item.MeasuredShortSideM = EstimateMinimumBoundingDepthM(simplifiedPts);
                item.ShapeType = "含弧邊實測";
                item.GeometricFormula = "含弧線輪廓實測 = " + Fmt(modelSqm, dec);
                item.FormulaAreaSqm = modelSqm;
                item.DeltaSqm = 0.0;
                item.IsDecomposed = false;
                item.WithinTolerance = true;
                item.UndecomposedReason = "外環含非直線段（弧或雲形線）";
            }
            else
            {
                List<double[]> simplifiedPts = SimplifyPolygon(outerLoop.PointsMm, 1.0, 1.0);
                PolygonDecomposeResult outerRes = DecomposeSingleLoop(simplifiedPts, cfg);

                if (outerRes.RectPieces != null && outerRes.RectPieces.Count > 0)
                {
                    List<RectPiece> majorPieces = outerRes.RectPieces
                        .Where(r => (r.WidthMm / 1000.0) * (r.HeightMm / 1000.0) >= 0.3)
                        .ToList();
                    if (majorPieces.Count == 0) majorPieces = outerRes.RectPieces;
                    item.MeasuredShortSideM = RoundHalfUp(
                        majorPieces.Max(r => Math.Min(r.WidthMm, r.HeightMm) / 1000.0),
                        3);
                }
                else
                {
                    item.MeasuredShortSideM = EstimateMinimumBoundingDepthM(simplifiedPts);
                }

                if (!outerRes.Success)
                {
                    item.ShapeType = "不規則多邊形實測";
                    item.GeometricFormula = "多邊形實測 = " + Fmt(modelSqm, dec);
                    item.FormulaAreaSqm = modelSqm;
                    item.DeltaSqm = 0.0;
                    item.IsDecomposed = false;
                    item.WithinTolerance = true;
                    item.UndecomposedReason = outerRes.Reason;
                }
                else if (area.BoundaryLoops.Count > 1)
                {
                    List<PermitAreaBoundaryLoop> inners = new List<PermitAreaBoundaryLoop>();
                    for (int idx = 0; idx < area.BoundaryLoops.Count; idx++)
                    {
                        if (idx != outerIdx) inners.Add(area.BoundaryLoops[idx]);
                    }

                    bool canDeduct = cfg.IncludeInnerLoopDeduction && inners.Count <= 6 && inners.All(il => !il.HasNonLinearEdge);
                    List<PolygonDecomposeResult> innerResults = new List<PolygonDecomposeResult>();
                    if (canDeduct)
                    {
                        foreach (PermitAreaBoundaryLoop il in inners)
                        {
                            PolygonDecomposeResult ir = DecomposeSingleLoop(il.PointsMm, cfg);
                            if (!ir.Success || ir.Terms.Count > 4)
                            {
                                canDeduct = false;
                                break;
                            }
                            innerResults.Add(ir);
                        }
                    }

                    if (canDeduct)
                    {
                        double netFormula = RoundHalfUp(outerRes.FormulaAreaSqm - innerResults.Sum(x => x.FormulaAreaSqm), dec);
                        double refArea = area.AreaSqm > 0.001 ? area.AreaSqm : (outerRes.GeometricAreaSqm - innerResults.Sum(x => x.GeometricAreaSqm));
                        double delta = Math.Abs(netFormula - refArea);

                        StringBuilder exprSb = new StringBuilder();
                        exprSb.Append(string.Join(" + ", outerRes.Terms));
                        foreach (PolygonDecomposeResult ir in innerResults)
                        {
                            foreach (string t in ir.Terms)
                            {
                                exprSb.Append(" - ").Append(t);
                            }
                        }
                        exprSb.Append(" = ").Append(Fmt(netFormula, dec));

                        item.ShapeType = "含內環扣除";
                        item.GeometricFormula = exprSb.ToString();
                        item.FormulaAreaSqm = netFormula;
                        item.DeltaSqm = RoundHalfUp(delta, 4);
                        item.IsDecomposed = true;
                        item.WithinTolerance = delta <= areaTol;
                        if (!item.WithinTolerance)
                        {
                            item.UndecomposedReason = "算式淨面積與實測面積差 " + Fmt(delta, 3) + " m² 超過容差 " + Fmt(areaTol, 2) + " m²";
                        }
                    }
                    else
                    {
                        item.ShapeType = "含內環實測";
                        item.GeometricFormula = "含 " + inners.Count + " 處內環鏤空實測 = " + Fmt(modelSqm, dec);
                        item.FormulaAreaSqm = modelSqm;
                        item.DeltaSqm = 0.0;
                        item.IsDecomposed = false;
                        item.WithinTolerance = true;
                        item.UndecomposedReason = "邊界含 " + inners.Count + " 處複雜內環鏤空";
                    }
                }
                else
                {
                    double refArea = area.AreaSqm > 0.001 ? area.AreaSqm : outerRes.GeometricAreaSqm;
                    double delta = Math.Abs(outerRes.FormulaAreaSqm - refArea);
                    item.ShapeType = outerRes.ShapeType;
                    item.GeometricFormula = string.Join(" + ", outerRes.Terms) + " = " + Fmt(outerRes.FormulaAreaSqm, dec);
                    item.FormulaAreaSqm = outerRes.FormulaAreaSqm;
                    item.DeltaSqm = RoundHalfUp(delta, 4);
                    item.IsDecomposed = true;
                    item.WithinTolerance = delta <= areaTol;
                    if (!item.WithinTolerance)
                    {
                        item.UndecomposedReason = "算式乘積與實測面積差 " + Fmt(delta, 3) + " m² 超過容差 " + Fmt(areaTol, 2) + " m²";
                    }
                }
            }

            if (bucket == "UNKNOWN") item.Status = "BLOCKER";
            else if (!item.WithinTolerance) item.Status = "WARNING";
            else item.Status = "PASS";

            return item;
        }

        public static string BuildFloorPermitTextNote(
            string building,
            string level,
            FloorAreaBreakdownRow row,
            List<PermitFormulaItem> items,
            AreaCalculationRules rules,
            string style)
        {
            PermitFormulaStandardsConfig cfg = rules != null && rules.FormulaStandards != null
                ? rules.FormulaStandards
                : new PermitFormulaStandardsConfig();
            int dec = Math.Max(0, Math.Min(6, cfg.Decimals));
            string unit = string.IsNullOrWhiteSpace(cfg.AreaUnitLabel) ? "m²" : cfg.AreaUnitLabel;

            List<string> lines = new List<string>();
            bool isCompact = string.Equals(style, "compact_summary", StringComparison.OrdinalIgnoreCase);

            lines.Add("【" + level + " 建照面積檢討與計算式】（" + (string.IsNullOrWhiteSpace(building) ? "全區" : building) +
                      "，總樓地板 = " + FmtComma(row.TotalFloorAreaSqm, dec) + " " + unit + "）");

            if (!isCompact && items != null && items.Count > 0)
            {
                var groups = items
                    .GroupBy(i => i.FarBucket)
                    .OrderBy(g => BucketOrder(g.Key));

                foreach (var grp in groups)
                {
                    if (grp.Key == "BUILDING_COVERAGE" || grp.Key == "EXCAVATION") continue;
                    double grpSum = RoundHalfUp(grp.Sum(x => x.ModelAreaSqm), dec);
                    string catLabel = grp.First().CategoryName;
                    lines.Add("● " + catLabel + "（小計 " + FmtComma(grpSum, dec) + " " + unit + "）：");
                    foreach (PermitFormulaItem it in grp.OrderBy(x => x.FormulaCode, StringComparer.OrdinalIgnoreCase))
                    {
                        string codeTag = string.IsNullOrWhiteSpace(it.FormulaCode) ? it.Name : (it.FormulaCode + " " + it.Name);
                        string extra = it.FarBucket == "EXEMPT_BALCONY" && it.MeasuredShortSideM > 0
                            ? (" [實測深 " + Fmt(it.MeasuredShortSideM, 2) + "m]")
                            : "";
                        lines.Add("   " + codeTag + "：" + it.GeometricFormula + extra);
                    }
                }
            }

            List<string> sumTerms = new List<string>();
            if (row.FarAreaSqm > 0) sumTerms.Add("容積(" + FmtComma(row.FarAreaSqm, dec) + ")");
            double ex15 = RoundHalfUp(row.MepExemptSqm + row.StairExemptSqm + row.CommitteeExemptSqm, dec);
            if (ex15 > 0) sumTerms.Add("免計15%(" + FmtComma(ex15, dec) + ")");
            if (row.BalconyAreaSqm > 0) sumTerms.Add("陽台(" + FmtComma(row.BalconyAreaSqm, dec) + ")");
            if (row.PenthouseAreaSqm > 0) sumTerms.Add("屋突(" + FmtComma(row.PenthouseAreaSqm, dec) + ")");
            if (row.BasementParkingSqm > 0) sumTerms.Add("停車避難(" + FmtComma(row.BasementParkingSqm, dec) + ")");

            if (sumTerms.Count > 0)
            {
                lines.Add("本層樓地板合計：" + string.Join(" + ", sumTerms) + " = " + FmtComma(row.TotalFloorAreaSqm, dec) + " " + unit);
            }
            if (row.BalconyAreaSqm > 0)
            {
                string bVerdict = row.BalconyExcessSqm > 0
                    ? ("超限 " + FmtComma(row.BalconyExcessSqm, dec) + " " + unit + "（計入容積）")
                    : "符合免計上限 (OK)";
                lines.Add("本層陽台檢討：實設 " + FmtComma(row.BalconyAreaSqm, dec) + " / 上限 " + FmtComma(row.BalconyAllowedSqm, dec) + " " + unit + " -> " + bVerdict);
            }
            lines.Add("本層實計容積樓地板面積 = " + FmtComma(row.EffectiveFarSqm, dec) + " " + unit);

            return string.Join("\r", lines);
        }

        public static List<string> BuildPermitSummaryViewBlocks(PermitAuditResult result, AreaCalculationRules rules, string style)
        {
            List<string> blocks = new List<string>();
            if (result == null) return blocks;

            PermitFormulaStandardsConfig cfg = rules != null && rules.FormulaStandards != null
                ? rules.FormulaStandards
                : new PermitFormulaStandardsConfig();
            int dec = Math.Max(0, Math.Min(6, cfg.Decimals));
            string unit = string.IsNullOrWhiteSpace(cfg.AreaUnitLabel) ? "m²" : cfg.AreaUnitLabel;
            PermitAuditSummary s = result.Summary ?? new PermitAuditSummary();
            Exemption15Breakdown e15 = result.Exemption15 ?? new Exemption15Breakdown();

            // Column 1: Regulatory Executive Summary
            StringBuilder c1 = new StringBuilder();
            c1.AppendLine("【建造執照面積與容積法規檢討總表】");
            c1.AppendLine("專案：" + (result.Meta != null ? result.Meta.DocumentTitle : ""));
            c1.AppendLine("規則：" + (result.Meta != null ? result.Meta.ProfileName : ""));
            c1.AppendLine("────────────────────────────────────────");
            c1.AppendLine("1. 基地面積 = " + FmtComma(s.SiteAreaSqm, dec) + " " + unit);
            c1.AppendLine("2. 建蔽率檢討（建技規 §1 第3款）：");
            c1.AppendLine("   建築面積 = " + FmtComma(s.BuildingCoverageAreaSqm, dec) + " " + unit + "（" + s.BuildingCoverageBasis + "）");
            c1.AppendLine("   實設建蔽率 = " + Fmt(s.ActualCoveragePct, 2) + "% <= 法定 " + Fmt(s.MaxCoveragePct, 2) + "% -> " +
                          (s.ActualCoveragePct <= s.MaxCoveragePct ? "OK" : "NG!"));
            c1.AppendLine("3. 容積率檢討（建技規 §161）：");
            c1.AppendLine("   法定基準容積 = " + FmtComma(s.SiteAreaSqm, dec) + " × " + Fmt(s.MaxFarPct, 2) + "% = " + FmtComma(s.StatutoryFarSqm, dec) + " " + unit);
            if (s.BonusFarPct > 0)
            {
                c1.AppendLine("   獎勵容積 = " + FmtComma(s.BonusFarSqm, dec) + " " + unit + "（總允建 " + FmtComma(s.MaxAllowedFarSqm, dec) + " " + unit + "）");
            }
            c1.AppendLine("   實設容積 = 一般(" + FmtComma(s.RawFarAreaSqm, dec) + ") + 陽台超限(" + FmtComma(s.ExcessBalconyCarryBackSqm, dec) + ") + 免計15%超限(" + FmtComma(s.ExcessExempt15CarryBackSqm, dec) + ") = " + FmtComma(s.EffectiveFarAreaSqm, dec) + " " + unit);
            c1.AppendLine("   實設容積率 = " + Fmt(s.ActualFarPct, 2) + "% <= 上限 " + Fmt(s.MaxAllowedFarPct, 2) + "% -> " +
                          (s.EffectiveFarAreaSqm <= s.MaxAllowedFarSqm + 0.01 ? "OK" : "NG!"));
            c1.AppendLine("4. 免計容積 15% 上限檢討（建技規 §162）：");
            c1.AppendLine("   免計總額上限 = " + FmtComma(e15.BaseFarFor15Sqm, dec) + " × 15% = " + FmtComma(e15.Cap15Sqm, dec) + " " + unit);
            c1.AppendLine("   機電(" + FmtComma(e15.MepSqm, dec) + ") + 梯廳安全梯(" + FmtComma(e15.StairSqm, dec) + ") + 管委會(" + FmtComma(e15.CommitteeSqm, dec) + ") = " + FmtComma(e15.TotalExempt15Sqm, dec) + " " + unit + "（使用率 " + Fmt(e15.UtilizationPct, 1) + "%）");
            c1.AppendLine("5. 屋頂突出物 1/8 檢討（建技規 §1 第10款）：");
            c1.AppendLine("   水平投影 = " + FmtComma(s.PenthouseProjectedSqm, dec) + " " + unit + " / 上限 = " + FmtComma(s.PenthouseAllowedSqm, dec) + " " + unit);
            c1.AppendLine("6. 地下室開挖率檢討：");
            c1.AppendLine("   最大開挖面積 = " + FmtComma(s.ExcavationAreaSqm, dec) + " " + unit + "（開挖率 " + Fmt(s.ActualExcavationPct, 2) + "% / 上限 " + Fmt(s.MaxExcavationPct, 2) + "%）");
            c1.AppendLine("7. 全棟總樓地板面積合計 = " + FmtComma(s.TotalFloorAreaSqm, dec) + " " + unit);
            blocks.Add(c1.ToString().Replace("\r\n", "\r").Replace("\n", "\r"));

            // Column 2+: Floor-by-floor formula summaries (chunked ~6 floors per column)
            List<FloorAreaBreakdownRow> rows = result.FloorRows ?? new List<FloorAreaBreakdownRow>();
            if (rows.Count > 0)
            {
                StringBuilder colSb = new StringBuilder();
                colSb.AppendLine("【各樓層建照面積分層彙整與計算式】");
                int lineBudget = 0;
                foreach (FloorAreaBreakdownRow fr in rows)
                {
                    List<PermitFormulaItem> items = (result.FormulaItems ?? new List<PermitFormulaItem>())
                        .Where(fi => string.Equals(fi.Building, fr.Building, StringComparison.OrdinalIgnoreCase) &&
                                     string.Equals(fi.Level, fr.Level, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(fi => fi.FormulaCode, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    string blockText = BuildFloorPermitTextNote(fr.Building, fr.Level, fr, items, rules, style);
                    int blockLines = blockText.Split('\r').Length + 2;
                    if (lineBudget > 0 && lineBudget + blockLines > 46)
                    {
                        blocks.Add(colSb.ToString().Replace("\r\n", "\r").Replace("\n", "\r"));
                        colSb.Clear();
                        colSb.AppendLine("【各樓層建照面積分層彙整與計算式（續）】");
                        lineBudget = 0;
                    }
                    colSb.AppendLine(blockText.Replace("\r", Environment.NewLine));
                    colSb.AppendLine();
                    lineBudget += blockLines;
                }
                if (colSb.Length > 0)
                {
                    blocks.Add(colSb.ToString().Replace("\r\n", "\r").Replace("\n", "\r"));
                }
            }

            return blocks;
        }

        private static int BucketOrder(string bucket)
        {
            switch (bucket)
            {
                case "FAR": return 0;
                case "EXEMPT_15_MEP": return 1;
                case "EXEMPT_15_STAIR": return 2;
                case "EXEMPT_15_COMMITTEE": return 3;
                case "EXEMPT_BALCONY": return 4;
                case "EXEMPT_PENTHOUSE": return 5;
                case "EXEMPT_BASEMENT_PARKING": return 6;
                case "NON_FLOOR_VOID": return 7;
                default: return 8;
            }
        }
    }
}
