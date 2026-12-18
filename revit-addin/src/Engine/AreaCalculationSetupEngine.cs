using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using AreaCalculationQA.Models;

namespace AreaCalculationQA.Engine
{
    public static class AreaCalculationSetupEngine
    {
        private static readonly Guid GuidCategory = new Guid("a2b3c4d5-2001-4b22-9c33-000000000001");
        private static readonly Guid GuidFarStatus = new Guid("a2b3c4d5-2002-4b22-9c33-000000000002");
        private static readonly Guid GuidCodeArticle = new Guid("a2b3c4d5-2003-4b22-9c33-000000000003");
        private static readonly Guid GuidBuilding = new Guid("a2b3c4d5-2004-4b22-9c33-000000000004");
        private static readonly Guid GuidFormulaText = new Guid("a2b3c4d5-2005-4b22-9c33-000000000005");
        private static readonly Guid GuidFormulaCode = new Guid("a2b3c4d5-2006-4b22-9c33-000000000006");

        private static bool IsParamBoundToCategory(Document doc, string paramName, Category cat, out Definition foundDef, out ElementBinding foundBinding)
        {
            foundDef = null;
            foundBinding = null;
            if (doc == null || cat == null || string.IsNullOrWhiteSpace(paramName)) return false;

            DefinitionBindingMapIterator it = doc.ParameterBindings.ForwardIterator();
            it.Reset();
            while (it.MoveNext())
            {
                Definition d = it.Key;
                if (d == null || !string.Equals(d.Name, paramName, StringComparison.OrdinalIgnoreCase)) continue;
                foundDef = d;
                foundBinding = it.Current as ElementBinding;
                if (foundBinding != null && foundBinding.Categories != null && foundBinding.Categories.Contains(cat))
                {
                    return true;
                }
                return false;
            }
            return false;
        }

        private static AreaScheme FindTargetScheme(Document doc, AreaCalculationRules rules, long preferredId = -1)
        {
            List<AreaScheme> schemes = new FilteredElementCollector(doc)
                .OfClass(typeof(AreaScheme))
                .Cast<AreaScheme>()
                .ToList();

            if (preferredId > 0)
            {
                AreaScheme hit = schemes.FirstOrDefault(s => s.Id.GetIdVal() == preferredId);
                if (hit != null) return hit;
            }

            AreaSchemePatternsConfig sp = rules?.SchemePatterns ?? new AreaSchemePatternsConfig();
            foreach (AreaScheme sc in schemes)
            {
                if (AreaCalculationAuditEngine.MatchesAnyPattern(sc.Name, sp.FarAreaSchemePatterns))
                {
                    return sc;
                }
            }
            return schemes.FirstOrDefault(s => s.IsGrossBuildingArea) ?? schemes.FirstOrDefault();
        }

        public static AreaSetupPreflightState InspectPreflight(
            Document doc,
            AreaCalculationRules rules,
            string sharedParamsFilePath,
            long preferredFarSchemeId = -1)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) rules = new AreaCalculationRules();

            Category areasCat = Category.GetCategory(doc, BuiltInCategory.OST_Areas);
            AreaScheme targetScheme = FindTargetScheme(doc, rules, preferredFarSchemeId);

            List<AreaScheme> allSchemes = new FilteredElementCollector(doc)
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

            List<Level> allLevels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();

            List<View> allViews = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .ToList();

            ViewPlan existingTmpl = allViews
                .OfType<ViewPlan>()
                .FirstOrDefault(vp => vp.IsTemplate && vp.ViewType == ViewType.AreaPlan &&
                    ((vp.Name ?? "").IndexOf("執照面積", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     (vp.Name ?? "").IndexOf("建照面積", StringComparison.OrdinalIgnoreCase) >= 0));

            FamilySymbol permitTag = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_AreaTags)
                .WhereElementIsElementType()
                .OfType<FamilySymbol>()
                .FirstOrDefault(fs =>
                    (fs.Name ?? "").IndexOf("建照面積", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (fs.Name ?? "").IndexOf("執照面積", StringComparison.OrdinalIgnoreCase) >= 0);

            View baseLegend = allViews.FirstOrDefault(v => !v.IsTemplate && v.ViewType == ViewType.Legend);
            View pureLegend = allViews.FirstOrDefault(v =>
                !v.IsTemplate &&
                (v.ViewType == ViewType.Legend || v.ViewType == ViewType.DraftingView) &&
                string.Equals(v.Name, "建照面積圖例 標示", StringComparison.OrdinalIgnoreCase));

            View sumView = allViews.FirstOrDefault(v =>
                !v.IsTemplate &&
                (v.ViewType == ViewType.Legend || v.ViewType == ViewType.DraftingView) &&
                string.Equals(v.Name, "建照面積法規與計算式總表", StringComparison.OrdinalIgnoreCase));

            List<TitleBlockChoice> tbChoices = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .WhereElementIsElementType()
                .OfType<FamilySymbol>()
                .OrderBy(fs => fs.FamilyName)
                .ThenBy(fs => fs.Name)
                .Select(fs => new TitleBlockChoice
                {
                    Id = fs.Id.GetIdVal(),
                    DisplayName = (fs.FamilyName ?? "") + " : " + (fs.Name ?? "")
                })
                .ToList();

            AreaSetupPreflightState state = new AreaSetupPreflightState
            {
                DocumentTitle = doc.Title ?? "RevitProject",
                FarSchemeExists = targetScheme != null,
                FarSchemeId = targetScheme != null ? targetScheme.Id.GetIdVal() : -1,
                FarSchemeName = targetScheme != null ? targetScheme.Name : "",
                CategoryParamBound = IsParamBoundToCategory(doc, "執照面積分類", areasCat, out _, out _),
                FarStatusParamBound = IsParamBoundToCategory(doc, "容積計入狀態", areasCat, out _, out _),
                CodeArticleParamBound = IsParamBoundToCategory(doc, "免計法條代碼", areasCat, out _, out _),
                BuildingParamBound = IsParamBoundToCategory(doc, "建照面積棟別", areasCat, out _, out _),
                FormulaTextParamBound = IsParamBoundToCategory(doc, "建照計算式", areasCat, out _, out _),
                FormulaCodeParamBound = IsParamBoundToCategory(doc, "面積算式編號", areasCat, out _, out _),
                ViewTemplateExists = existingTmpl != null,
                ExistingViewTemplateName = existingTmpl != null ? existingTmpl.Name : "",
                AreaTagExists = permitTag != null,
                ExistingAreaTagName = permitTag != null ? permitTag.Name : "",
                PureLegendViewExists = pureLegend != null,
                ExistingPureLegendName = pureLegend != null ? pureLegend.Name : "",
                HasAnyBaseLegendInModel = baseLegend != null,
                SummaryFormulaViewExists = sumView != null,
                ExistingSummaryFormulaViewName = sumView != null ? sumView.Name : "",
                TotalModelLevelCount = allLevels.Count,
                SharedParamsFilePath = sharedParamsFilePath ?? "",
                SharedParamsFileExists = !string.IsNullOrWhiteSpace(sharedParamsFilePath) && File.Exists(sharedParamsFilePath),
                TitleBlocks = tbChoices
            };

            foreach (AreaScheme sc in allSchemes)
            {
                long sid = sc.Id.GetIdVal();
                state.AvailableSchemes.Add(new AreaSchemeOption
                {
                    Id = sid,
                    Name = sc.Name ?? "",
                    AreaCount = countByScheme.TryGetValue(sid, out int cnt) ? cnt : 0,
                    IsGrossBuildingArea = sc.IsGrossBuildingArea
                });
            }

            if (targetScheme != null)
            {
                List<ViewSchedule> allScheds = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewSchedule))
                    .Cast<ViewSchedule>()
                    .ToList();

                ViewSchedule detSched = allScheds.FirstOrDefault(vs =>
                    string.Equals(vs.Name, "建照各層面積算式明細表", StringComparison.OrdinalIgnoreCase) ||
                    (vs.Definition != null && vs.Definition.AreaSchemeId == targetScheme.Id &&
                     (vs.Name ?? "").IndexOf("算式", StringComparison.OrdinalIgnoreCase) >= 0));
                if (detSched != null)
                {
                    state.DetailScheduleExists = true;
                    state.ExistingDetailScheduleName = detSched.Name;
                }

                ViewSchedule sumSched = allScheds.FirstOrDefault(vs =>
                    string.Equals(vs.Name, "建照容積與免計彙總明細表", StringComparison.OrdinalIgnoreCase));
                if (sumSched != null)
                {
                    state.SummaryScheduleExists = true;
                    state.ExistingSummaryScheduleName = sumSched.Name;
                }

