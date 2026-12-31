using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AreaCalculationQA.Models;

namespace AreaCalculationQA.Engine
{
    public static class AreaRuleEvaluator
    {
        public static PermitAuditResult Evaluate(
            PermitModelSnapshot snap,
            AreaCalculationRules rules,
            AreaAuditRunOptions options = null)
        {
            if (snap == null) throw new ArgumentNullException(nameof(snap));
            if (rules == null) rules = new AreaCalculationRules();

            AreaCalculationRules effRules = rules.Clone();
            if (options != null)
            {
                if (options.SiteAreaSqmOverride.HasValue) effRules.SiteConfig.SiteAreaSqm = options.SiteAreaSqmOverride.Value;
                if (options.MaxCoveragePctOverride.HasValue) effRules.SiteConfig.MaxBuildingCoveragePct = options.MaxCoveragePctOverride.Value;
                if (options.MaxFarPctOverride.HasValue) effRules.SiteConfig.MaxFarPct = options.MaxFarPctOverride.Value;
                if (options.BonusFarPctOverride.HasValue) effRules.SiteConfig.BonusFarPct = options.BonusFarPctOverride.Value;
                if (options.MaxExcavationPctOverride.HasValue) effRules.SiteConfig.MaxExcavationRatePct = options.MaxExcavationPctOverride.Value;
            }

            int dec = effRules.FormulaStandards != null ? effRules.FormulaStandards.Decimals : 2;
            SitePermitConfig site = effRules.SiteConfig ?? new SitePermitConfig();
            PermitRegulatoryLimits lim = effRules.RegulatoryLimits ?? new PermitRegulatoryLimits();

            PermitAuditResult result = new PermitAuditResult
            {
                Meta = new PermitAuditMeta
                {
                    DocumentTitle = snap.DocumentTitle ?? "RevitProject",
                    ProfileName = effRules.ProfileName ?? "建照面積規則",
                    FarSchemeName = snap.FarSchemeName ?? "",
                    CoverageSchemeName = snap.CoverageSchemeName ?? "",
                    ExcavationSchemeName = snap.ExcavationSchemeName ?? "",
                    ReferenceSchemeName = snap.ReferenceSchemeName ?? "",
                    GeneratedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                }
            };

            void AddIssue(
                string code, string grp, string sev, string article,
                string bldg, string lvl, string target, string measured, string limit,
                string msg, string sug, long viewId = -1, IEnumerable<long> elemIds = null)
            {
                List<long> ids = elemIds != null ? elemIds.Where(x => x > 0).Distinct().ToList() : new List<long>();
                string b = (bldg ?? "").Trim(); if (b == "-") b = "";
                string l = (lvl ?? "").Trim(); if (l == "-") l = "";
                string spaceBase = (b + " " + l).Trim();
                string spaceText = !string.IsNullOrWhiteSpace(spaceBase)
                    ? (!string.IsNullOrWhiteSpace(target) && target != "-" ? $"{spaceBase} {target}" : spaceBase)
                    : (!string.IsNullOrWhiteSpace(target) && target != "-" ? target : "全棟 / 專案模型");
                string track;
                if (code == "AC-01-MISSING-PARAMS" || code == "AC-01-CATEGORY-INFERRED")
                    track = "模型整潔";
                else if (code == "AC-01-UNPLACED-AREA" || code == "AC-01-UNCLOSED-AREA" || code == "AC-01-UNKNOWN-CATEGORY" || code == "AC-01-MISSING-CATEGORY" || code == "AC-01-MIXED-SCHEME-CLASS" || grp == "AC-06" || grp == "AC-07")
                    track = "圖表對帳";
                else if (grp == "AC-08")
                    track = "製圖標註";
                else
                    track = "法規檢討";

                result.Issues.Add(new PermitIssueItem
                {
                    Code = code,
                    Group = grp,
                    Severity = sev,
                    Track = track,
                    CodeArticle = article,
                    Building = bldg ?? "",
                    Level = lvl ?? "",
                    TargetName = target ?? "",
                    SpaceLocation = spaceText,
                    ElementName = !string.IsNullOrWhiteSpace(target) ? target : "專案模型",
                    ElementIdText = ids.Count > 0 ? string.Join(", ", ids.Take(5)) : "-",
                    MeasuredValue = measured ?? "",
                    LimitValue = limit ?? "",
                    Message = msg,
                    Suggestion = sug,
                    ViewId = viewId,
                    ElementIds = ids
                });
            }

            // AC-01: Scheme & Shared Parameters
            if (!snap.FarSchemeFound)
            {
                AddIssue(
                    "AC-01-MISSING-SCHEME", "AC-01", "BLOCKER", "Revit 面積方案",
                    "-", "-", "主容積／建照面積方案", "未建立", "需存在容積／樓地板 AreaScheme",
                    "模型尚未偵測到建照面積／容積樓地板面積方案（AreaScheme），無法執行法規檢討。",
                    "請於 Revit【建築 → 房間與面積 → 面積配置】建立方案後，使用「底盤建置」一鍵完成設定。");
            }

            if (snap.MissingSharedParams != null && snap.MissingSharedParams.Count > 0)
            {
                AddIssue(
                    "AC-01-MISSING-PARAMS", "AC-01", "INFO", "共用參數規範",
                    "-", "-", "OST_Areas 共用參數", "缺 " + snap.MissingSharedParams.Count + " 項", "應綁定 6 項標準共用參數",
                    "Areas 類別尚未綁定標準共用參數：" + string.Join("、", snap.MissingSharedParams) + "。",
                    "請執行「執照圖面建置 → 底盤與圖面建置」自動綁定 AreaCalculation_SharedParams.txt。");
            }

            Dictionary<string, double> levelElevationMap = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (snap.ModelLevels != null)
            {
                foreach (PermitLevelSnapshot lv in snap.ModelLevels)
                {
                    if (!string.IsNullOrWhiteSpace(lv.Name))
                    {
                        levelElevationMap[lv.Name.Trim()] = lv.ElevationM;
                    }
                }
            }

            double ResolveSortOrder(string levelName, double fallbackElevM)
            {
                int? fn = AreaCalculationRules.ParseFloorNumber(levelName);
                if (fn.HasValue) return fn.Value;
                if (!string.IsNullOrWhiteSpace(levelName) && levelElevationMap.TryGetValue(levelName.Trim(), out double em))
                {
                    return em;
                }
                return fallbackElevM;
            }

            List<PermitAreaSnapshot> validFarAreas = new List<PermitAreaSnapshot>();
            Dictionary<string, int> seqByLevelPrefix = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<PermitAreaSnapshot>> codeDupTracker = new Dictionary<string, List<PermitAreaSnapshot>>(StringComparer.OrdinalIgnoreCase);

            double rawFarTotal = 0.0;
            double mepTotal = 0.0;
            double stairTotal = 0.0;
            double committeeTotal = 0.0;
            double balconyTotal = 0.0;
            double penthouseTotalFloor = 0.0;
            double basementParkingTotal = 0.0;
            double totalFloorAreaAll = 0.0;

            Dictionary<string, FloorAreaBreakdownRow> floorRowMap = new Dictionary<string, FloorAreaBreakdownRow>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, double> penthouseByLevel = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, double> aboveGradeFootprintByLevel = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, double> basementFootprintByLevel = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, double> permitTotalByLevel = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

            Dictionary<string, List<PermitAreaSnapshot>> inferredByCat = new Dictionary<string, List<PermitAreaSnapshot>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<PermitAreaSnapshot>> missingCatByName = new Dictionary<string, List<PermitAreaSnapshot>>(StringComparer.OrdinalIgnoreCase);

            foreach (PermitAreaSnapshot a in (snap.FarAreas ?? new List<PermitAreaSnapshot>()))
            {
                string lvl = string.IsNullOrWhiteSpace(a.Level) ? "未指定樓層" : a.Level.Trim();
                string bldg = string.IsNullOrWhiteSpace(a.Building) ? "全區" : a.Building.Trim();
                string rawName = (a.Name ?? "").Trim();
                string rawNum = (a.Number ?? "").Trim();
                string areaLabel = !string.IsNullOrWhiteSpace(rawName)
                    ? (!string.IsNullOrWhiteSpace(rawNum) && rawName.IndexOf(rawNum, StringComparison.OrdinalIgnoreCase) < 0 ? (rawName + " (" + rawNum + ")") : rawName)
                    : (!string.IsNullOrWhiteSpace(rawNum) ? rawNum : ("Area#" + a.ElementId));

                if (!a.IsPlaced)
                {
                    AddIssue("AC-01-UNPLACED-AREA", "AC-01", "BLOCKER", "面積閉合檢查",
                        bldg, lvl, areaLabel, "未放置", "已放置並封閉",
                        "Area「" + areaLabel + "」為未放置或冗餘區域，不應存在於正式執照方案。",
                        "於面積明細表刪除未放置之 Area 或於平面重新放置。", a.ViewId, new[] { a.ElementId });
                    continue;
                }

                if (!a.IsEnclosed || a.AreaSqm <= 0.0001)
                {
                    AddIssue("AC-01-UNCLOSED-AREA", "AC-01", "BLOCKER", "面積閉合檢查",
                        bldg, lvl, areaLabel, "0.00 m²", "> 0 m²",
                        "Area「" + areaLabel + "」面積為 0 或邊界未閉合，可能漏計樓地板或容積。",
                        "請檢查該區之 Area Boundary 邊界線是否完全封閉交接。", a.ViewId, new[] { a.ElementId });
                    continue;
                }

                validFarAreas.Add(a);

                string catKey = effRules.ResolveExplicitCategoryKey(a.ExplicitCategory);
                if (!string.IsNullOrWhiteSpace(a.ExplicitCategory) && catKey == null)
                {
                    catKey = "UNKNOWN";
                    AddIssue("AC-01-UNKNOWN-CATEGORY", "AC-01", "BLOCKER", "執照面積分類",
                        bldg, lvl, areaLabel, a.ExplicitCategory, "10 類標準執照分類",
                        "Area「" + areaLabel + "」之「執照面積分類」值（" + a.ExplicitCategory + "）無法對應標準分類。",
                        "請改為標準分類值（如：計入容積樓地板、免計容積-機電空間、陽台面積等）。", a.ViewId, new[] { a.ElementId });
                }
                else if (catKey == null)
                {
                    catKey = effRules.InferCategoryKeyFromText(((a.Name ?? "") + " " + (a.Number ?? "")).Trim(), a.Comments, lvl);
                    if (catKey == "UNKNOWN")
                    {
                        string nameBucket = string.IsNullOrWhiteSpace(rawName) ? "未命名區域" : rawName;
                        if (!missingCatByName.TryGetValue(nameBucket, out List<PermitAreaSnapshot> mList))
                        { mList = new List<PermitAreaSnapshot>(); missingCatByName[nameBucket] = mList; }
                        mList.Add(a);
                    }
                    else
                    {
                        if (!inferredByCat.TryGetValue(catKey, out List<PermitAreaSnapshot> iList))
                        { iList = new List<PermitAreaSnapshot>(); inferredByCat[catKey] = iList; }
                        iList.Add(a);
                    }
                }

                string bucket = effRules.GetCategoryBucket(catKey);
                string prefix = effRules.GetCategoryCodePrefix(catKey);
                string seqKey = lvl + "|" + prefix;
                int nextSeq = (seqByLevelPrefix.TryGetValue(seqKey, out int sc) ? sc : 0) + 1;
                seqByLevelPrefix[seqKey] = nextSeq;
                string assignedCode = string.IsNullOrWhiteSpace(a.FormulaCode)
                    ? (prefix + "-" + AreaCalculationRules.NormalizeShortFloorToken(lvl) + "-" + nextSeq.ToString("D2", CultureInfo.InvariantCulture))
                    : a.FormulaCode.Trim();

                if (!string.IsNullOrWhiteSpace(a.FormulaCode))
                {
                    string dupKey = bldg + "|" + lvl + "|" + a.FormulaCode.Trim();
                    if (!codeDupTracker.TryGetValue(dupKey, out List<PermitAreaSnapshot> dupList))
                    {
                        dupList = new List<PermitAreaSnapshot>();
                        codeDupTracker[dupKey] = dupList;
                    }
                    dupList.Add(a);
                }

                PermitFormulaItem fi = PermitAreaFormulaEngine.BuildPermitFormulaItem(a, catKey, assignedCode, effRules);
                result.FormulaItems.Add(fi);

                // Check AC-06 formula tolerances & stored formula drift
                if (!fi.WithinTolerance)
                {
                    AddIssue("AC-06-FORMULA-TOLERANCE", "AC-06", "WARNING", "建照算式精度",
                        bldg, lvl, fi.FormulaCode + " " + areaLabel,
                        PermitAreaFormulaEngine.Fmt(fi.DeltaSqm, 3) + " m²",
                        "<= " + PermitAreaFormulaEngine.Fmt(effRules.FormulaStandards.AreaToleranceSqm, 2) + " m²",
                        "Area「" + areaLabel + "」幾何算式面積（" + PermitAreaFormulaEngine.Fmt(fi.FormulaAreaSqm, dec) + "）與模型面積（" + PermitAreaFormulaEngine.Fmt(fi.ModelAreaSqm, dec) + "）差異超出容許值。",
                        "請檢查多邊形微斜角度或改以矩形分割補齊。", a.ViewId, new[] { a.ElementId });
                }

                if (!string.IsNullOrWhiteSpace(a.StoredFormulaText) &&
                    PermitAreaFormulaEngine.TryParseFormulaTrailingArea(a.StoredFormulaText, out double storedVal))
                {
                    double drift = Math.Abs(storedVal - a.AreaSqm);
                    if (drift > effRules.FormulaStandards.AreaToleranceSqm)
                    {
                        AddIssue("AC-06-STORED-FORMULA-DRIFT", "AC-06", "WARNING", "圖面算式同步",
                            bldg, lvl, fi.FormulaCode + " " + areaLabel,
                            "圖面記載 " + PermitAreaFormulaEngine.Fmt(storedVal, dec) + " vs 實測 " + PermitAreaFormulaEngine.Fmt(a.AreaSqm, dec),
                            "誤差 <= " + PermitAreaFormulaEngine.Fmt(effRules.FormulaStandards.AreaToleranceSqm, 2) + " m²",
                            "Area「" + areaLabel + "」既有「建照計算式」欄位結果與目前模型實測面積不符，可能曾移動牆／邊界線。",
                            "請透過「底盤與圖面建置」原地重算並更新計算式參數與樓層 TextNote。", a.ViewId, new[] { a.ElementId });
                    }
                }

                // Balcony 2.0m protrusion depth check (AC-04)
                if (bucket == "EXEMPT_BALCONY" && fi.MeasuredShortSideM > 0 &&
                    fi.MeasuredShortSideM > lim.BalconyMaxDepthM + lim.BalconyDepthToleranceM)
                {
                    AddIssue("AC-04-BALCONY-DEPTH", "AC-04", "WARNING", "建技規 §1 第3款・§162",
                        bldg, lvl, fi.FormulaCode + " " + areaLabel,
                        PermitAreaFormulaEngine.Fmt(fi.MeasuredShortSideM, 2) + " m",
                        "<= " + PermitAreaFormulaEngine.Fmt(lim.BalconyMaxDepthM, 2) + " m",
                        "陽台「" + areaLabel + "」實測短邊深度約 " + PermitAreaFormulaEngine.Fmt(fi.MeasuredShortSideM, 2) + " m 超過 2.0 m 法定免計深度，超過部分應計入建築面積與容積。",
                        "請確認陽台突出深度，或將超過 2.0 m 範圍拆分為獨立計容積之 Area。", a.ViewId, new[] { a.ElementId });
                }

                // Accumulate buckets
                string floorKey = bldg + "|" + lvl;
                if (!floorRowMap.TryGetValue(floorKey, out FloorAreaBreakdownRow row))
                {
                    row = new FloorAreaBreakdownRow
                    {
                        Building = bldg,
                        Level = lvl,
                        SortOrder = ResolveSortOrder(lvl, a.LevelElevationM)
                    };
                    floorRowMap[floorKey] = row;
                }
                row.AreaCount++;

                double sqm = a.AreaSqm;
                switch (bucket)
                {
                    case "FAR":
                        row.FarAreaSqm += sqm;
                        rawFarTotal += sqm;
                        break;
                    case "EXEMPT_15_MEP":
                        row.MepExemptSqm += sqm;
                        mepTotal += sqm;
                        break;
                    case "EXEMPT_15_STAIR":
                        row.StairExemptSqm += sqm;
                        stairTotal += sqm;
                        break;
                    case "EXEMPT_15_COMMITTEE":
                        row.CommitteeExemptSqm += sqm;
                        committeeTotal += sqm;
                        break;
                    case "EXEMPT_BALCONY":
                        row.BalconyAreaSqm += sqm;
                        balconyTotal += sqm;
                        break;
                    case "EXEMPT_PENTHOUSE":
                        row.PenthouseAreaSqm += sqm;
                        penthouseTotalFloor += sqm;
                        penthouseByLevel[lvl] = (penthouseByLevel.TryGetValue(lvl, out double pSum) ? pSum : 0.0) + sqm;
                        break;
                    case "EXEMPT_BASEMENT_PARKING":
                        row.BasementParkingSqm += sqm;
                        basementParkingTotal += sqm;
                        break;
                    case "NON_FLOOR_VOID":
                        row.VoidAreaSqm += sqm;
                        break;
                    case "BUILDING_COVERAGE":
                    case "EXCAVATION":
                        AddIssue("AC-01-MIXED-SCHEME-CLASS", "AC-01", "WARNING", "面積方案隔離",
                            bldg, lvl, areaLabel, effRules.GetCategoryCanonicalName(catKey), "建議獨立面積方案",
                            "在主樓地板／容積方案內偵測到「" + effRules.GetCategoryCanonicalName(catKey) + "」，已自樓地板總和剔除以防重複加總。",
                            "建議將建築面積（建蔽）與開挖面積置於專屬 AreaScheme，或改為對應樓地板分類。", a.ViewId, new[] { a.ElementId });
                        break;
                }

                if (bucket != "NON_FLOOR_VOID" && bucket != "BUILDING_COVERAGE" && bucket != "EXCAVATION" && bucket != "UNKNOWN")
                {
                    permitTotalByLevel[lvl] = (permitTotalByLevel.TryGetValue(lvl, out double lvTot) ? lvTot : 0.0) + sqm;
                }

                if (!AreaCalculationRules.IsBasementLevel(lvl) &&
                    !AreaCalculationRules.IsPenthouseLevel(lvl) &&
                    !AreaCalculationRules.IsRoofLevel(lvl) &&
                    (bucket == "FAR" || bucket == "EXEMPT_15_MEP" || bucket == "EXEMPT_15_STAIR" || bucket == "EXEMPT_15_COMMITTEE"))
                {
                    aboveGradeFootprintByLevel[lvl] = (aboveGradeFootprintByLevel.TryGetValue(lvl, out double af) ? af : 0.0) + sqm;
                }

                if (AreaCalculationRules.IsBasementLevel(lvl) &&
                    bucket != "NON_FLOOR_VOID" && bucket != "BUILDING_COVERAGE" && bucket != "EXCAVATION")
                {
                    basementFootprintByLevel[lvl] = (basementFootprintByLevel.TryGetValue(lvl, out double bf) ? bf : 0.0) + sqm;
                }
            }

            // Emit clustered category notices instead of per-area spam
            foreach (var kv in inferredByCat)
            {
                List<PermitAreaSnapshot> lst = kv.Value;
                if (lst.Count == 0) continue;
                string catName = effRules.GetCategoryCanonicalName(kv.Key);
                string samples = string.Join("、", lst.Select(x => string.IsNullOrWhiteSpace(x.Name) ? x.Number : x.Name).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().Take(5));
                AddIssue("AC-01-CATEGORY-INFERRED", "AC-01", "INFO", "執照面積分類",
                    "-", "-", "暫推「" + catName + "」（共 " + lst.Count + " 區）",
                    lst.Count + " 區（暫依名稱推估）", "建議綁定並寫入共用參數",
                    "共有 " + lst.Count + " 個 Area 尚未填寫「執照面積分類」，已暫依名稱推估為「" + catName + "」（代表：" + samples + "）。",
                    "可於「底盤建置」一鍵寫入共用參數並微調例外空間。", lst[0].ViewId, lst.Select(x => x.ElementId).Take(20));
            }
            foreach (var kv in missingCatByName)
            {
                List<PermitAreaSnapshot> lst = kv.Value;
                if (lst.Count == 0) continue;
                double sumSqm = lst.Sum(x => x.AreaSqm);
                string lvls = string.Join("、", lst.Select(x => x.Level).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().Take(4));
                AddIssue("AC-01-MISSING-CATEGORY", "AC-01", "WARNING", "執照面積分類",
                    "-", lvls, kv.Key + "（共 " + lst.Count + " 區）",
                    sumSqm.ToString("F1", CultureInfo.InvariantCulture) + " m² 未分類", "須明確分類",
                    "名稱「" + kv.Key + "」（共 " + lst.Count + " 區，合計 " + sumSqm.ToString("F1", CultureInfo.InvariantCulture) + " m²）未填寫「執照面積分類」，且無法自動推斷容積歸屬。",
                    "請填寫「執照面積分類」共用參數以納入容積與免計檢核。", lst[0].ViewId, lst.Select(x => x.ElementId).Take(20));
            }

            // Duplicate formula codes check
            foreach (KeyValuePair<string, List<PermitAreaSnapshot>> kv in codeDupTracker)
            {
                if (kv.Value.Count > 1)
                {
                    PermitAreaSnapshot first = kv.Value[0];
                    AddIssue("AC-07-DUP-FORMULA-CODE", "AC-07", "WARNING", "面積算式編號唯一性",
                        first.Building, first.Level, first.FormulaCode, kv.Value.Count + " 筆重複", "每區唯一算式編號",
                        "同棟同層出現重複之面積算式編號「" + first.FormulaCode + "」，將影響建照清冊對帳。",
                        "請重新指定唯一編號或執行「底盤建置」自動重編空白編號。", first.ViewId, kv.Value.Select(x => x.ElementId));
                }
            }

            // Determine Building Coverage Area (建築面積)
            double buildingCoverageAreaSqm = 0.0;
            string coverageBasis = "";
            List<PermitAreaSnapshot> validCovAreas = (snap.CoverageAreas ?? new List<PermitAreaSnapshot>())
                .Where(x => x.IsPlaced && x.IsEnclosed && x.AreaSqm > 0.0001)
                .ToList();

            if (validCovAreas.Count > 0)
            {
                Dictionary<string, double> covByLvl = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (PermitAreaSnapshot ca in validCovAreas)
                {
                    string cl = string.IsNullOrWhiteSpace(ca.Level) ? "建築面積投影" : ca.Level.Trim();
                    covByLvl[cl] = (covByLvl.TryGetValue(cl, out double v) ? v : 0.0) + ca.AreaSqm;
                }
                buildingCoverageAreaSqm = covByLvl.Values.Max();
                coverageBasis = "專用方案：" + snap.CoverageSchemeName;
            }
            else if (aboveGradeFootprintByLevel.Count > 0)
            {
                KeyValuePair<string, double> maxLvl = aboveGradeFootprintByLevel.OrderByDescending(kv => kv.Value).First();
                buildingCoverageAreaSqm = maxLvl.Value;
                coverageBasis = "推估自地上最大層（" + maxLvl.Key + "）";
                AddIssue("AC-02-COVERAGE-ESTIMATED", "AC-02", "INFO", "建技規 §1 第3款",
                    "-", maxLvl.Key, "建築面積（建蔽率）",
                    PermitAreaFormulaEngine.FmtComma(buildingCoverageAreaSqm, dec) + " m²", "建議獨立面積方案",
                    "模型尚未指定專用「建築面積」AreaScheme，暫以地上層最大樓地板投影（" + maxLvl.Key + "）推估建築面積。",
                    "若騎樓、深陽台或各層錯層投影不同，建議另建「建築面積」方案供精確檢核。");
            }
            else
            {
                coverageBasis = "尚無地上層資料";
            }
            buildingCoverageAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(buildingCoverageAreaSqm, dec);

            // Balcony per-level check & carry-back (AC-04)
            double totalExcessBalcony = 0.0;
            List<IGrouping<string, FloorAreaBreakdownRow>> rowsByLevel = floorRowMap.Values
                .OrderBy(r => r.SortOrder)
                .ThenBy(r => r.Level, StringComparer.OrdinalIgnoreCase)
                .GroupBy(r => r.Level, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (IGrouping<string, FloorAreaBreakdownRow> lvGroup in rowsByLevel)
            {
                string lvl = lvGroup.Key;
                double lvBalcony = lvGroup.Sum(r => r.BalconyAreaSqm);
                if (lvBalcony <= 0.0001) continue;

                double lvFloorBase = lvGroup.Sum(r => r.FarAreaSqm + r.MepExemptSqm + r.StairExemptSqm + r.CommitteeExemptSqm + r.BalconyAreaSqm);
                bool useFloorBasis = string.Equals(lim.BalconyCapBasis, "floor_area_10pct", StringComparison.OrdinalIgnoreCase) || buildingCoverageAreaSqm <= 0.01;
                double rawAllowed = useFloorBasis
                    ? Math.Max(lvFloorBase * lim.BalconyFloorAreaRatio, lim.BalconyMinExemptSqm)
                    : Math.Max(buildingCoverageAreaSqm * lim.BalconyBuildingAreaRatio, lim.BalconyMinExemptSqm);

                double allowed = PermitAreaFormulaEngine.RoundHalfUp(rawAllowed, dec);
                double excess = Math.Max(0.0, PermitAreaFormulaEngine.RoundHalfUp(lvBalcony - allowed, dec));
                totalExcessBalcony += excess;

                double maxDepth = result.FormulaItems
                    .Where(fi => string.Equals(fi.Level, lvl, StringComparison.OrdinalIgnoreCase) && fi.FarBucket == "EXEMPT_BALCONY")
                    .Select(fi => fi.MeasuredShortSideM)
                    .DefaultIfEmpty(0.0)
                    .Max();

                string bStatus = excess > 0.01 ? "WARNING" : "PASS";
                string bNotes = useFloorBasis ? "基準：該層樓地板面積 10%（最低 8 m²）" : "基準：建築面積 1/8（最低 8 m²）";
                if (excess > 0.01)
                {
                    bNotes += "；超過上限 " + PermitAreaFormulaEngine.Fmt(excess, dec) + " m² " +
                              (lim.CarryBackExcessToFar ? "已自動加計回實設容積" : "請縮減陽台面積");

                    List<long> bIds = validFarAreas
                        .Where(a => string.Equals(a.Level, lvl, StringComparison.OrdinalIgnoreCase) &&
                                    effRules.GetCategoryBucket(effRules.ResolveExplicitCategoryKey(a.ExplicitCategory) ?? effRules.InferCategoryKeyFromText(a.Name, a.Comments, a.Level)) == "EXEMPT_BALCONY")
                        .Select(a => a.ElementId)
                        .ToList();

                    AddIssue("AC-04-BALCONY-CAP-EXCEEDED", "AC-04", lim.CarryBackExcessToFar ? "WARNING" : "BLOCKER",
                        "建技規 §162-1(1)", "-", lvl, lvl + " 陽台合計",
                        PermitAreaFormulaEngine.Fmt(lvBalcony, dec) + " m²",
                        "<= " + PermitAreaFormulaEngine.Fmt(allowed, dec) + " m²",
                        lvl + " 陽台總面積（" + PermitAreaFormulaEngine.Fmt(lvBalcony, dec) + " m²）超過免計上限（" + PermitAreaFormulaEngine.Fmt(allowed, dec) + " m²），超出 " + PermitAreaFormulaEngine.Fmt(excess, dec) + " m²。",
                        lim.CarryBackExcessToFar ? "超標部分已計入實設容積樓地板，請於建照面積表載明。" : "請調整陽台面積至法定上限以內。",
                        validFarAreas.FirstOrDefault(x => string.Equals(x.Level, lvl, StringComparison.OrdinalIgnoreCase))?.ViewId ?? -1,
                        bIds);
                }

                result.BalconyRows.Add(new BalconyFloorCheckRow
                {
                    Level = lvl,
                    FloorBaseSqm = PermitAreaFormulaEngine.RoundHalfUp(useFloorBasis ? lvFloorBase : buildingCoverageAreaSqm, dec),
                    BalconyAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(lvBalcony, dec),
                    AllowedSqm = allowed,
                    ExcessSqm = excess,
                    MaxDepthM = maxDepth,
                    Status = bStatus,
                    Notes = bNotes
                });

                // Distribute excess across buildings on that level proportionally
                foreach (FloorAreaBreakdownRow r in lvGroup)
                {
                    double share = lvBalcony > 0 ? (r.BalconyAreaSqm / lvBalcony) : 0.0;
                    r.BalconyAllowedSqm = PermitAreaFormulaEngine.RoundHalfUp(allowed * share, dec);
                    r.BalconyExcessSqm = PermitAreaFormulaEngine.RoundHalfUp(excess * share, dec);
                }
            }

            // Finalize FloorRows
            foreach (FloorAreaBreakdownRow r in floorRowMap.Values.OrderBy(x => x.SortOrder).ThenBy(x => x.Building).ThenBy(x => x.Level))
            {
                r.FarAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(r.FarAreaSqm, dec);
                r.MepExemptSqm = PermitAreaFormulaEngine.RoundHalfUp(r.MepExemptSqm, dec);
                r.StairExemptSqm = PermitAreaFormulaEngine.RoundHalfUp(r.StairExemptSqm, dec);
                r.CommitteeExemptSqm = PermitAreaFormulaEngine.RoundHalfUp(r.CommitteeExemptSqm, dec);
                r.BalconyAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(r.BalconyAreaSqm, dec);
                r.PenthouseAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(r.PenthouseAreaSqm, dec);
                r.BasementParkingSqm = PermitAreaFormulaEngine.RoundHalfUp(r.BasementParkingSqm, dec);
                r.VoidAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(r.VoidAreaSqm, dec);
                r.TotalFloorAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(
                    r.FarAreaSqm + r.MepExemptSqm + r.StairExemptSqm + r.CommitteeExemptSqm +
                    r.BalconyAreaSqm + r.PenthouseAreaSqm + r.BasementParkingSqm, dec);
                r.EffectiveFarSqm = PermitAreaFormulaEngine.RoundHalfUp(
                    r.FarAreaSqm + (lim.CarryBackExcessToFar ? r.BalconyExcessSqm : 0.0), dec);
                r.Status = r.BalconyExcessSqm > 0.01 ? "WARNING" : "PASS";
                r.FloorFormulaSummary =
                    "容積 " + PermitAreaFormulaEngine.FmtComma(r.FarAreaSqm, dec) +
                    " + 免計15% " + PermitAreaFormulaEngine.FmtComma(r.MepExemptSqm + r.StairExemptSqm + r.CommitteeExemptSqm, dec) +
                    " + 陽台 " + PermitAreaFormulaEngine.FmtComma(r.BalconyAreaSqm, dec) +
                    (r.PenthouseAreaSqm > 0 ? (" + 屋突 " + PermitAreaFormulaEngine.FmtComma(r.PenthouseAreaSqm, dec)) : "") +
                    (r.BasementParkingSqm > 0 ? (" + 停車避難 " + PermitAreaFormulaEngine.FmtComma(r.BasementParkingSqm, dec)) : "") +
                    " = " + PermitAreaFormulaEngine.FmtComma(r.TotalFloorAreaSqm, dec) + " m²";

                totalFloorAreaAll += r.TotalFloorAreaSqm;
                result.FloorRows.Add(r);
            }

            // Site / FAR / Exemption 15% calculations (AC-02, AC-03)
            double siteArea = Math.Max(0.0, site.SiteAreaSqm);
            double statutoryFarSqm = PermitAreaFormulaEngine.RoundHalfUp(siteArea * site.MaxFarPct / 100.0, dec);
            double bonusFarSqm = PermitAreaFormulaEngine.RoundHalfUp(siteArea * site.BonusFarPct / 100.0, dec);
            double maxAllowedFarPct = site.MaxFarPct + site.BonusFarPct;
            double maxAllowedFarSqm = PermitAreaFormulaEngine.RoundHalfUp(statutoryFarSqm + bonusFarSqm, dec);

            bool useTotalAllowedBase = string.Equals(site.ExemptionBaseMode, "total_allowed", StringComparison.OrdinalIgnoreCase);
            double baseFarFor15 = useTotalAllowedBase ? maxAllowedFarSqm : statutoryFarSqm;
            double cap15Sqm = PermitAreaFormulaEngine.RoundHalfUp(baseFarFor15 * lim.Exemption15CapRatio, dec);

            mepTotal = PermitAreaFormulaEngine.RoundHalfUp(mepTotal, dec);
            stairTotal = PermitAreaFormulaEngine.RoundHalfUp(stairTotal, dec);
            committeeTotal = PermitAreaFormulaEngine.RoundHalfUp(committeeTotal, dec);
            double totalExempt15 = PermitAreaFormulaEngine.RoundHalfUp(mepTotal + stairTotal + committeeTotal, dec);
            double excessExempt15 = (siteArea > 0 && cap15Sqm > 0)
                ? Math.Max(0.0, PermitAreaFormulaEngine.RoundHalfUp(totalExempt15 - cap15Sqm, dec))
                : 0.0;
            double util15Pct = cap15Sqm > 0 ? PermitAreaFormulaEngine.RoundHalfUp(totalExempt15 / cap15Sqm * 100.0, 2) : 0.0;

            double committeeLimit = 0.0;
            if (siteArea > 0 && lim.CommitteeMaxRatio > 0)
            {
                committeeLimit = PermitAreaFormulaEngine.RoundHalfUp(baseFarFor15 * lim.CommitteeMaxRatio, dec);
                if (lim.CommitteeMaxSqm > 0) committeeLimit = Math.Min(committeeLimit, lim.CommitteeMaxSqm);
            }
            else if (lim.CommitteeMaxSqm > 0)
            {
                committeeLimit = lim.CommitteeMaxSqm;
            }

            string exempt15Status = "PASS";
            if (siteArea > 0 && excessExempt15 > 0.01)
            {
                exempt15Status = lim.CarryBackExcessToFar ? "WARNING" : "BLOCKER";
                AddIssue("AC-03-EXEMPT15-EXCEEDED", "AC-03", exempt15Status, "建技規 §162-1(2)(3)",
                    "-", "全棟", "免計容積 15% 合計",
                    PermitAreaFormulaEngine.FmtComma(totalExempt15, dec) + " m² (" + PermitAreaFormulaEngine.Fmt(util15Pct, 1) + "%)",
                    "<= " + PermitAreaFormulaEngine.FmtComma(cap15Sqm, dec) + " m²",
                    "機電＋梯廳安全梯＋管委會合計（" + PermitAreaFormulaEngine.FmtComma(totalExempt15, dec) + " m²）超過法定 15% 上限（" + PermitAreaFormulaEngine.FmtComma(cap15Sqm, dec) + " m²），超出 " + PermitAreaFormulaEngine.FmtComma(excessExempt15, dec) + " m²。",
                    lim.CarryBackExcessToFar ? "超過部分已自動加計回實設容積樓地板檢討。" : "請縮減機電／梯廳或管委會面積。");
            }
            else if (siteArea > 0 && util15Pct >= site.WarningUtilizationPct)
            {
                exempt15Status = "WARNING";
                AddIssue("AC-03-EXEMPT15-NEAR-LIMIT", "AC-03", "WARNING", "建技規 §162",
                    "-", "全棟", "免計容積 15% 預警",
                    PermitAreaFormulaEngine.Fmt(util15Pct, 1) + "%",
                    "預警門檻 >= " + PermitAreaFormulaEngine.Fmt(site.WarningUtilizationPct, 0) + "%",
                    "免計容積 15% 使用率已達 " + PermitAreaFormulaEngine.Fmt(util15Pct, 1) + "%，剩餘空間僅 " + PermitAreaFormulaEngine.FmtComma(Math.Max(0.0, cap15Sqm - totalExempt15), dec) + " m²。",
                    "後續設變調整機電管道或梯廳時須同步控管，以免計入容積。");
            }

            if (committeeLimit > 0 && committeeTotal > committeeLimit + 0.01)
            {
                exempt15Status = "WARNING";
                AddIssue("AC-03-COMMITTEE-EXCEEDED", "AC-03", "WARNING", "建技規 §162-1(3)",
                    "-", "全棟", "管理委員會使用空間",
                    PermitAreaFormulaEngine.FmtComma(committeeTotal, dec) + " m²",
                    "<= " + PermitAreaFormulaEngine.FmtComma(committeeLimit, dec) + " m²",
                    "管委會使用空間總計（" + PermitAreaFormulaEngine.FmtComma(committeeTotal, dec) + " m²）超過單項上限（" + PermitAreaFormulaEngine.FmtComma(committeeLimit, dec) + " m²）。",
                    "超出部分應改計入一般容積樓地板或依地方自治法規檢討。");
            }

            result.Exemption15 = new Exemption15Breakdown
            {
                StatutoryFarSqm = statutoryFarSqm,
                BaseFarFor15Sqm = baseFarFor15,
                Cap15Sqm = cap15Sqm,
                MepSqm = mepTotal,
                StairSqm = stairTotal,
                CommitteeSqm = committeeTotal,
                TotalExempt15Sqm = totalExempt15,
                ExcessExempt15Sqm = excessExempt15,
                UtilizationPct = util15Pct,
                CommitteeLimitSqm = committeeLimit,
                Status = exempt15Status
            };

            rawFarTotal = PermitAreaFormulaEngine.RoundHalfUp(rawFarTotal, dec);
            totalExcessBalcony = PermitAreaFormulaEngine.RoundHalfUp(totalExcessBalcony, dec);
            double effectiveFarAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(
                rawFarTotal + (lim.CarryBackExcessToFar ? (totalExcessBalcony + excessExempt15) : 0.0), dec);

            double actualCoveragePct = siteArea > 0 ? PermitAreaFormulaEngine.RoundHalfUp(buildingCoverageAreaSqm / siteArea * 100.0, 2) : 0.0;
            double actualFarPct = siteArea > 0 ? PermitAreaFormulaEngine.RoundHalfUp(effectiveFarAreaSqm / siteArea * 100.0, 2) : 0.0;

            string covStatus = "PASS";
            string farStatus = "PASS";
            if (siteArea <= 0)
            {
                covStatus = "WARNING";
                farStatus = "WARNING";
                AddIssue("AC-02-MISSING-SITE-AREA", "AC-02", "WARNING", "土地使用分區管制",
                    "-", "全區", "基地面積參數", "0.00 m²", "> 0 m²",
                    "目前規則檔基地面積為 0，無法檢核建蔽率、容積率、§162 15% 上限與地下開挖率。",
                    "請於儀表板上方直接輸入基地面積 (m²)，或於專案 JSON 規則檔補填 siteConfig.siteAreaSqm。");
            }
            else
            {
                double maxAllowedCovSqm = PermitAreaFormulaEngine.RoundHalfUp(siteArea * site.MaxBuildingCoveragePct / 100.0, dec);
                if (actualCoveragePct > site.MaxBuildingCoveragePct + 0.01)
                {
                    covStatus = "BLOCKER";
                    AddIssue("AC-02-COVERAGE-EXCEEDED", "AC-02", "BLOCKER", "建技規 §1 第3款・都計法規",
                        "-", "全區", "實設建蔽率",
                        PermitAreaFormulaEngine.Fmt(actualCoveragePct, 2) + "% (" + PermitAreaFormulaEngine.FmtComma(buildingCoverageAreaSqm, dec) + " m²)",
                        "<= " + PermitAreaFormulaEngine.Fmt(site.MaxBuildingCoveragePct, 2) + "% (" + PermitAreaFormulaEngine.FmtComma(maxAllowedCovSqm, dec) + " m²)",
                        "實設建蔽率已超過法定上限！",
                        "請縮小建築物最大水平投影面積或檢視免計建築面積範圍。");
                }
                else if (site.MaxBuildingCoveragePct > 0 && (actualCoveragePct / site.MaxBuildingCoveragePct * 100.0) >= site.WarningUtilizationPct)
                {
                    covStatus = "WARNING";
                    AddIssue("AC-02-COVERAGE-NEAR-LIMIT", "AC-02", "WARNING", "建蔽率控管預警",
                        "-", "全區", "實設建蔽率",
                        PermitAreaFormulaEngine.Fmt(actualCoveragePct, 2) + "%",
                        "<= " + PermitAreaFormulaEngine.Fmt(site.MaxBuildingCoveragePct, 2) + "%",
                        "實設建蔽率已達法定上限之 " + PermitAreaFormulaEngine.Fmt(actualCoveragePct / site.MaxBuildingCoveragePct * 100.0, 1) + "%。",
                        "請預留外牆裝修／飾帶／雨遮深度誤差餘裕。");
                }

                if (effectiveFarAreaSqm > maxAllowedFarSqm + 0.01)
                {
                    farStatus = "BLOCKER";
                    AddIssue("AC-02-FAR-EXCEEDED", "AC-02", "BLOCKER", "建技規 §161・§162",
                        "-", "全棟", "實設容積樓地板",
                        PermitAreaFormulaEngine.Fmt(actualFarPct, 2) + "% (" + PermitAreaFormulaEngine.FmtComma(effectiveFarAreaSqm, dec) + " m²)",
                        "<= " + PermitAreaFormulaEngine.Fmt(maxAllowedFarPct, 2) + "% (" + PermitAreaFormulaEngine.FmtComma(maxAllowedFarSqm, dec) + " m²)",
                        "實設容積總面積（含陽台與 15% 超標回計）已超過總允建容積上限！",
                        "請檢討超標面積來源：一般容積(" + PermitAreaFormulaEngine.FmtComma(rawFarTotal, dec) + ")、陽台回計(" + PermitAreaFormulaEngine.FmtComma(totalExcessBalcony, dec) + ")、15%回計(" + PermitAreaFormulaEngine.FmtComma(excessExempt15, dec) + ")。");
                }
                else if (maxAllowedFarSqm > 0 && (effectiveFarAreaSqm / maxAllowedFarSqm * 100.0) >= site.WarningUtilizationPct)
                {
                    farStatus = "WARNING";
                    AddIssue("AC-02-FAR-NEAR-LIMIT", "AC-02", "WARNING", "容積率控管預警",
                        "-", "全棟", "實設容積率",
                        PermitAreaFormulaEngine.Fmt(actualFarPct, 2) + "%",
                        "<= " + PermitAreaFormulaEngine.Fmt(maxAllowedFarPct, 2) + "%",
                        "實設容積率已達總允建容積之 " + PermitAreaFormulaEngine.Fmt(effectiveFarAreaSqm / maxAllowedFarSqm * 100.0, 1) + "%。",
                        "已接近法定容積上限，建議預留複核容許誤差。");
                }
            }

            // Penthouse 1/8 & Excavation Rate (AC-05)
            double penthouseProjectedSqm = penthouseByLevel.Count > 0 ? PermitAreaFormulaEngine.RoundHalfUp(penthouseByLevel.Values.Max(), dec) : 0.0;
            penthouseTotalFloor = PermitAreaFormulaEngine.RoundHalfUp(penthouseTotalFloor, dec);
            double penthouseAllowedSqm = buildingCoverageAreaSqm > 0
                ? PermitAreaFormulaEngine.RoundHalfUp(Math.Max(buildingCoverageAreaSqm * lim.PenthouseMaxRatioOfBuildingArea, lim.PenthouseMinAllowedSqm), dec)
                : lim.PenthouseMinAllowedSqm;

            string phStatus = "PASS";
            if (penthouseProjectedSqm > penthouseAllowedSqm + 0.01)
            {
                phStatus = "BLOCKER";
                AddIssue("AC-05-PENTHOUSE-EXCEEDED", "AC-05", "BLOCKER", "建技規 §1 第10款",
                    "-", "屋突層", "屋頂突出物投影面積",
                    PermitAreaFormulaEngine.FmtComma(penthouseProjectedSqm, dec) + " m²",
                    "<= " + PermitAreaFormulaEngine.FmtComma(penthouseAllowedSqm, dec) + " m²",
                    "屋頂突出物水平投影面積（" + PermitAreaFormulaEngine.FmtComma(penthouseProjectedSqm, dec) + " m²）超過建築面積 1/8 或 25 m² 上限（超出部分將計入建築物高度與樓層數！）。",
                    "請縮減屋突層機房／水箱外廓，或依 §1 第10款檢討高度限制。");
            }

            double excavationAreaSqm = 0.0;
            string excavationBasis = "";
            List<PermitAreaSnapshot> validExcAreas = (snap.ExcavationAreas ?? new List<PermitAreaSnapshot>())
                .Where(x => x.IsPlaced && x.IsEnclosed && x.AreaSqm > 0.0001)
                .ToList();
            if (validExcAreas.Count > 0)
            {
                Dictionary<string, double> excByLvl = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (PermitAreaSnapshot ea in validExcAreas)
                {
                    string el = string.IsNullOrWhiteSpace(ea.Level) ? "地下開挖" : ea.Level.Trim();
                    excByLvl[el] = (excByLvl.TryGetValue(el, out double v) ? v : 0.0) + ea.AreaSqm;
                }
                excavationAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(excByLvl.Values.Max(), dec);
                excavationBasis = "專用開挖方案：" + snap.ExcavationSchemeName;
            }
            else if (basementFootprintByLevel.Count > 0)
            {
                KeyValuePair<string, double> maxBase = basementFootprintByLevel.OrderByDescending(kv => kv.Value).First();
                excavationAreaSqm = PermitAreaFormulaEngine.RoundHalfUp(maxBase.Value, dec);
                excavationBasis = "推估自最大地下層（" + maxBase.Key + "）";
            }

            double actualExcavationPct = siteArea > 0 ? PermitAreaFormulaEngine.RoundHalfUp(excavationAreaSqm / siteArea * 100.0, 2) : 0.0;
            string excStatus = "PASS";
            if (siteArea > 0 && excavationAreaSqm > 0 && site.MaxExcavationRatePct > 0)
            {
                if (actualExcavationPct > site.MaxExcavationRatePct + 0.01)
                {
                    excStatus = "BLOCKER";
                    AddIssue("AC-05-EXCAVATION-EXCEEDED", "AC-05", "BLOCKER", "都市設計／地下室開挖率",
                        "-", "地下層", "地下室最大開挖面積",
                        PermitAreaFormulaEngine.Fmt(actualExcavationPct, 2) + "% (" + PermitAreaFormulaEngine.FmtComma(excavationAreaSqm, dec) + " m²)",
                        "<= " + PermitAreaFormulaEngine.Fmt(site.MaxExcavationRatePct, 2) + "%",
                        "地下室開挖率（" + PermitAreaFormulaEngine.Fmt(actualExcavationPct, 2) + "%）超過管制上限（" + PermitAreaFormulaEngine.Fmt(site.MaxExcavationRatePct, 2) + "%）。",
                        "請縮減地下室開挖輪廓線（含連續壁／擋土壁外緣檢討）或調整基地綠化透水範圍。");
                }
                else if ((actualExcavationPct / site.MaxExcavationRatePct * 100.0) >= site.WarningUtilizationPct)
                {
                    excStatus = "WARNING";
                    AddIssue("AC-05-EXCAVATION-NEAR-LIMIT", "AC-05", "WARNING", "開挖率控管預警",
                        "-", "地下層", "地下室開挖率",
                        PermitAreaFormulaEngine.Fmt(actualExcavationPct, 2) + "%",
                        "<= " + PermitAreaFormulaEngine.Fmt(site.MaxExcavationRatePct, 2) + "%",
                        "地下室開挖率已達管制上限之 " + PermitAreaFormulaEngine.Fmt(actualExcavationPct / site.MaxExcavationRatePct * 100.0, 1) + "%。",
                        "請預留連續壁厚或建築線退縮淨寬。");
                }
            }

            // AC-07: Cross-scheme Reconciliation
            if (snap.RunReconciliationCheck && snap.ReferenceSchemeFound && snap.ReferenceLevelTotalsSqm != null)
            {
                AreaReconciliationConfig rc = effRules.Reconciliation ?? new AreaReconciliationConfig();
                HashSet<string> allReconLevels = new HashSet<string>(permitTotalByLevel.Keys, StringComparer.OrdinalIgnoreCase);
                foreach (string rl in snap.ReferenceLevelTotalsSqm.Keys) allReconLevels.Add(rl);

                foreach (string lv in allReconLevels.OrderBy(l => ResolveSortOrder(l, 0.0)).ThenBy(l => l, StringComparer.OrdinalIgnoreCase))
                {
                    double pSqm = PermitAreaFormulaEngine.RoundHalfUp(permitTotalByLevel.TryGetValue(lv, out double pv) ? pv : 0.0, dec);
                    double rSqm = PermitAreaFormulaEngine.RoundHalfUp(snap.ReferenceLevelTotalsSqm.TryGetValue(lv, out double rv) ? rv : 0.0, dec);
                    double diff = PermitAreaFormulaEngine.RoundHalfUp(pSqm - rSqm, dec);
                    double baseDenom = Math.Max(pSqm, rSqm);
                    double diffPct = baseDenom > 0.01 ? PermitAreaFormulaEngine.RoundHalfUp(Math.Abs(diff) / baseDenom * 100.0, 2) : 0.0;

                    string rStatus = "PASS";
                    string notes = "各方案樓層總面積一致";
                    if (pSqm <= 0.01 && rSqm >= rc.MinRefFloorAreaSqm)
                    {
                        rStatus = "BLOCKER";
                        notes = "參考方案有該層面積但建照方案漏繪！";
                        AddIssue("AC-07-MISSING-FLOOR", "AC-07", "BLOCKER", "跨方案樓層完整性",
                            "-", lv, lv + " 建照面積", "0.00 m²", PermitAreaFormulaEngine.FmtComma(rSqm, dec) + " m²",
                            "參考方案（" + snap.ReferenceSchemeName + "）於「" + lv + "」有面積 " + PermitAreaFormulaEngine.FmtComma(rSqm, dec) + " m²，但建照面積方案漏繪。",
                            "請於「" + lv + "」補建建照面積平面與對應 Area。");
                    }
                    else if (Math.Abs(diff) > rc.ToleranceSqm && diffPct > rc.TolerancePercent)
                    {
                        rStatus = "WARNING";
                        notes = "面積差異超過容許範圍（±" + rc.ToleranceSqm + " m² 且 ±" + rc.TolerancePercent + "%）";
                        AddIssue("AC-07-RECON-MISMATCH", "AC-07", "WARNING", "跨方案面積對帳",
                            "-", lv, lv + " 樓層面積",
                            "建照 " + PermitAreaFormulaEngine.FmtComma(pSqm, dec) + " m²",
                            "對照 " + PermitAreaFormulaEngine.FmtComma(rSqm, dec) + " m²",
                            lv + " 建照面積與參考方案（" + snap.ReferenceSchemeName + "）相差 " + PermitAreaFormulaEngine.Fmt(diff, dec) + " m²（" + PermitAreaFormulaEngine.Fmt(diffPct, 2) + "%）。",
                            "請確認兩方案之陽台、挑空或外牆心／外緣線定義是否一致。");
                    }

                    result.Reconciliations.Add(new AreaReconciliationRow
                    {
                        Level = lv,
                        PermitTotalSqm = pSqm,
                        ReferenceAreaSqm = rSqm,
                        DiffSqm = diff,
                        DiffPercent = diffPct,
                        Status = rStatus,
                        Notes = notes
                    });
                }
            }

            // AC-08: Drawing Standards (AreaPlan, AreaTag, ColorFill, Schedule, Legend, Formula Note)
            if (snap.RunDrawingCheck && snap.FarSchemeFound)
            {
                List<PermitAreaViewSnapshot> views = snap.FarAreaViews ?? new List<PermitAreaViewSnapshot>();
                HashSet<string> viewLevels = new HashSet<string>(
                    views.Where(v => !string.IsNullOrWhiteSpace(v.LevelName)).Select(v => v.LevelName.Trim()),
                    StringComparer.OrdinalIgnoreCase);

                foreach (string areaLvl in permitTotalByLevel.Keys.OrderBy(l => ResolveSortOrder(l, 0.0)))
                {
                    if (!viewLevels.Contains(areaLvl))
                    {
                        AddIssue("AC-08-MISSING-AREAPLAN", "AC-08", "WARNING", "執照圖面完整度",
                            "-", areaLvl, areaLvl + " 面積平面視圖", "缺少 AreaPlan", "每層應有對應平面視圖",
                            "樓層「" + areaLvl + "」已有建照面積資料，但尚未建立對應之 AreaPlan 平面視圖。",
                            "請於「執照圖面建置 → 底盤與圖面建置」批次補建缺漏樓層視圖。");
                    }
                }

                foreach (PermitAreaViewSnapshot vs in views)
                {
                    if (vs.PlacedAreaCountInLevel > 0 && vs.TaggedAreaCountInView < vs.PlacedAreaCountInLevel)
                    {
                        AddIssue("AC-08-MISSING-TAGS", "AC-08", "WARNING", "面積標籤完整性",
                            "-", vs.LevelName, vs.ViewName,
                            "已標 " + vs.TaggedAreaCountInView + " / " + vs.PlacedAreaCountInLevel + " 區", "100% 標示",
                            "面積平面視圖「" + vs.ViewName + "」尚有 " + (vs.PlacedAreaCountInLevel - vs.TaggedAreaCountInView) + " 個 Area 未放置區域標籤。",
                            "請執行「底盤與圖面建置」勾選自動補齊缺漏 Area Tag。", vs.ViewId);
                    }

                    if (!vs.HasColorFillScheme)
                    {
                        AddIssue("AC-08-MISSING-COLORFILL", "AC-08", "INFO", "圖面配色規範",
                            "-", vs.LevelName, vs.ViewName, "未套用配色", "應套用「建照面積標準配色」",
                            "視圖「" + vs.ViewName + "」尚未套用 Area 配色填滿方案，無法依容積／免計分類顯色。",
                            "請透過「底盤與圖面建置」一鍵建立並套用 8 類標準填滿配色。", vs.ViewId);
                    }

                    if (effRules.FormulaStandards.RequireFormulaNoteInViews && vs.PlacedAreaCountInLevel > 0 && !vs.HasFormulaTextNote)
                    {
                        AddIssue("AC-08-MISSING-FLOOR-NOTE", "AC-08", "INFO", "圖面計算式註解",
                            "-", vs.LevelName, vs.ViewName, "未置入計算式註解", "各層圖面應附面積計算式",
                            "視圖「" + vs.ViewName + "」尚未置入本層建照面積計算式摘要 TextNote。",
                            "請於「底盤與圖面建置」勾選自動產生各層計算式 TextNote。", vs.ViewId);
                    }
                }

                if (!snap.HasPermitSchedule)
                {
                    AddIssue("AC-08-MISSING-SCHEDULE", "AC-08", "WARNING", "執照明細表規範",
                        "-", "-", "建照面積明細表", "未建立", "須有標準算式與彙總明細表",
                        "模型尚未建立標準建照面積明細表，送審易發生圖表不一致。",
                        "請透過「底盤與圖面建置」自動建立雙層建照面積明細表。");
                }

                if (!snap.HasLegendView)
                {
                    AddIssue("AC-08-MISSING-LEGEND", "AC-08", "INFO", "執照圖例規範",
                        "-", "-", "建照面積圖例", "未建立", "應附 8 類面積分類色塊圖例",
                        "模型尚未建立「建照面積圖例 標示」純圖例視圖。",
                        "請透過「底盤與圖面建置」自動繪製標準色塊與法條圖例。");
                }
            }

            // Summary & Metric Table
            int decomposedCnt = result.FormulaItems.Count(fi => fi.IsDecomposed);
            int mismatchCnt = result.FormulaItems.Count(fi => fi.IsDecomposed && !fi.WithinTolerance);
            if (result.FormulaItems.Count > 0 && result.FormulaItems.Count - decomposedCnt > 0)
            {
                AddIssue("AC-06-UNDECOMPOSED-INFO", "AC-06", "INFO", "建照算式拆解率",
                    "-", "全棟", "非正交/弧邊幾何面積",
                    (result.FormulaItems.Count - decomposedCnt) + " / " + result.FormulaItems.Count + " 區採模型實測", "盡量以標準幾何展開",
                    "共有 " + (result.FormulaItems.Count - decomposedCnt) + " 個區域因含弧線或非正交多邊形，依 Revit 實測面積計入。",
                    "若審查機關要求純矩形乘積展開，可依幾何分割線微調斜角區域。");
            }

            totalFloorAreaAll = PermitAreaFormulaEngine.RoundHalfUp(totalFloorAreaAll, dec);
            int blockerCnt = result.Issues.Count(i => i.Severity == "BLOCKER");
            int warnCnt = result.Issues.Count(i => i.Severity == "WARNING");
            int infoCnt = result.Issues.Count(i => i.Severity == "INFO");

            result.Summary = new PermitAuditSummary
            {
                SiteAreaSqm = siteArea,
                BuildingCoverageAreaSqm = buildingCoverageAreaSqm,
                BuildingCoverageBasis = coverageBasis,
                ActualCoveragePct = actualCoveragePct,
                MaxCoveragePct = site.MaxBuildingCoveragePct,
                StatutoryFarSqm = statutoryFarSqm,
                BonusFarSqm = bonusFarSqm,
                MaxAllowedFarSqm = maxAllowedFarSqm,
                RawFarAreaSqm = rawFarTotal,
                ExcessBalconyCarryBackSqm = totalExcessBalcony,
                ExcessExempt15CarryBackSqm = excessExempt15,
                EffectiveFarAreaSqm = effectiveFarAreaSqm,
                ActualFarPct = actualFarPct,
                MaxFarPct = site.MaxFarPct,
                BonusFarPct = site.BonusFarPct,
                MaxAllowedFarPct = maxAllowedFarPct,
                PenthouseProjectedSqm = penthouseProjectedSqm,
                PenthouseTotalFloorSqm = penthouseTotalFloor,
                PenthouseAllowedSqm = penthouseAllowedSqm,
                ExcavationAreaSqm = excavationAreaSqm,
                ActualExcavationPct = actualExcavationPct,
                MaxExcavationPct = site.MaxExcavationRatePct,
                TotalFloorAreaSqm = totalFloorAreaAll,
                TotalAreaCount = validFarAreas.Count,
                FormulaTotalCount = result.FormulaItems.Count,
                FormulaDecomposedCount = decomposedCnt,
                FormulaMismatchCount = mismatchCnt,
                BlockerCount = blockerCnt,
                WarningCount = warnCnt,
                InfoCount = infoCnt
            };

            // Build 7-row statutory summary metric table
            result.MetricRows = new List<PermitMetricRow>
            {
                new PermitMetricRow
                {
                    MetricName = "1. 建築面積與建蔽率",
                    CodeArticle = "建技規 §1 第3款",
                    MeasuredValue = PermitAreaFormulaEngine.FmtComma(buildingCoverageAreaSqm, dec) + " m² (" + PermitAreaFormulaEngine.Fmt(actualCoveragePct, 2) + "%)",
                    LimitValue = siteArea > 0 ? ("<= " + PermitAreaFormulaEngine.Fmt(site.MaxBuildingCoveragePct, 2) + "% (" + PermitAreaFormulaEngine.FmtComma(siteArea * site.MaxBuildingCoveragePct / 100.0, dec) + " m²)") : "待補基地面積",
                    UtilizationText = (siteArea > 0 && site.MaxBuildingCoveragePct > 0) ? (PermitAreaFormulaEngine.Fmt(actualCoveragePct / site.MaxBuildingCoveragePct * 100.0, 1) + "%") : "-",
                    Status = covStatus,
                    FormulaNote = coverageBasis
                },
                new PermitMetricRow
                {
                    MetricName = "2. 實設容積與容積率",
                    CodeArticle = "建技規 §161",
                    MeasuredValue = PermitAreaFormulaEngine.FmtComma(effectiveFarAreaSqm, dec) + " m² (" + PermitAreaFormulaEngine.Fmt(actualFarPct, 2) + "%)",
                    LimitValue = siteArea > 0 ? ("<= " + PermitAreaFormulaEngine.Fmt(maxAllowedFarPct, 2) + "% (" + PermitAreaFormulaEngine.FmtComma(maxAllowedFarSqm, dec) + " m²)") : "待補基地面積",
                    UtilizationText = (siteArea > 0 && maxAllowedFarSqm > 0) ? (PermitAreaFormulaEngine.Fmt(effectiveFarAreaSqm / maxAllowedFarSqm * 100.0, 1) + "%") : "-",
                    Status = farStatus,
                    FormulaNote = "一般 " + PermitAreaFormulaEngine.FmtComma(rawFarTotal, dec) + " + 陽台回計 " + PermitAreaFormulaEngine.FmtComma(totalExcessBalcony, dec) + " + 15%回計 " + PermitAreaFormulaEngine.FmtComma(excessExempt15, dec)
                },
                new PermitMetricRow
                {
                    MetricName = "3. 免計容積 15% 上限",
                    CodeArticle = "建技規 §162-1(2)(3)",
                    MeasuredValue = PermitAreaFormulaEngine.FmtComma(totalExempt15, dec) + " m²",
                    LimitValue = siteArea > 0 ? ("<= " + PermitAreaFormulaEngine.FmtComma(cap15Sqm, dec) + " m²") : "待補基地面積",
                    UtilizationText = cap15Sqm > 0 ? (PermitAreaFormulaEngine.Fmt(util15Pct, 1) + "%") : "-",
                    Status = exempt15Status,
                    FormulaNote = "機電(" + PermitAreaFormulaEngine.FmtComma(mepTotal, dec) + ") + 梯廳安全梯(" + PermitAreaFormulaEngine.FmtComma(stairTotal, dec) + ") + 管委會(" + PermitAreaFormulaEngine.FmtComma(committeeTotal, dec) + ")"
                },
                new PermitMetricRow
                {
                    MetricName = "4. 各層陽台免計總和",
                    CodeArticle = "建技規 §1·§162-1(1)",
                    MeasuredValue = PermitAreaFormulaEngine.FmtComma(balconyTotal, dec) + " m² (超限 " + PermitAreaFormulaEngine.FmtComma(totalExcessBalcony, dec) + ")",
                    LimitValue = string.Equals(lim.BalconyCapBasis, "floor_area_10pct", StringComparison.OrdinalIgnoreCase) ? "每層 <= 該層 10% (或 8 m²) / 深 <= 2.0m" : "每層 <= 建面 1/8 (或 8 m²) / 深 <= 2.0m",
                    UtilizationText = result.BalconyRows.Count > 0 ? (result.BalconyRows.Count + " 層有陽台") : "0 層",
                    Status = totalExcessBalcony > 0.01 ? "WARNING" : "PASS",
                    FormulaNote = totalExcessBalcony > 0.01 ? "超標已計入實設容積" : "各層均符合免計限額"
                },
                new PermitMetricRow
                {
                    MetricName = "5. 屋頂突出物 1/8 檢討",
                    CodeArticle = "建技規 §1 第10款",
                    MeasuredValue = PermitAreaFormulaEngine.FmtComma(penthouseProjectedSqm, dec) + " m² (總樓板 " + PermitAreaFormulaEngine.FmtComma(penthouseTotalFloor, dec) + ")",
                    LimitValue = "<= " + PermitAreaFormulaEngine.FmtComma(penthouseAllowedSqm, dec) + " m²",
                    UtilizationText = penthouseAllowedSqm > 0 ? (PermitAreaFormulaEngine.Fmt(penthouseProjectedSqm / penthouseAllowedSqm * 100.0, 1) + "%") : "-",
                    Status = phStatus,
                    FormulaNote = "Max(建築面積×1/8, 25 m²)"
                },
                new PermitMetricRow
                {
                    MetricName = "6. 地下室開挖率檢討",
                    CodeArticle = "都計／建築管理規則",
                    MeasuredValue = PermitAreaFormulaEngine.FmtComma(excavationAreaSqm, dec) + " m² (" + PermitAreaFormulaEngine.Fmt(actualExcavationPct, 2) + "%)",
                    LimitValue = "<= " + PermitAreaFormulaEngine.Fmt(site.MaxExcavationRatePct, 2) + "%",
                    UtilizationText = (siteArea > 0 && site.MaxExcavationRatePct > 0) ? (PermitAreaFormulaEngine.Fmt(actualExcavationPct / site.MaxExcavationRatePct * 100.0, 1) + "%") : "-",
                    Status = excStatus,
                    FormulaNote = string.IsNullOrEmpty(excavationBasis) ? "尚無地下層資料" : excavationBasis
                },
                new PermitMetricRow
                {
                    MetricName = "7. 全棟總樓地板合計",
                    CodeArticle = "建照面積總表",
                    MeasuredValue = PermitAreaFormulaEngine.FmtComma(totalFloorAreaAll, dec) + " m²",
                    LimitValue = validFarAreas.Count + " 個有效區域 / " + result.FloorRows.Count + " 分層列",
                    UtilizationText = decomposedCnt + "/" + result.FormulaItems.Count + " 可算式展開",
                    Status = blockerCnt > 0 ? "BLOCKER" : (warnCnt > 0 ? "WARNING" : "PASS"),
                    FormulaNote = "停車避難合計 " + PermitAreaFormulaEngine.FmtComma(basementParkingTotal, dec) + " m²"
                }
            };

            return result;
        }
    }
}
