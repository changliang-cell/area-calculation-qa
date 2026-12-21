using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using AreaCalculationQA.Engine;
using AreaCalculationQA.Models;

namespace AreaCalculationQA.Tests
{
    internal static class Program
    {
        private static int _passed = 0;

        private static void AssertTrue(bool cond, string label)
        {
            if (!cond) throw new InvalidOperationException("ASSERT FAILED: " + label);
            _passed++;
        }

        private static void AssertNear(double actual, double expected, double tol, string label)
        {
            if (Math.Abs(actual - expected) > tol)
                throw new InvalidOperationException($"ASSERT NEAR FAILED ({label}): expected {expected}, got {actual}");
            _passed++;
        }

        private static List<double[]> RotateLoop(List<double[]> pts, double deg)
        {
            double rad = deg * Math.PI / 180.0;
            double c = Math.Cos(rad);
            double s = Math.Sin(rad);
            return pts.Select(p => new[]
            {
                Math.Round(p[0] * c - p[1] * s, 3),
                Math.Round(p[0] * s + p[1] * c, 3)
            }).ToList();
        }

        private static List<double[]> RectLoop(double wMm, double hMm, double oxMm = 0, double oyMm = 0)
        {
            return new List<double[]>
            {
                new[] { oxMm, oyMm },
                new[] { oxMm + wMm, oyMm },
                new[] { oxMm + wMm, oyMm + hMm },
                new[] { oxMm, oyMm + hMm }
            };
        }