                ColorFillScheme cf = new FilteredElementCollector(doc)
                    .OfClass(typeof(ColorFillScheme))
                    .Cast<ColorFillScheme>()
                    .FirstOrDefault(c => c.AreaSchemeId == targetScheme.Id &&
                        ((c.Title ?? "").IndexOf("建照面積", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         (c.Name ?? "").IndexOf("建照面積", StringComparison.OrdinalIgnoreCase) >= 0));
                if (cf != null)
                {
                    state.ColorFillSchemeExists = true;
                    state.ExistingColorFillName = cf.Title ?? cf.Name;
                }

                List<ViewPlan> schemeViews = allViews
                    .OfType<ViewPlan>()
                    .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == targetScheme.Id)
                    .ToList();
                state.FarAreaPlanViewCount = schemeViews.Count;

                HashSet<long> coveredLevels = new HashSet<long>(
                    schemeViews.Where(vp => vp.GenLevel != null).Select(vp => vp.GenLevel.Id.GetIdVal()));

                foreach (Level lv in allLevels)
                {
                    if (!coveredLevels.Contains(lv.Id.GetIdVal()))
                    {
                        state.MissingAreaPlanLevels.Add(new MissingPermitLevelItem
                        {
                            LevelId = lv.Id.GetIdVal(),
                            LevelName = lv.Name ?? ("Level " + lv.Id.GetIdVal()),
                            ElevationM = Math.Round(RevitCompat.FeetToMm(lv.Elevation) / 1000.0, 2),
                            IsSelected = true
                        });
                    }
                }

                state.PlacedFarAreaCount = allAreas.Count(a =>
                    a.AreaScheme != null && a.AreaScheme.Id == targetScheme.Id && a.Location != null && a.Area > 0.0);
            }
            else
            {
                foreach (Level lv in allLevels)
                {
                    state.MissingAreaPlanLevels.Add(new MissingPermitLevelItem
                    {
                        LevelId = lv.Id.GetIdVal(),
                        LevelName = lv.Name ?? ("Level " + lv.Id.GetIdVal()),
                        ElevationM = Math.Round(RevitCompat.FeetToMm(lv.Elevation) / 1000.0, 2),
                        IsSelected = true
                    });
                }
            }

            return state;
        }

        public static AreaSetupExecutionResult ExecuteSetup(Document doc, AreaCalculationRules rules, AreaSetupExecutionOptions opts)
        {
            AreaSetupExecutionResult res = new AreaSetupExecutionResult();
            if (doc == null)
            {
                res.ErrorMessage = "目前沒有開啟中的 Revit 模型文件。";
                return res;
            }
            if (opts == null) opts = new AreaSetupExecutionOptions();
            if (!string.IsNullOrWhiteSpace(opts.RulesFilePath) && File.Exists(opts.RulesFilePath))
            {
                try { rules = AreaCalculationRules.LoadFromFile(opts.RulesFilePath); }
                catch { }
            }
            if (rules == null) rules = new AreaCalculationRules();

            Category areasCat = Category.GetCategory(doc, BuiltInCategory.OST_Areas);
            if (areasCat == null)
            {
                res.ErrorMessage = "無法取得模型之 Areas (OST_Areas) 類別。";
                return res;
            }

            AreaScheme targetScheme = FindTargetScheme(doc, rules, opts.TargetAreaSchemeId);

            using (Transaction tx = new Transaction(doc, "建照面積標準底盤與執照圖面建置"))
            {
                try
                {
                    tx.Start();

                    if (opts.BindSharedParameters)
                    {
                        BindSharedParametersStep(doc, areasCat, opts.SharedParamsFilePath, res.Logs);
                        doc.Regenerate();
                    }

                    if (opts.CreateMissingAreaPlans)
                    {
                        if (targetScheme == null)
                        {
                            res.Logs.Add("[SKIP] 模型尚未建立任何「面積配置 (Area Scheme)」，無法自動建立平面視圖。");
                        }
                        else
                        {
                            CreateMissingAreaPlansStep(doc, targetScheme, opts, res.Logs);
                            doc.Regenerate();
                        }
                    }

                    if (opts.WriteAreaFormulaParameters)
                    {
                        if (targetScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚無目標 AreaScheme，略過自動編碼與計算式回寫。");
                        }
                        else
                        {
                            WriteAreaParametersStep(doc, targetScheme, rules, opts.OverwriteExistingFormulaCodes, res.Logs);
                            doc.Regenerate();
                        }
                    }

                    FamilySymbol permitTagSym = null;
                    if (opts.CreatePermitAreaTag || opts.AutoPlaceMissingAreaTags)
                    {
                        permitTagSym = EnsurePermitAreaTagStep(doc, opts.CreatePermitAreaTag, res.Logs);
                    }

                    if (opts.AutoPlaceMissingAreaTags && targetScheme != null)
                    {
                        AutoPlaceMissingAreaTagsStep(doc, targetScheme, permitTagSym, res.Logs);
                    }

                    ViewSchedule detailSched = null;
                    ViewSchedule summarySched = null;
                    if (opts.CreateSchedules)
                    {
                        if (targetScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚無目標 AreaScheme，無法建立建照面積明細表。");
                        }
                        else
                        {
                            CreateSchedulesStep(doc, areasCat, targetScheme, res.Logs, out detailSched, out summarySched);
                        }
                    }

                    ColorFillScheme configuredColor = null;
                    if (opts.ConfigureColorFill)
                    {
                        if (targetScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚無目標 AreaScheme，無法建立 8 類標準配色方案。");
                        }
                        else
                        {
                            configuredColor = ConfigureColorFillStep(doc, areasCat, targetScheme, rules, opts.ApplyColorFillToExistingViews, res.Logs);
                        }
                    }

                    if (opts.CreateOrUpdateViewTemplate)
                    {
                        if (targetScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚無目標 AreaScheme，無法建置標準視圖樣板。");
                        }
                        else
                        {
                            CreateOrUpdateViewTemplateStep(doc, areasCat, targetScheme, configuredColor, opts, res.Logs);
                            doc.Regenerate();
                        }
                    }

                    View legendView = null;
                    if (opts.CreatePureLegendView)
                    {
                        legendView = CreatePureLegendViewStep(doc, rules, opts.OverwriteLegendContent, res.Logs);
                    }

                    View summaryView = null;
                    if (opts.CreateSummaryFormulaView || opts.WriteFloorFormulaTextNotes)
                    {
                        if (targetScheme == null)
                        {
                            res.Logs.Add("[SKIP] 尚無目標 AreaScheme，無法產生建照計算式與法規檢討視圖。");
                        }
                        else
                        {
                            PermitAuditResult liveAudit = AreaCalculationAuditEngine.Run(doc, rules, new AreaAuditRunOptions
                            {
                                SelectedFarSchemeId = targetScheme.Id.GetIdVal(),
                                CheckDrawingStandards = false,
                                CheckReconciliation = false
                            });

                            string style = string.IsNullOrWhiteSpace(opts.FormulaStyle)
                                ? (rules.FormulaStandards != null ? rules.FormulaStandards.DefaultFormulaStyle : "permit_detailed")
                                : opts.FormulaStyle;

                            if (opts.CreateSummaryFormulaView)
                            {
                                summaryView = CreateSummaryFormulaViewStep(doc, liveAudit, rules, style, res.Logs);
                            }

                            if (opts.WriteFloorFormulaTextNotes)
                            {
                                WriteFloorFormulaTextNotesStep(doc, targetScheme, liveAudit, rules, style, res.Logs);
                            }
                        }
                    }

                    if (opts.CreatePermitSheet && targetScheme != null)
                    {
                        doc.Regenerate();
                        CreatePermitSheetStep(doc, targetScheme, opts, legendView, summaryView, detailSched, summarySched, res.Logs);
                    }

                    tx.Commit();
                    res.Succeeded = true;
                }
                catch (Exception ex)
                {
                    if (tx.HasStarted() && !tx.HasEnded()) tx.RollBack();
                    res.Succeeded = false;
                    res.ErrorMessage = ex.Message;
                    res.Logs.Add("[ERR] 建置已安全回滾（Rollback）：" + ex.Message);
                }
            }

            return res;
        }

        private static void BindSharedParametersStep(Document doc, Category areasCat, string sharedParamsFilePath, List<string> logs)
        {
            if (string.IsNullOrWhiteSpace(sharedParamsFilePath) || !File.Exists(sharedParamsFilePath))
            {
                throw new FileNotFoundException("找不到標準共用參數檔 AreaCalculation_SharedParams.txt。", sharedParamsFilePath);
            }

            Application app = doc.Application;
            string originalFile = app.SharedParametersFilename;
            try
            {
                app.SharedParametersFilename = sharedParamsFilePath;
                DefinitionFile defFile = app.OpenSharedParameterFile();
                if (defFile == null)
                {
                    throw new InvalidOperationException("無法開啟共用參數檔：" + sharedParamsFilePath);
                }

                int boundCount = 0;
                foreach (DefinitionGroup grp in defFile.Groups)
                {
                    foreach (Definition def in grp.Definitions)
                    {
                        ExternalDefinition extDef = def as ExternalDefinition;
                        if (extDef == null) continue;

                        if (IsParamBoundToCategory(doc, extDef.Name, areasCat, out Definition docDef, out ElementBinding existingBinding))
                        {
                            logs.Add("[OK] 共用參數「" + extDef.Name + "」已綁定至 Areas，略過。");
                            continue;
                        }

                        if (docDef != null && existingBinding != null)
                        {
                            CategorySet updatedCats = app.Create.NewCategorySet();
                            if (existingBinding.Categories != null)
                            {
                                foreach (Category c in existingBinding.Categories) updatedCats.Insert(c);
                            }
                            updatedCats.Insert(areasCat);
                            ElementBinding newBinding = existingBinding is TypeBinding
                                ? (ElementBinding)app.Create.NewTypeBinding(updatedCats)
                                : (ElementBinding)app.Create.NewInstanceBinding(updatedCats);

                            if (!doc.ParameterBindings.ReInsert(docDef, newBinding, GroupTypeId.IdentityData))
                            {
                                doc.ParameterBindings.ReInsert(docDef, newBinding);
                            }
                            logs.Add("[UPDATE] 已增補綁定共用參數「" + extDef.Name + "」至 Areas。");
                            boundCount++;
                        }
                        else
                        {
                            CategorySet cats = app.Create.NewCategorySet();
                            cats.Insert(areasCat);
                            InstanceBinding ib = app.Create.NewInstanceBinding(cats);
                            if (!doc.ParameterBindings.Insert(extDef, ib, GroupTypeId.IdentityData))
                            {
                                if (!doc.ParameterBindings.Insert(extDef, ib))
                                {
                                    throw new InvalidOperationException("無法綁定共用參數「" + extDef.Name + "」至 Areas。");
                                }
                            }
                            logs.Add("[CREATE] 已綁定共用參數「" + extDef.Name + "」（識別資料 → Areas）。");
                            boundCount++;
                        }
                    }
                }

                if (boundCount == 0)
                {
                    logs.Add("[INFO] 6 項建照面積共用參數皆已就緒。");
                }
            }
            finally
            {
                app.SharedParametersFilename = originalFile ?? "";
            }
        }

        private static string EnsureUniqueViewName(Document doc, ViewType viewType, string desiredName)
        {
            HashSet<string> used = new HashSet<string>(
                new FilteredElementCollector(doc)
                    .OfClass(typeof(View))
                    .Cast<View>()
                    .Where(v => !v.IsTemplate && v.ViewType == viewType)
                    .Select(v => v.Name ?? ""),
                StringComparer.OrdinalIgnoreCase);

            if (!used.Contains(desiredName)) return desiredName;
            for (int i = 2; i < 100; i++)
            {
                string cand = desiredName + " (" + i + ")";
                if (!used.Contains(cand)) return cand;
            }
            return desiredName + "_" + Guid.NewGuid().ToString("N").Substring(0, 4);
        }

        private static void CreateMissingAreaPlansStep(Document doc, AreaScheme scheme, AreaSetupExecutionOptions opts, List<string> logs)
        {
            List<ViewPlan> existingViews = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == scheme.Id)
                .ToList();

            HashSet<long> coveredLevels = new HashSet<long>(
                existingViews.Where(vp => vp.GenLevel != null).Select(vp => vp.GenLevel.Id.GetIdVal()));

            HashSet<long> selectedSet = (opts.SelectedMissingLevelIds != null && opts.SelectedMissingLevelIds.Count > 0)
                ? new HashSet<long>(opts.SelectedMissingLevelIds)
                : null;

            List<Level> targetLevels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .Where(lv => !coveredLevels.Contains(lv.Id.GetIdVal()) &&
                             (selectedSet == null || selectedSet.Contains(lv.Id.GetIdVal())))
                .OrderBy(lv => lv.Elevation)
                .ToList();

            if (targetLevels.Count == 0)
            {
                logs.Add("[OK] 所有指定樓層皆已有建照面積平面視圖。");
                return;
            }

            int scale = opts.DefaultViewScale > 0 ? opts.DefaultViewScale : 200;
            int created = 0;
            foreach (Level lv in targetLevels)
            {
                ViewPlan vp = ViewPlan.CreateAreaPlan(doc, scheme.Id, lv.Id);
                if (vp == null) continue;
                string safeName = EnsureUniqueViewName(doc, ViewType.AreaPlan, (lv.Name ?? "Level") + " 建照面積圖");
                try { vp.Name = safeName; } catch { }
                try { vp.Scale = scale; } catch { }
                created++;
            }
            logs.Add("[CREATE] 已批次建立 " + created + " 張「" + scheme.Name + "」平面視圖（比例 1:" + scale + "）。");
        }

        private static void WriteStringParamIfAvailable(Element el, string paramName, string value, bool overwrite)
        {
            if (el == null || string.IsNullOrWhiteSpace(paramName) || value == null) return;
            Parameter p = el.LookupParameter(paramName);
            if (p == null || p.IsReadOnly || p.StorageType != StorageType.String) return;
            string cur = p.AsString();
            if (!overwrite && !string.IsNullOrWhiteSpace(cur)) return;
            try { p.Set(value); } catch { }
        }

        private static void WriteAreaParametersStep(
            Document doc,
            AreaScheme targetScheme,
            AreaCalculationRules rules,
            bool overwriteCodes,
            List<string> logs)
        {
            List<Area> placedAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .Where(a => a.AreaScheme != null && a.AreaScheme.Id == targetScheme.Id && a.Location != null && a.Area > 0.0)
                .OrderBy(a => a.Level != null ? a.Level.Elevation : 0.0)
                .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (placedAreas.Count == 0)
            {
                logs.Add("[INFO] 目標面積方案內尚無有效封閉 Area，略過算式與編號寫入。");
                return;
            }

            AreaParameterAliases aliases = rules.ParameterAliases ?? new AreaParameterAliases();
            SpatialElementBoundaryOptions bOpts = new SpatialElementBoundaryOptions
            {
                SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Center
            };

            Dictionary<string, int> seqByLevelPrefix = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int updatedCount = 0;

            foreach (Area a in placedAreas)
            {
                string lvlName = a.Level != null ? a.Level.Name : "未指定樓層";
                string explicitCat = AreaCalculationAuditEngine.ReadFirstParamString(a, aliases.Category);
                string cmt = a.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() ?? "";
                string catKey = rules.ResolveExplicitCategoryKey(explicitCat);
                if (catKey == null)
                {
                    catKey = rules.InferCategoryKeyFromText(a.Name, cmt, lvlName);
                }

                if (catKey != "UNKNOWN" && rules.CategoryDefinitions.TryGetValue(catKey, out AreaCategoryDefinition def) && def != null)
                {
                    WriteStringParamIfAvailable(a, "執照面積分類", def.CanonicalName, false);
                    WriteStringParamIfAvailable(a, "容積計入狀態", def.FarStatusLabel, false);
                    WriteStringParamIfAvailable(a, "免計法條代碼", def.CodeArticle, false);
                }

                string prefix = rules.GetCategoryCodePrefix(catKey);
                string seqKey = lvlName + "|" + prefix;
                int nextSeq = (seqByLevelPrefix.TryGetValue(seqKey, out int sc) ? sc : 0) + 1;
                seqByLevelPrefix[seqKey] = nextSeq;

                string existingCode = AreaCalculationAuditEngine.ReadFirstParamString(a, aliases.FormulaCode);
                string assignedCode = (!overwriteCodes && !string.IsNullOrWhiteSpace(existingCode))
                    ? existingCode
                    : (prefix + "-" + AreaCalculationRules.NormalizeShortFloorToken(lvlName) + "-" + nextSeq.ToString("D2", CultureInfo.InvariantCulture));

                WriteStringParamIfAvailable(a, "面積算式編號", assignedCode, overwriteCodes);

                PermitAreaSnapshot snap = new PermitAreaSnapshot
                {
                    ElementId = a.Id.GetIdVal(),
                    Name = a.Name ?? "",
                    Level = lvlName,
                    Building = AreaCalculationAuditEngine.ReadFirstParamString(a, aliases.Building),
                    ExplicitCategory = explicitCat,
                    Comments = cmt,
                    AreaSqm = RevitCompat.SqFtToSqm(a.Area),
                    FormulaCode = assignedCode,
                    BoundaryLoops = AreaCalculationAuditEngine.ExtractBoundaryLoops(a, bOpts)
                };

                PermitFormulaItem fi = PermitAreaFormulaEngine.BuildPermitFormulaItem(snap, catKey, assignedCode, rules);
                WriteStringParamIfAvailable(a, "建照計算式", fi.GeometricFormula, true);
                updatedCount++;
            }

            logs.Add("[UPDATE] 已重算並回寫 " + updatedCount + " 筆 Area 之幾何「建照計算式」與「面積算式編號」。");
        }

        private static FamilySymbol EnsurePermitAreaTagStep(Document doc, bool allowCreate, List<string> logs)
        {
            List<FamilySymbol> tagSymbols = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_AreaTags)
                .WhereElementIsElementType()
                .OfType<FamilySymbol>()
                .ToList();

            if (tagSymbols.Count == 0)
            {
                logs.Add("[WARN] 模型尚未載入任何「區域標籤 (OST_AreaTags)」族群，無法建立或放置建照標籤。");
                return null;
            }

            FamilySymbol existing = tagSymbols.FirstOrDefault(fs =>
                string.Equals(fs.Name, "建照面積算式標籤", StringComparison.OrdinalIgnoreCase) ||
                (fs.Name ?? "").IndexOf("建照面積", StringComparison.OrdinalIgnoreCase) >= 0);

            if (existing != null)
            {
                if (!existing.IsActive) existing.Activate();
                logs.Add("[OK] 標籤「" + existing.FamilyName + ": " + existing.Name + "」已就緒。");
                return existing;
            }

            if (!allowCreate) return tagSymbols[0];

            FamilySymbol baseSym = tagSymbols[0];
            FamilySymbol newSym = baseSym.Duplicate("建照面積算式標籤") as FamilySymbol;
            if (newSym != null)
            {
                if (!newSym.IsActive) newSym.Activate();
                foreach (string showParam in new[] { "Name", "名稱", "Show Name", "Area", "面積", "Show Area" })
                {
                    Parameter p = newSym.LookupParameter(showParam);
                    if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Integer)
                    {
                        try { p.Set(1); } catch { }
                    }
                }
                logs.Add("[CREATE] 已自「" + baseSym.FamilyName + ": " + baseSym.Name + "」複製建立「建照面積算式標籤」。");
                return newSym;
            }
            return baseSym;
        }

        private static void AutoPlaceMissingAreaTagsStep(Document doc, AreaScheme targetScheme, FamilySymbol tagSym, List<string> logs)
        {
            List<ViewPlan> views = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == targetScheme.Id)
                .ToList();

            if (views.Count == 0) return;

            Dictionary<long, HashSet<long>> taggedByView = new Dictionary<long, HashSet<long>>();
            foreach (AreaTag t in new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_AreaTags)
                .WhereElementIsNotElementType()
                .OfType<AreaTag>())
            {
                if (t.Area == null || t.OwnerViewId == null) continue;
                long vid = t.OwnerViewId.GetIdVal();
                if (!taggedByView.TryGetValue(vid, out HashSet<long> set))
                {
                    set = new HashSet<long>();
                    taggedByView[vid] = set;
                }
                set.Add(t.Area.Id.GetIdVal());
            }

            List<Area> placedAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .Where(a => a.AreaScheme != null && a.AreaScheme.Id == targetScheme.Id && a.Location != null && a.Area > 0.0)
                .ToList();

            int createdTags = 0;
            foreach (ViewPlan vp in views)
            {
                if (vp.GenLevel == null) continue;
                long vid = vp.Id.GetIdVal();
                long lid = vp.GenLevel.Id.GetIdVal();
                taggedByView.TryGetValue(vid, out HashSet<long> already);

                foreach (Area a in placedAreas)
                {
                    if (a.LevelId == null || a.LevelId.GetIdVal() != lid) continue;
                    if (already != null && already.Contains(a.Id.GetIdVal())) continue;
                    LocationPoint lp = a.Location as LocationPoint;
                    if (lp == null) continue;

                    if (vp.CropBoxActive && vp.CropBox != null)
                    {
                        BoundingBoxXYZ cb = vp.CropBox;
                        if (lp.Point.X < cb.Min.X || lp.Point.X > cb.Max.X ||
                            lp.Point.Y < cb.Min.Y || lp.Point.Y > cb.Max.Y)
                        {
                            continue;
                        }
                    }

                    try
                    {
                        AreaTag newTag = doc.Create.NewAreaTag(vp, a, new UV(lp.Point.X, lp.Point.Y));
                        if (newTag != null && tagSym != null && newTag.GetTypeId() != tagSym.Id)
                        {
                            try { newTag.ChangeTypeId(tagSym.Id); } catch { }
                        }
                        if (newTag != null) createdTags++;
                    }
                    catch { }
                }
            }

            logs.Add(createdTags > 0
                ? ("[CREATE] 已自動於各層建照面積視圖補齊 " + createdTags + " 個缺漏區域標籤。")
                : "[OK] 各層面積平面視圖皆已有完整區域標籤。");
        }

        private static void CreateSchedulesStep(
            Document doc,
            Category areasCat,
            AreaScheme targetScheme,
            List<string> logs,
            out ViewSchedule detailSched,
            out ViewSchedule summarySched)
        {
            List<ViewSchedule> allScheds = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .ToList();

            const string detailName = "建照各層面積算式明細表";
            detailSched = allScheds.FirstOrDefault(vs => string.Equals(vs.Name, detailName, StringComparison.OrdinalIgnoreCase));
            if (detailSched != null)
            {
                logs.Add("[OK] 明細表「" + detailSched.Name + "」已存在，略過重複建立。");
            }
            else
            {
                detailSched = ViewSchedule.CreateSchedule(doc, areasCat.Id, targetScheme.Id);
                detailSched.Name = detailName;
                ScheduleDefinition sd = detailSched.Definition;
                sd.IsItemized = true;
                sd.ShowGrandTotal = true;
                sd.ShowGrandTotalTitle = true;
                sd.ShowGrandTotalCount = true;
                sd.GrandTotalTitle = "全棟樓地板面積總計";

                IList<SchedulableField> avail = sd.GetSchedulableFields();
                Dictionary<string, ScheduleField> added = new Dictionary<string, ScheduleField>(StringComparer.OrdinalIgnoreCase);

                void TryAdd(string tag, bool totals, params string[] names)
                {
                    SchedulableField sf = null;
                    foreach (string n in names)
                    {
                        sf = avail.FirstOrDefault(f => string.Equals(f.GetName(doc), n, StringComparison.OrdinalIgnoreCase));
                        if (sf != null) break;
                    }
                    if (sf == null) return;
                    ScheduleField fAdded = sd.AddField(sf);
                    if (totals) fAdded.DisplayType = ScheduleFieldDisplayType.Totals;
                    added[tag] = fAdded;
                }

                TryAdd("building", false, "建照面積棟別");
                TryAdd("level", false, "樓層", "Level");
                TryAdd("category", false, "執照面積分類");
                TryAdd("code", false, "面積算式編號", "編號", "Number");
                TryAdd("name", false, "名稱", "Name");
                TryAdd("formula", false, "建照計算式");
                TryAdd("area", true, "面積", "Area");
                TryAdd("farStatus", false, "容積計入狀態");
                TryAdd("article", false, "免計法條代碼");

                foreach (string sk in new[] { "building", "level", "category", "code" })
                {
                    if (!added.TryGetValue(sk, out ScheduleField sf) || !sd.CanSortByField(sf.FieldId)) continue;
                    ScheduleSortGroupField sfg = new ScheduleSortGroupField(sf.FieldId, ScheduleSortOrder.Ascending);
                    if (sk == "building" || sk == "level")
                    {
                        sfg.ShowHeader = true;
                        sfg.ShowFooter = true;
                        sfg.ShowFooterTitle = true;
                        sfg.ShowFooterCount = true;
                    }
                    sd.AddSortGroupField(sfg);
                }
                logs.Add("[CREATE] 已建立 4 層排序明細表「" + detailName + "」。");
            }

            const string summaryName = "建照容積與免計彙總明細表";
            summarySched = allScheds.FirstOrDefault(vs => string.Equals(vs.Name, summaryName, StringComparison.OrdinalIgnoreCase));
            if (summarySched != null)
            {
                logs.Add("[OK] 明細表「" + summarySched.Name + "」已存在，略過重複建立。");
            }
            else
            {
                summarySched = ViewSchedule.CreateSchedule(doc, areasCat.Id, targetScheme.Id);
                summarySched.Name = summaryName;
                ScheduleDefinition sd2 = summarySched.Definition;
                sd2.IsItemized = false;
                sd2.ShowGrandTotal = true;
                sd2.ShowGrandTotalTitle = true;
                sd2.ShowGrandTotalCount = true;
                sd2.GrandTotalTitle = "各類面積總計";

                IList<SchedulableField> avail2 = sd2.GetSchedulableFields();
                Dictionary<string, ScheduleField> added2 = new Dictionary<string, ScheduleField>(StringComparer.OrdinalIgnoreCase);

                void TryAdd2(string tag, bool totals, params string[] names)
                {
                    SchedulableField sf = null;
                    foreach (string n in names)
                    {
                        sf = avail2.FirstOrDefault(f => string.Equals(f.GetName(doc), n, StringComparison.OrdinalIgnoreCase));
                        if (sf != null) break;
                    }
                    if (sf == null) return;
                    ScheduleField fAdded = sd2.AddField(sf);
                    if (totals) fAdded.DisplayType = ScheduleFieldDisplayType.Totals;
                    added2[tag] = fAdded;
                }

                TryAdd2("farStatus", false, "容積計入狀態");
                TryAdd2("category", false, "執照面積分類");
                TryAdd2("article", false, "免計法條代碼");
                TryAdd2("area", true, "面積", "Area");

                foreach (string sk in new[] { "farStatus", "category" })
                {
                    if (!added2.TryGetValue(sk, out ScheduleField sf) || !sd2.CanSortByField(sf.FieldId)) continue;
                    ScheduleSortGroupField sfg = new ScheduleSortGroupField(sf.FieldId, ScheduleSortOrder.Ascending)
                    {
                        ShowHeader = sk == "farStatus",
                        ShowFooter = true,
                        ShowFooterTitle = true
                    };
                    sd2.AddSortGroupField(sfg);
                }
                logs.Add("[CREATE] 已建立彙總明細表「" + summaryName + "」。");
            }
        }

        private static FillPatternElement EnsureDraftingPattern(Document doc, IEnumerable<string> preferredNames, string fallbackKind, List<string> logs)
        {
            List<FillPatternElement> draftingPatterns = new FilteredElementCollector(doc)
                .OfClass(typeof(FillPatternElement))
                .Cast<FillPatternElement>()
                .Where(fpe =>
                {
                    FillPattern fp = fpe.GetFillPattern();
                    return fp != null && fp.Target == FillPatternTarget.Drafting;
                })
                .ToList();

            if (fallbackKind == "SOLID")
            {
                FillPatternElement solid = draftingPatterns.FirstOrDefault(fpe => fpe.GetFillPattern().IsSolidFill);
                if (solid != null) return solid;
                FillPattern solidFp = new FillPattern("單色填滿", FillPatternTarget.Drafting, FillPatternHostOrientation.ToView);
                solidFp.SetFillGrids(new List<FillGrid> { new FillGrid() });
                return FillPatternElement.Create(doc, solidFp);
            }

            if (preferredNames != null)
            {
                foreach (string pn in preferredNames)
                {
                    if (string.IsNullOrWhiteSpace(pn)) continue;
                    string clean = pn.Replace("<", "").Replace(">", "").Trim();
                    FillPatternElement hit = draftingPatterns.FirstOrDefault(fpe =>
                        string.Equals(fpe.Name, pn, StringComparison.OrdinalIgnoreCase) ||
                        (fpe.Name ?? "").IndexOf(clean, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (hit != null) return hit;
                }
            }

            double step3 = RevitCompat.MmToFeet(3.0);
            string createName;
            List<FillGrid> grids = new List<FillGrid>();

            switch (fallbackKind)
            {
                case "DIAG_DOWN":
                    createName = "對角向下 3mm";
                    grids.Add(new FillGrid(-Math.PI / 4.0, step3));
                    break;
                case "HORIZ":
                    createName = "水平線 3mm";
                    grids.Add(new FillGrid(0.0, step3));
                    break;
                case "CROSS3":
                    createName = "對角交叉填充線 3mm";
                    grids.Add(new FillGrid(Math.PI / 4.0, step3));
                    grids.Add(new FillGrid(-Math.PI / 4.0, step3));
                    break;
                case "GRID":
                    createName = "交叉線 3mm";
                    grids.Add(new FillGrid(0.0, step3));
                    grids.Add(new FillGrid(Math.PI / 2.0, step3));
                    break;
                default:
                    createName = "對角向上 3mm";
                    grids.Add(new FillGrid(Math.PI / 4.0, step3));
                    break;
            }

            FillPatternElement existing = draftingPatterns.FirstOrDefault(fpe =>
                string.Equals(fpe.Name, createName, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing;

            FillPattern fpNew = new FillPattern(createName, FillPatternTarget.Drafting, FillPatternHostOrientation.ToView);
            fpNew.SetFillGrids(grids);
            FillPatternElement created = FillPatternElement.Create(doc, fpNew);
            logs.Add("[CREATE] 已建立製圖填滿樣式「" + created.Name + "」。");
            return created;
        }

        private static Color GetCategoryColor(AreaCalculationRules rules, string key, byte r, byte g, byte b)
        {
            if (rules != null && rules.CategoryDefinitions != null &&
                rules.CategoryDefinitions.TryGetValue(key, out AreaCategoryDefinition def) &&
                def != null && def.Rgb != null && def.Rgb.Count == 3)
            {
                return new Color(
                    (byte)Math.Max(0, Math.Min(255, def.Rgb[0])),
                    (byte)Math.Max(0, Math.Min(255, def.Rgb[1])),
                    (byte)Math.Max(0, Math.Min(255, def.Rgb[2])));
            }
            return new Color(r, g, b);
        }

        private static readonly string[] LegendCategoryKeys = new[]
        {
            "FAR_COUNTED",
            "EXEMPT_15_MEP",
            "EXEMPT_15_STAIR",
            "EXEMPT_15_COMMITTEE",
            "EXEMPT_BALCONY",
            "EXEMPT_PENTHOUSE",
            "EXEMPT_BASEMENT_PARKING",
            "NON_FLOOR_VOID"
        };

        private static string FallbackPatternKindForKey(string key)
        {
            switch (key)
            {
                case "FAR_COUNTED": return "SOLID";
                case "EXEMPT_15_MEP": return "DIAG_UP";
                case "EXEMPT_15_STAIR": return "DIAG_DOWN";
                case "EXEMPT_15_COMMITTEE": return "HORIZ";
                case "EXEMPT_BALCONY": return "CROSS3";
                case "EXEMPT_PENTHOUSE": return "GRID";
                case "EXEMPT_BASEMENT_PARKING": return "DIAG_UP";
                default: return "HORIZ";
            }
        }

        private static ColorFillScheme ConfigureColorFillStep(
            Document doc,
            Category areasCat,
            AreaScheme targetScheme,
            AreaCalculationRules rules,
            bool applyToViews,
            List<string> logs)
        {
            List<ColorFillScheme> candidates = new FilteredElementCollector(doc)
                .OfClass(typeof(ColorFillScheme))
                .Cast<ColorFillScheme>()
                .Where(cf => cf.AreaSchemeId == targetScheme.Id)
                .ToList();

            if (candidates.Count == 0)
            {
                logs.Add("[WARN] 找不到可複製之面積配色方案，請先建立至少一張「" + targetScheme.Name + "」平面視圖。");
                return null;
            }

            const string stdTitle = "建照面積標準配色";
            ColorFillScheme scheme = candidates.FirstOrDefault(cf =>
                string.Equals(cf.Title, stdTitle, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cf.Name, stdTitle, StringComparison.OrdinalIgnoreCase));

            if (scheme == null)
            {
                ElementId dupId = candidates[0].Duplicate(stdTitle);
                scheme = doc.GetElement(dupId) as ColorFillScheme;
                if (scheme != null)
                {
                    scheme.Title = stdTitle;
                    logs.Add("[CREATE] 已建立配色方案「" + stdTitle + "」。");
                }
            }
            if (scheme == null) return null;

            ElementId catParamId = SharedParameterElement.Lookup(doc, GuidCategory)?.Id;
            if (catParamId == null || !scheme.IsValidParameterDefinitionId(catParamId))
            {
                foreach (ElementId pid in scheme.GetSupportedParameterIds())
                {
                    Element pe = doc.GetElement(pid);
                    if (pe != null && string.Equals(pe.Name, "執照面積分類", StringComparison.OrdinalIgnoreCase))
                    {
                        catParamId = pid;
                        break;
                    }
                }
            }

            if (catParamId == null || !scheme.IsValidParameterDefinitionId(catParamId))
            {
                logs.Add("[WARN] 配色方案無法切換至「執照面積分類」參數，請先確認參數已綁定至 Areas。");
                return scheme;
            }

            if (scheme.ParameterDefinition != catParamId)
            {
                scheme.ParameterDefinition = catParamId;
                logs.Add("[UPDATE] 已將配色方案分色參數設定為「執照面積分類」。");
            }

            IList<ColorFillSchemeEntry> entries = scheme.GetEntries();
            int touched = 0;
            foreach (string key in LegendCategoryKeys)
            {
                string label = rules.GetCategoryCanonicalName(key);
                IEnumerable<string> patNames = rules.CategoryDefinitions.TryGetValue(key, out AreaCategoryDefinition def) ? def?.FillPatternNames : null;
                FillPatternElement pat = EnsureDraftingPattern(doc, patNames, FallbackPatternKindForKey(key), logs);
                Color col = GetCategoryColor(rules, key, 186, 230, 253);

                ColorFillSchemeEntry existingEntry = entries.FirstOrDefault(e =>
                    e.StorageType == StorageType.String &&
                    string.Equals(e.GetStringValue(), label, StringComparison.OrdinalIgnoreCase));

                if (existingEntry != null)
                {
                    existingEntry.Caption = label;
                    existingEntry.Color = col;
                    if (pat != null) existingEntry.FillPatternId = pat.Id;
                    existingEntry.IsVisible = true;
                    if (scheme.CanUpdateEntry(existingEntry))
                    {
                        scheme.UpdateEntry(existingEntry);
                        touched++;
                    }
                }
                else
                {
                    ColorFillSchemeEntry entry = new ColorFillSchemeEntry(StorageType.String);
                    entry.SetStringValue(label);
                    entry.Caption = label;
                    entry.Color = col;
                    if (pat != null) entry.FillPatternId = pat.Id;
                    entry.IsVisible = true;
                    if (scheme.IsEntryConsistentWithScheme(entry) == EntryAndSchemeConsistency.Consistent)
                    {
                        scheme.AddEntry(entry);
                        touched++;
                    }
                }
            }
            logs.Add("[OK] 已設定「" + stdTitle + "」8 類建照面積分色項目（同步 " + touched + " 類）。");

            if (applyToViews)
            {
                List<ViewPlan> plans = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewPlan))
                    .Cast<ViewPlan>()
                    .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == targetScheme.Id)
                    .ToList();

                int applied = 0;
                foreach (ViewPlan vp in plans)
                {
                    try
                    {
                        if (vp.CanApplyColorFillScheme(areasCat.Id, scheme.Id))
                        {
                            vp.SetColorFillSchemeId(areasCat.Id, scheme.Id);
                            applied++;
                        }
                    }
                    catch { }
                }
                logs.Add("[OK] 已將標準配色套用至 " + applied + " / " + plans.Count + " 張面積平面視圖。");
            }

            return scheme;
        }

        private static void CreateOrUpdateViewTemplateStep(
            Document doc,
            Category areasCat,
            AreaScheme targetScheme,
            ColorFillScheme configuredColor,
            AreaSetupExecutionOptions opts,
            List<string> logs)
        {
            List<ViewPlan> allAreaPlans = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => vp.ViewType == ViewType.AreaPlan)
                .ToList();

            ViewPlan tmpl = allAreaPlans.FirstOrDefault(vp =>
                vp.IsTemplate &&
                ((vp.Name ?? "").IndexOf("執照面積", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 (vp.Name ?? "").IndexOf("建照面積", StringComparison.OrdinalIgnoreCase) >= 0));

            List<ViewPlan> schemeViews = allAreaPlans
                .Where(vp => !vp.IsTemplate && vp.AreaScheme != null && vp.AreaScheme.Id == targetScheme.Id)
                .ToList();

            if (tmpl == null)
            {
                ViewPlan seed = schemeViews.FirstOrDefault();
                if (seed == null)
                {
                    logs.Add("[SKIP] 模型尚無「" + targetScheme.Name + "」平面視圖，無法建立視圖樣板。");
                    return;
                }
                tmpl = seed.CreateViewTemplate() as ViewPlan;
                if (tmpl == null) return;
                try { tmpl.Name = "執照面積計算圖"; } catch { }
                logs.Add("[CREATE] 已建立標準視圖樣板「" + tmpl.Name + "」。");
            }
            else
            {
                logs.Add("[UPDATE] 已更新既有視圖樣板「" + tmpl.Name + "」。");
            }

            try { tmpl.DisplayStyle = DisplayStyle.HLR; } catch { }
            try { tmpl.DetailLevel = ViewDetailLevel.Coarse; } catch { }

            if (opts.HideBoundaryLinesInTemplate)
            {
                try
                {
                    Category areaLinesCat = doc.Settings.Categories.get_Item(BuiltInCategory.OST_AreaSchemeLines);
                    if (areaLinesCat != null && tmpl.CanCategoryBeHidden(areaLinesCat.Id))
                    {
                        tmpl.SetCategoryHidden(areaLinesCat.Id, true);
                        logs.Add("[OK] 樣板已設定隱藏〈區域邊界〉，確保正式執照圖整潔。");
                    }
                }
                catch { }
            }

            if (configuredColor != null)
            {
                try
                {
                    if (tmpl.CanApplyColorFillScheme(areasCat.Id, configuredColor.Id))
                    {
                        tmpl.SetColorFillSchemeId(areasCat.Id, configuredColor.Id);
                    }
                }
                catch { }
            }

            try
            {
                ICollection<ElementId> allParamIds = tmpl.GetTemplateParameterIds();
                List<ElementId> nonControlled = new List<ElementId>(tmpl.GetNonControlledTemplateParameterIds() ?? new List<ElementId>());
                foreach (BuiltInParameter bip in new[]
                {
                    BuiltInParameter.VIEW_SCALE_PULLDOWN_METRIC,
                    BuiltInParameter.VIEW_SCALE,
                    BuiltInParameter.PLAN_VIEW_NORTH,
                    BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP
                })
                {
                    ElementId pid = RevitCompat.ToElementId((int)bip);
                    if (allParamIds.Contains(pid) && !nonControlled.Contains(pid))
                    {
                        nonControlled.Add(pid);
                    }
                }
                tmpl.SetNonControlledTemplateParameterIds(nonControlled);
            }
            catch { }

            if (opts.ApplyTemplateToAreaViews && schemeViews.Count > 0)
            {
                int assigned = 0;
                foreach (ViewPlan vp in schemeViews)
                {
                    if (vp.ViewTemplateId == null || vp.ViewTemplateId == ElementId.InvalidElementId)
                    {
                        try
                        {
                            vp.ViewTemplateId = tmpl.Id;
                            assigned++;
                        }
                        catch { }
                    }
                }
                if (assigned > 0)
                {
                    logs.Add("[OK] 已將樣板「" + tmpl.Name + "」套用至 " + assigned + " 張未套用樣板之面積平面視圖。");
                }
            }
        }

        private static TextNoteType ResolvePreferredTextNoteType(Document doc, double targetPaperMm)
        {
            List<TextNoteType> types = new FilteredElementCollector(doc)
                .OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>()
                .ToList();
            if (types.Count == 0) return null;

            TextNoteType best = types[0];
            double bestDiff = double.MaxValue;
            foreach (TextNoteType t in types)
            {
                Parameter p = t.get_Parameter(BuiltInParameter.TEXT_SIZE);
                if (p == null) continue;
                double mm = RevitCompat.FeetToMm(p.AsDouble());
                double diff = Math.Abs(mm - targetPaperMm);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = t;
                }
            }
            return best;
        }

        private static View GetOrCreateLegendOrDraftingView(Document doc, string viewName, bool clearExistingContent, out bool skippedExisting, List<string> logs)
        {
            List<View> views = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate && (v.ViewType == ViewType.Legend || v.ViewType == ViewType.DraftingView))
                .ToList();

            View existing = views.FirstOrDefault(v => string.Equals(v.Name, viewName, StringComparison.OrdinalIgnoreCase));
            skippedExisting = false;

            if (existing != null)
            {
                if (!clearExistingContent)
                {
                    skippedExisting = true;
                    return existing;
                }
                ClearSafeViewAnnotations(doc, existing);
                return existing;
            }

            View baseLegend = views.FirstOrDefault(v => v.ViewType == ViewType.Legend);
            if (baseLegend != null)
            {
                ElementId dupId = baseLegend.Duplicate(ViewDuplicateOption.Duplicate);
                View created = doc.GetElement(dupId) as View;
                if (created != null)
                {
                    created.Name = viewName;
                    ClearSafeViewAnnotations(doc, created);
                    logs.Add("[CREATE] 已建立純 Revit 圖例視圖（Legend）：「" + viewName + "」。");
                    return created;
                }
            }

            ViewFamilyType draftingVft = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(vft => vft.ViewFamily == ViewFamily.Drafting);
            if (draftingVft == null)
            {
                throw new InvalidOperationException("找不到可建立圖例視圖之 Legend 或 DraftingView 類型。");
            }

            ViewDrafting dv = ViewDrafting.Create(doc, draftingVft.Id);
            dv.Name = viewName;
            logs.Add("[INFO] 模型尚無既有 Legend，已建立製圖視圖「" + viewName + "」。");
            return dv;
        }

        private static void ClearSafeViewAnnotations(Document doc, View view)
        {
            if (doc == null || view == null) return;
            List<ElementId> toDelete = new List<ElementId>();
            foreach (Element el in new FilteredElementCollector(doc, view.Id).WhereElementIsNotElementType())
            {
                if (el is TextNote || el is FilledRegion || el is CurveElement || el is Dimension || el is FamilyInstance)
                {
                    toDelete.Add(el.Id);
                }
            }
            if (toDelete.Count > 0)
            {
                try { doc.Delete(toDelete); } catch { }
            }
        }

        private static FilledRegionType EnsureLegendFilledRegionType(Document doc, string typeName, FillPatternElement pattern, Color color)
        {
            List<FilledRegionType> allTypes = new FilteredElementCollector(doc)
                .OfClass(typeof(FilledRegionType))
                .Cast<FilledRegionType>()
                .ToList();

            FilledRegionType frType = allTypes.FirstOrDefault(t => string.Equals(t.Name, typeName, StringComparison.OrdinalIgnoreCase));
            if (frType == null && allTypes.Count > 0)
            {
                frType = allTypes[0].Duplicate(typeName) as FilledRegionType;
            }
            if (frType == null) return null;

            if (pattern != null) frType.ForegroundPatternId = pattern.Id;
            if (color != null) frType.ForegroundPatternColor = color;
            try { frType.IsMasking = false; } catch { }
            return frType;
        }

        private static View CreatePureLegendViewStep(Document doc, AreaCalculationRules rules, bool overwriteContent, List<string> logs)
        {
            const string legendName = "建照面積圖例 標示";
            View targetView = GetOrCreateLegendOrDraftingView(doc, legendName, overwriteContent, out bool skipped, logs);
            if (targetView == null) return null;
            if (skipped)
            {
                logs.Add("[OK] 圖例視圖「" + legendName + "」已存在，略過覆寫。");
                return targetView;
            }

            try { targetView.Scale = 100; } catch { }
            TextNoteType txtType = ResolvePreferredTextNoteType(doc, 2.5);
            double wFeet = RevitCompat.MmToFeet(2000.0);
            double hFeet = RevitCompat.MmToFeet(1000.0);
            double stepY = RevitCompat.MmToFeet(1500.0);
            double textX = RevitCompat.MmToFeet(2500.0);

            for (int i = 0; i < LegendCategoryKeys.Length; i++)
            {
                string key = LegendCategoryKeys[i];
                string cname = rules.GetCategoryCanonicalName(key);
                string art = rules.GetCategoryArticle(key);
                IEnumerable<string> patNames = rules.CategoryDefinitions.TryGetValue(key, out AreaCategoryDefinition def) ? def?.FillPatternNames : null;
                FillPatternElement pat = EnsureDraftingPattern(doc, patNames, FallbackPatternKindForKey(key), logs);
                Color col = GetCategoryColor(rules, key, 186, 230, 253);

                double yTop = -i * stepY;
                double yBot = yTop - hFeet;
                FilledRegionType frType = EnsureLegendFilledRegionType(doc, "建照面積圖例_" + key, pat, col);
                if (frType != null)
                {
                    XYZ p0 = new XYZ(0, yBot, 0);
                    XYZ p1 = new XYZ(wFeet, yBot, 0);
                    XYZ p2 = new XYZ(wFeet, yTop, 0);
                    XYZ p3 = new XYZ(0, yTop, 0);
                    CurveLoop loop = new CurveLoop();
                    loop.Append(Line.CreateBound(p0, p1));
                    loop.Append(Line.CreateBound(p1, p2));
                    loop.Append(Line.CreateBound(p2, p3));
                    loop.Append(Line.CreateBound(p3, p0));
                    FilledRegion.Create(doc, frType.Id, targetView.Id, new List<CurveLoop> { loop });
                }

                if (txtType != null)
                {
                    TextNoteOptions tnOpts = new TextNoteOptions
                    {
                        TypeId = txtType.Id,
                        HorizontalAlignment = HorizontalTextAlignment.Left
                    };
                    string label = (i + 1) + ". " + cname + (string.IsNullOrEmpty(art) ? "" : ("（" + art + "）"));
                    TextNote.Create(doc, targetView.Id, new XYZ(textX, yTop - RevitCompat.MmToFeet(220.0), 0), label, tnOpts);
                }
            }

            logs.Add("[OK] 已繪製「" + legendName + "」8 類建照面積 2:1 標準色塊圖例。");
            return targetView;
        }

        private static View CreateSummaryFormulaViewStep(
            Document doc,
            PermitAuditResult liveAudit,
            AreaCalculationRules rules,
            string style,
            List<string> logs)
        {
            const string viewName = "建照面積法規與計算式總表";
            View targetView = GetOrCreateLegendOrDraftingView(doc, viewName, true, out _, logs);
            if (targetView == null) return null;

            try { targetView.Scale = 100; } catch { }
            TextNoteType txtType = ResolvePreferredTextNoteType(doc, 2.5);
            if (txtType == null)
            {
                logs.Add("[WARN] 找不到 TextNoteType，無法寫入「" + viewName + "」。");
                return targetView;
            }

            List<string> blocks = PermitAreaFormulaEngine.BuildPermitSummaryViewBlocks(liveAudit, rules, style);
            double colStepFeet = RevitCompat.MmToFeet(19500.0);
            double paperWidthFeet = RevitCompat.MmToFeet(180.0);

            TextNoteOptions tnOpts = new TextNoteOptions
            {
                TypeId = txtType.Id,
                HorizontalAlignment = HorizontalTextAlignment.Left
            };

            for (int i = 0; i < blocks.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(blocks[i])) continue;
                XYZ pos = new XYZ(i * colStepFeet, 0, 0);
                TextNote.Create(doc, targetView.Id, pos, paperWidthFeet, blocks[i], tnOpts);
            }

            logs.Add("[CREATE] 已於「" + viewName + "」寫入 " + blocks.Count + " 欄法規檢討總表與分層計算式。");
            return targetView;
        }

        private static void WriteFloorFormulaTextNotesStep(
            Document doc,
            AreaScheme targetScheme,
            PermitAuditResult liveAudit,
            AreaCalculationRules rules,
            string style,
            List<string> logs)
        {
            if (liveAudit == null || liveAudit.FormulaItems == null || liveAudit.FormulaItems.Count == 0)
            {
                logs.Add("[INFO] 目前尚無有效封閉建照 Area，略過各層平面計算式註解寫入。");
                return;
            }

            TextNoteType txtType = ResolvePreferredTextNoteType(doc, 2.5);
            if (txtType == null) return;

            List<ViewPlan> plans = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan && vp.AreaScheme != null && vp.AreaScheme.Id == targetScheme.Id)
                .ToList();

            List<Area> placedAreas = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Areas)
                .WhereElementIsNotElementType()
                .OfType<Area>()
                .Where(a => a.AreaScheme != null && a.AreaScheme.Id == targetScheme.Id && a.Location != null && a.Area > 0.0)
                .ToList();

            Dictionary<long, PermitFormulaItem> fiById = new Dictionary<long, PermitFormulaItem>();
            foreach (PermitFormulaItem fi in liveAudit.FormulaItems)
            {
                if (fi.ElementId > 0) fiById[fi.ElementId] = fi;
            }

            List<TextNote> allNotes = new FilteredElementCollector(doc).OfClass(typeof(TextNote)).Cast<TextNote>().ToList();
            int created = 0;
            int updated = 0;

            foreach (ViewPlan vp in plans)
            {
                if (vp.GenLevel == null) continue;
                long lvlId = vp.GenLevel.Id.GetIdVal();
                List<Area> lvlAreas = placedAreas.Where(a => a.LevelId != null && a.LevelId.GetIdVal() == lvlId).ToList();
                if (lvlAreas.Count == 0) continue;

                List<Area> viewAreas = lvlAreas;
                if (vp.CropBoxActive && vp.CropBox != null)
                {
                    BoundingBoxXYZ cb = vp.CropBox;
                    List<Area> cropped = lvlAreas.Where(a =>
                    {
                        LocationPoint lp = a.Location as LocationPoint;
                        if (lp == null) return false;
                        return lp.Point.X >= cb.Min.X && lp.Point.X <= cb.Max.X &&
                               lp.Point.Y >= cb.Min.Y && lp.Point.Y <= cb.Max.Y;
                    }).ToList();
                    if (cropped.Count > 0) viewAreas = cropped;
                }

                List<PermitFormulaItem> viewItems = new List<PermitFormulaItem>();
                foreach (Area va in viewAreas)
                {
                    if (fiById.TryGetValue(va.Id.GetIdVal(), out PermitFormulaItem fi))
                    {
                        viewItems.Add(fi);
                    }
                }
                if (viewItems.Count == 0) continue;

                string bldg = viewItems.Select(x => x.Building).FirstOrDefault(b => !string.IsNullOrWhiteSpace(b)) ?? "全區";
                string lvlName = vp.GenLevel.Name ?? "-";
                FloorAreaBreakdownRow matchingRow = liveAudit.FloorRows?.FirstOrDefault(fr =>
                    string.Equals(fr.Building, bldg, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(fr.Level, lvlName, StringComparison.OrdinalIgnoreCase))
                    ?? new FloorAreaBreakdownRow
                    {
                        Building = bldg,
                        Level = lvlName,
                        FarAreaSqm = viewItems.Where(x => x.FarBucket == "FAR").Sum(x => x.ModelAreaSqm),
                        MepExemptSqm = viewItems.Where(x => x.FarBucket == "EXEMPT_15_MEP").Sum(x => x.ModelAreaSqm),
                        StairExemptSqm = viewItems.Where(x => x.FarBucket == "EXEMPT_15_STAIR").Sum(x => x.ModelAreaSqm),
                        CommitteeExemptSqm = viewItems.Where(x => x.FarBucket == "EXEMPT_15_COMMITTEE").Sum(x => x.ModelAreaSqm),
                        BalconyAreaSqm = viewItems.Where(x => x.FarBucket == "EXEMPT_BALCONY").Sum(x => x.ModelAreaSqm),
                        PenthouseAreaSqm = viewItems.Where(x => x.FarBucket == "EXEMPT_PENTHOUSE").Sum(x => x.ModelAreaSqm),
                        BasementParkingSqm = viewItems.Where(x => x.FarBucket == "EXEMPT_BASEMENT_PARKING").Sum(x => x.ModelAreaSqm),
                        TotalFloorAreaSqm = viewItems.Where(x => x.FarBucket != "NON_FLOOR_VOID" && x.FarBucket != "BUILDING_COVERAGE" && x.FarBucket != "EXCAVATION").Sum(x => x.ModelAreaSqm),
                        EffectiveFarSqm = viewItems.Where(x => x.FarBucket == "FAR").Sum(x => x.ModelAreaSqm)
                    };

                string noteText = PermitAreaFormulaEngine.BuildFloorPermitTextNote(bldg, lvlName, matchingRow, viewItems, rules, style);
                long vid = vp.Id.GetIdVal();
                TextNote existingNote = allNotes.FirstOrDefault(tn =>
                    tn.OwnerViewId.GetIdVal() == vid &&
                    (tn.Text ?? "").TrimStart().StartsWith("【", StringComparison.Ordinal) &&
                    (tn.Text ?? "").IndexOf("建照面積檢討", StringComparison.OrdinalIgnoreCase) >= 0);

                if (existingNote != null)
                {
                    existingNote.Text = noteText;
                    updated++;
                }
                else
                {
                    double minX = double.MaxValue;
                    double minY = double.MaxValue;
                    foreach (Area va in viewAreas)
                    {
                        BoundingBoxXYZ bb = va.get_BoundingBox(vp) ?? va.get_BoundingBox(null);
                        if (bb != null)
                        {
                            if (bb.Min.X < minX) minX = bb.Min.X;
                            if (bb.Min.Y < minY) minY = bb.Min.Y;
                        }
                    }
                    if (minX == double.MaxValue) { minX = 0.0; minY = 0.0; }
                    double offsetFeet = RevitCompat.MmToFeet(Math.Max(100, vp.Scale) * 8.0);
                    XYZ pos = new XYZ(minX, minY - offsetFeet, 0);

                    TextNoteOptions tnOpts = new TextNoteOptions
                    {
                        TypeId = txtType.Id,
                        HorizontalAlignment = HorizontalTextAlignment.Left
                    };
                    TextNote.Create(doc, vp.Id, pos, noteText, tnOpts);
                    created++;
                }
            }

            logs.Add("[OK] 各層建照面積計算式 TextNote 已同步：新增 " + created + " 張、原地更新 " + updated + " 張視圖。");
        }

        private static void CreatePermitSheetStep(
            Document doc,
            AreaScheme targetScheme,
            AreaSetupExecutionOptions opts,
            View legendView,
            View summaryView,
            ViewSchedule detailSched,
            ViewSchedule summarySched,
            List<string> logs)
        {
            ElementId tbId = opts.SelectedTitleBlockId > 0
                ? RevitCompat.ToElementId(opts.SelectedTitleBlockId)
                : new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_TitleBlocks)
                    .WhereElementIsElementType()
                    .FirstElementId();

            if (tbId == null || tbId == ElementId.InvalidElementId)
            {
                logs.Add("[WARN] 模型尚無圖框族群 (TitleBlock)，無法自動建立建照面積圖紙。");
                return;
            }

            HashSet<string> usedNumbers = new HashSet<string>(
                new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewSheet))
                    .Cast<ViewSheet>()
                    .Select(vs => vs.SheetNumber ?? ""),
                StringComparer.OrdinalIgnoreCase);

            string prefix = string.IsNullOrWhiteSpace(opts.SheetNumberPrefix) ? "A1-面積" : opts.SheetNumberPrefix.Trim();
            string sheetNum = prefix + "01";
            for (int idx = 1; idx <= 99; idx++)
            {
                string cand = prefix + idx.ToString("D2", CultureInfo.InvariantCulture);
                if (!usedNumbers.Contains(cand))
                {
                    sheetNum = cand;
                    break;
                }
            }

            ViewSheet sheet = ViewSheet.Create(doc, tbId);
            sheet.SheetNumber = sheetNum;
            sheet.Name = "建照面積計算與容積檢討圖";
            doc.Regenerate();

            BoundingBoxUV outline = sheet.Outline;
            double minU = outline != null ? outline.Min.U : 0.0;
            double maxU = outline != null ? outline.Max.U : RevitCompat.MmToFeet(841.0);
            double minV = outline != null ? outline.Min.V : 0.0;
            double maxV = outline != null ? outline.Max.V : RevitCompat.MmToFeet(594.0);
            double width = Math.Max(RevitCompat.MmToFeet(500.0), maxU - minU);
            double height = Math.Max(RevitCompat.MmToFeet(400.0), maxV - minV);

            int placedCount = 0;

            if (summaryView != null && Viewport.CanAddViewToSheet(doc, sheet.Id, summaryView.Id))
            {
                Viewport.Create(doc, sheet.Id, summaryView.Id, new XYZ(minU + width * 0.25, minV + height * 0.65, 0));
                placedCount++;
            }

            if (legendView != null && Viewport.CanAddViewToSheet(doc, sheet.Id, legendView.Id))
            {
                Viewport.Create(doc, sheet.Id, legendView.Id, new XYZ(minU + width * 0.80, minV + height * 0.78, 0));
                placedCount++;
            }

            if (summarySched != null)
            {
                try
                {
                    ScheduleSheetInstance.Create(doc, sheet.Id, summarySched.Id, new XYZ(minU + width * 0.68, minV + height * 0.52, 0));
                    placedCount++;
                }
                catch { }
            }

            if (detailSched != null)
            {
                try
                {
                    ScheduleSheetInstance.Create(doc, sheet.Id, detailSched.Id, new XYZ(minU + width * 0.68, minV + height * 0.30, 0));
                    placedCount++;
                }
                catch { }
            }

            List<ViewPlan> unplacedPlans = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(vp => !vp.IsTemplate && vp.ViewType == ViewType.AreaPlan &&
                             vp.AreaScheme != null && vp.AreaScheme.Id == targetScheme.Id &&
                             Viewport.CanAddViewToSheet(doc, sheet.Id, vp.Id))
                .OrderBy(vp => vp.GenLevel != null ? vp.GenLevel.Elevation : 0.0)
                .Take(4)
                .ToList();

            double[] slotX = new[] { minU + width * 0.20, minU + width * 0.45, minU + width * 0.20, minU + width * 0.45 };
            double[] slotY = new[] { minV + height * 0.30, minV + height * 0.30, minV + height * 0.75, minV + height * 0.75 };
            for (int i = 0; i < unplacedPlans.Count; i++)
            {
                try
                {
                    Viewport.Create(doc, sheet.Id, unplacedPlans[i].Id, new XYZ(slotX[i], slotY[i], 0));
                    placedCount++;
                }
                catch { }
            }

            logs.Add("[CREATE] 已建立建照面積圖紙「" + sheet.SheetNumber + " " + sheet.Name + "」，並自動排版放置 " + placedCount + " 項視埠／圖例／明細表。");
        }
    }
}