        private static int Main(string[] args)
        {
            try
            {
                string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
                string rulesDir = Path.Combine(repoRoot, "skills", "area-calculation-audit", "rules");

                // 1. Load all 3 presets
                AreaCalculationRules nat = AreaCalculationRules.LoadFromFile(Path.Combine(rulesDir, "tw-permit-national-standard.preset.json"));
                AreaCalculationRules tpe = AreaCalculationRules.LoadFromFile(Path.Combine(rulesDir, "tw-permit-taipei-strict.preset.json"));
                AreaCalculationRules tmpl = AreaCalculationRules.LoadFromFile(Path.Combine(rulesDir, "project-area-profile.template.json"));
                AssertTrue(nat.CategoryDefinitions.Count == 10, "National preset has 10 category definitions");
                AssertTrue(tpe.SiteConfig.MaxFarPct == 225.0, "Taipei preset MaxFarPct = 225");
                AssertTrue(tmpl.SiteConfig.SiteAreaSqm == 0.0, "Template preset SiteAreaSqm = 0");

                // Floor & category helpers
                AssertTrue(AreaCalculationRules.IsBasementLevel("B2FL") && AreaCalculationRules.ParseFloorNumber("B2FL") == -2, "Parse B2FL");
                AssertTrue(AreaCalculationRules.IsPenthouseLevel("R1F") && AreaCalculationRules.ParseFloorNumber("R1F") == 1001, "Parse R1F");
                AssertTrue(nat.ResolveExplicitCategoryKey("陽台面積") == "EXEMPT_BALCONY", "Resolve explicit balcony category");
                AssertTrue(nat.InferCategoryKeyFromText("1F 緊急發電機室", "", "1FL") == "EXEMPT_15_MEP", "Infer MEP category");

                // 2. Polygon decomposition tests
                PermitFormulaItem rectFi = PermitAreaFormulaEngine.BuildPermitFormulaItem(
                    new PermitAreaSnapshot
                    {
                        ElementId = 1,
                        Name = "辦公室",
                        Level = "2FL",
                        AreaSqm = 105.0,
                        BoundaryLoops = new List<PermitAreaBoundaryLoop>
                        {
                            new PermitAreaBoundaryLoop { PointsMm = RectLoop(12500, 8400) }
                        }
                    }, "FAR_COUNTED", "F-2F-01", nat);
                AssertTrue(rectFi.IsDecomposed && rectFi.ShapeType == "矩形", "Rectangle decomposed");
                AssertNear(rectFi.FormulaAreaSqm, 105.0, 0.01, "Rectangle area 105.00");
                AssertTrue(rectFi.GeometricFormula.Contains("12.50×8.40"), "Rectangle formula text");

                PermitFormulaItem triFi = PermitAreaFormulaEngine.BuildPermitFormulaItem(
                    new PermitAreaSnapshot
                    {
                        ElementId = 2,
                        Name = "斜角梯間",
                        Level = "2FL",
                        AreaSqm = 12.0,
                        BoundaryLoops = new List<PermitAreaBoundaryLoop>
                        {
                            new PermitAreaBoundaryLoop
                            {
                                PointsMm = new List<double[]> { new[] { 0.0, 0.0 }, new[] { 6000.0, 0.0 }, new[] { 0.0, 4000.0 } }
                            }
                        }
                    }, "EXEMPT_15_STAIR", "S-2F-01", nat);
                AssertTrue(triFi.IsDecomposed && triFi.ShapeType == "三角形", "Triangle decomposed");
                AssertNear(triFi.FormulaAreaSqm, 12.0, 0.01, "Triangle area 12.00");

                PermitFormulaItem trapFi = PermitAreaFormulaEngine.BuildPermitFormulaItem(
                    new PermitAreaSnapshot
                    {
                        ElementId = 3,
                        Name = "梯形退縮區",
                        Level = "2FL",
                        AreaSqm = 15.0,
                        BoundaryLoops = new List<PermitAreaBoundaryLoop>
                        {
                            new PermitAreaBoundaryLoop
                            {
                                PointsMm = new List<double[]> { new[] { 0.0, 0.0 }, new[] { 6000.0, 0.0 }, new[] { 4000.0, 3000.0 }, new[] { 0.0, 3000.0 } }
                            }
                        }
                    }, "FAR_COUNTED", "F-2F-02", nat);
                AssertTrue(trapFi.IsDecomposed && trapFi.ShapeType == "梯形", "Trapezoid decomposed");
                AssertNear(trapFi.FormulaAreaSqm, 15.0, 0.01, "Trapezoid area 15.00");

                PermitFormulaItem lFi = PermitAreaFormulaEngine.BuildPermitFormulaItem(
                    new PermitAreaSnapshot
                    {
                        ElementId = 4,
                        Name = "L型住宅單元",
                        Level = "3FL",
                        AreaSqm = 55.0,
                        BoundaryLoops = new List<PermitAreaBoundaryLoop>
                        {
                            new PermitAreaBoundaryLoop
                            {
                                PointsMm = new List<double[]>
                                {
                                    new[] { 0.0, 0.0 }, new[] { 10000.0, 0.0 }, new[] { 10000.0, 4000.0 },
                                    new[] { 5000.0, 4000.0 }, new[] { 5000.0, 7000.0 }, new[] { 0.0, 7000.0 }
                                }
                            }
                        }
                    }, "FAR_COUNTED", "F-3F-01", nat);
                AssertTrue(lFi.IsDecomposed && lFi.ShapeType == "正交分解矩形", "L-shape decomposed");
                AssertNear(lFi.FormulaAreaSqm, 55.0, 0.01, "L-shape area 55.00");

                PermitFormulaItem innerFi = PermitAreaFormulaEngine.BuildPermitFormulaItem(
                    new PermitAreaSnapshot
                    {
                        ElementId = 5,
                        Name = "含天井樓層",
                        Level = "4FL",
                        AreaSqm = 114.0,
                        BoundaryLoops = new List<PermitAreaBoundaryLoop>
                        {
                            new PermitAreaBoundaryLoop { PointsMm = RectLoop(12000, 10000) },
                            new PermitAreaBoundaryLoop { PointsMm = RectLoop(3000, 2000, 4000, 4000) }
                        }
                    }, "FAR_COUNTED", "F-4F-01", nat);
                AssertTrue(innerFi.IsDecomposed && innerFi.ShapeType == "含內環扣除", "Inner loop deducted");
                AssertNear(innerFi.FormulaAreaSqm, 114.0, 0.01, "Inner loop net area 114.00");

                // 3. Rotated Balcony 2.0m depth check
                PermitFormulaItem rotSafeBal = PermitAreaFormulaEngine.BuildPermitFormulaItem(
                    new PermitAreaSnapshot
                    {
                        ElementId = 6,
                        Name = "前陽台(合規)",
                        Level = "2FL",
                        AreaSqm = 18.5,
                        BoundaryLoops = new List<PermitAreaBoundaryLoop>
                        {
                            new PermitAreaBoundaryLoop { PointsMm = RotateLoop(RectLoop(10000, 1850), 37.0) }
                        }
                    }, "EXEMPT_BALCONY", "B-2F-01", nat);
                AssertNear(rotSafeBal.MeasuredShortSideM, 1.85, 0.01, "Rotated compliant balcony depth 1.85m");

                PermitFormulaItem rotDeepBal = PermitAreaFormulaEngine.BuildPermitFormulaItem(
                    new PermitAreaSnapshot
                    {
                        ElementId = 7,
                        Name = "深陽台(超限)",
                        Level = "2FL",
                        AreaSqm = 11.75,
                        BoundaryLoops = new List<PermitAreaBoundaryLoop>
                        {
                            new PermitAreaBoundaryLoop { PointsMm = RotateLoop(RectLoop(5000, 2350), 28.0) }
                        }
                    }, "EXEMPT_BALCONY", "B-2F-02", nat);
                AssertNear(rotDeepBal.MeasuredShortSideM, 2.35, 0.01, "Rotated deep balcony depth 2.35m");

                // 4. Full End-to-End Rule Evaluation
                // Site: 1000 m², MaxCov 60%, MaxFar 300% -> Statutory FAR = 3000 m², 15% cap = 450 m²
                PermitModelSnapshot snap = new PermitModelSnapshot
                {
                    DocumentTitle = "Test<script>alert('xss')</script>Model",
                    FarSchemeFound = true,
                    FarSchemeName = "建照容積樓地板面積",
                    CoverageSchemeFound = true,
                    CoverageSchemeName = "建築面積方案",
                    ExcavationSchemeFound = true,
                    ExcavationSchemeName = "地下開挖方案",
                    ReferenceSchemeFound = true,
                    ReferenceSchemeName = "防火區劃面積",
                    HasPermitSchedule = true,
                    PermitScheduleName = "建照各層面積算式明細表",
                    HasLegendView = true,
                    LegendViewName = "建照面積圖例 標示",
                    RunDrawingCheck = true,
                    RunReconciliationCheck = true,
                    FarAreas = new List<PermitAreaSnapshot>
                    {
                        // B1F Parking (600) + MEP (200) -> 800
                        new PermitAreaSnapshot
                        {
                            ElementId = 101, Name = "B1 停車空間", Level = "B1F", LevelElevationM = -3.5, Building = "A棟",
                            ExplicitCategory = "地下停車防空避難", AreaSqm = 600.0, FormulaCode = "K-B1F-01"
                        },
                        new PermitAreaSnapshot
                        {
                            ElementId = 102, Name = "B1 發電機與水箱", Level = "B1F", LevelElevationM = -3.5, Building = "A棟",
                            ExplicitCategory = "免計容積-機電空間", AreaSqm = 200.0, FormulaCode = "M-B1F-01"
                        },
                        // 1F FAR (1400) + Stair/Lobby (150) + Committee (120) -> Exempt15 = 200+150+120 = 470 (> 450 cap! Excess = 20)
                        new PermitAreaSnapshot
                        {
                            ElementId = 201, Name = "1F 商業門廳", Level = "1F", LevelElevationM = 0.0, Building = "A棟",
                            ExplicitCategory = "計入容積樓地板", AreaSqm = 1400.0, FormulaCode = "F-1F-01",
                            StoredFormulaText = "40.00×35.00 = 1400.00"
                        },
                        new PermitAreaSnapshot
                        {
                            ElementId = 202, Name = "1F 安全梯與梯廳", Level = "1F", LevelElevationM = 0.0, Building = "A棟",
                            ExplicitCategory = "免計容積-安全梯梯廳", AreaSqm = 150.0, FormulaCode = "S-1F-01"
                        },
                        new PermitAreaSnapshot
                        {
                            ElementId = 203, Name = "1F 管委會空間", Level = "1F", LevelElevationM = 0.0, Building = "A棟",
                            ExplicitCategory = "免計容積-管委會空間", AreaSqm = 120.0, FormulaCode = "C-1F-01"
                        },
                        // 2F FAR (1580, with stored formula drift!) + Deep Rotated Balcony (90 m² > 650*0.125 = 81.25 m², excess = 8.75!)
                        new PermitAreaSnapshot
                        {
                            ElementId = 301, Name = "2F 一般辦公", Level = "2F", LevelElevationM = 4.2, Building = "A棟",
                            ExplicitCategory = "計入容積樓地板", AreaSqm = 1580.0, FormulaCode = "F-2F-01",
                            StoredFormulaText = "50.00×30.00 = 1500.00"
                        },
                        new PermitAreaSnapshot
                        {
                            ElementId = 302, Name = "2F 景觀深陽台<script>", Level = "2F", LevelElevationM = 4.2, Building = "A棟",
                            ExplicitCategory = "陽台面積", AreaSqm = 90.0, FormulaCode = "B-2F-01",
                            BoundaryLoops = new List<PermitAreaBoundaryLoop>
                            {
                                new PermitAreaBoundaryLoop { PointsMm = RotateLoop(RectLoop(36000, 2500), 25.0) }
                            }
                        },
                        // R1F Penthouse = 110 m² > max(650*1/8=81.25, 25) -> BLOCKER AC-05-PENTHOUSE-EXCEEDED!
                        new PermitAreaSnapshot
                        {
                            ElementId = 401, Name = "R1F 屋頂突出物", Level = "R1F", LevelElevationM = 12.0, Building = "A棟",
                            ExplicitCategory = "屋頂突出物", AreaSqm = 110.0, FormulaCode = "P-R1F-01"
                        },
                        // Unplaced Area -> BLOCKER AC-01-UNPLACED-AREA
                        new PermitAreaSnapshot
                        {
                            ElementId = 999, Name = "冗餘區域", Level = "2F", IsPlaced = false, AreaSqm = 0.0
                        }
                    },
                    CoverageAreas = new List<PermitAreaSnapshot>
                    {
                        new PermitAreaSnapshot { ElementId = 501, Name = "建築投影", Level = "1F", AreaSqm = 650.0 } // 65% > 60% -> BLOCKER!
                    },
                    ExcavationAreas = new List<PermitAreaSnapshot>
                    {
                        new PermitAreaSnapshot { ElementId = 601, Name = "地下開挖", Level = "B1F", AreaSqm = 750.0 } // 75% > 70% -> BLOCKER!
                    },
                    ReferenceLevelTotalsSqm = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["B1F"] = 800.0,
                        ["1F"] = 1670.0,
                        ["2F"] = 1670.0,
                        ["3F"] = 500.0 // Missing floor in FAR scheme -> BLOCKER AC-07-MISSING-FLOOR!
                    },
                    FarAreaViews = new List<PermitAreaViewSnapshot>
                    {
                        new PermitAreaViewSnapshot
                        {
                            ViewId = 701, ViewName = "1F 建照面積圖", LevelName = "1F", Scale = 200,
                            HasTemplate = true, HasColorFillScheme = true, PlacedAreaCountInLevel = 3, TaggedAreaCountInView = 2, HasFormulaTextNote = true
                        }
                    }
                };

                PermitAuditResult res = AreaRuleEvaluator.Evaluate(snap, nat);
                AssertNear(res.Summary.ActualCoveragePct, 65.0, 0.01, "Coverage pct 65.00%");
                AssertNear(res.Exemption15.TotalExempt15Sqm, 470.0, 0.01, "15% exempt sum 470");
                AssertNear(res.Exemption15.ExcessExempt15Sqm, 20.0, 0.01, "15% exempt excess 20");
                AssertNear(res.Summary.ExcessBalconyCarryBackSqm, 8.75, 0.01, "Balcony excess carry-back 8.75");
                // Effective FAR = 1400 + 1580 + 8.75 + 20.0 = 3008.75 > 3000.0 -> FAR BLOCKER!
                AssertNear(res.Summary.EffectiveFarAreaSqm, 3008.75, 0.01, "Effective FAR 3008.75");

                HashSet<string> codes = new HashSet<string>(res.Issues.Select(i => i.Code));
                foreach (string expectedCode in new[]
                {
                    "AC-01-UNPLACED-AREA",
                    "AC-02-COVERAGE-EXCEEDED",
                    "AC-02-FAR-EXCEEDED",
                    "AC-03-EXEMPT15-EXCEEDED",
                    "AC-04-BALCONY-CAP-EXCEEDED",
                    "AC-04-BALCONY-DEPTH",
                    "AC-05-PENTHOUSE-EXCEEDED",
                    "AC-05-EXCAVATION-EXCEEDED",
                    "AC-06-STORED-FORMULA-DRIFT",
                    "AC-07-MISSING-FLOOR",
                    "AC-08-MISSING-AREAPLAN",
                    "AC-08-MISSING-TAGS"
                })
                {
                    AssertTrue(codes.Contains(expectedCode), "Detected issue " + expectedCode);
                }

                // 5. HTML XSS safety
                string tmpDir = Path.Combine(Path.GetTempPath(), "area-qa-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(tmpDir);
                try
                {
                    string htmlPath = Path.Combine(tmpDir, "report.html");
                    AreaHtmlExporter.Export(res, htmlPath);
                    string html = File.ReadAllText(htmlPath, Encoding.UTF8);
                    AssertTrue(!html.Contains("<script>alert('xss')</script>"), "HTML escapes XSS script tag");
                    AssertTrue(html.Contains("&lt;script&gt;alert(&#39;xss&#39;)&lt;/script&gt;"), "HTML encodes XSS payload safely");

                    // 6. XLSX ZIP + OOXML + Live Formula verification
                    string xlsxPath = Path.Combine(tmpDir, "permit-summary.xlsx");
                    AreaXlsxExporter.Export(res, nat, xlsxPath);
                    AssertTrue(File.Exists(xlsxPath), "XLSX exported");
                    AssertTrue(res.Issues.All(i => !string.IsNullOrWhiteSpace(i.SpaceLocation) && !string.IsNullOrWhiteSpace(i.ElementName)), "All area issues contain SpaceLocation and ElementName");

                    using (ZipArchive zip = ZipFile.OpenRead(xlsxPath))
                    {
                        int xmlCount = 0;
                        foreach (ZipArchiveEntry entry in zip.Entries)
                        {
                            if (entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                                entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                            {
                                using (Stream st = entry.Open())
                                {
                                    XDocument.Load(st);
                                    xmlCount++;
                                }
                            }
                        }
                        AssertTrue(xmlCount >= 10, "All OOXML XML entries parsed cleanly");

                        string sheet1Xml;
                        using (StreamReader sr = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml").Open(), Encoding.UTF8))
                            sheet1Xml = sr.ReadToEnd();
                        AssertTrue(sheet1Xml.Contains("<f>C4*C5</f>"), "Sheet1 has live coverage formula");
                        AssertTrue(sheet1Xml.Contains("<f>MAX(0,C17-C16)</f>"), "Sheet1 has live 15% excess formula");
                        AssertTrue(sheet1Xml.Contains("<f>MAX(C7*0.125,25)</f>"), "Sheet1 has live penthouse 1/8 formula");

                        string sheet2Xml;
                        using (StreamReader sr = new StreamReader(zip.GetEntry("xl/worksheets/sheet2.xml").Open(), Encoding.UTF8))
                            sheet2Xml = sr.ReadToEnd();
                        AssertTrue(sheet2Xml.Contains("<f>SUM(C2:C"), "Sheet2 has live SUM grand total formulas");
                    }
                }
                finally
                {
                    try { Directory.Delete(tmpDir, true); } catch { }
                }

                Console.WriteLine($"ALL {_passed} DOTNET ASSERTIONS PASSED.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("TEST FAILED: " + ex);
                return 1;
            }
        }
    }
}
