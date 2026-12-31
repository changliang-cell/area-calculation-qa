using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace AreaCalculationQA.Models
{
    public class SitePermitConfig
    {
        [JsonProperty("siteAreaSqm")]
        public double SiteAreaSqm { get; set; } = 1000.0;

        [JsonProperty("maxBuildingCoveragePct")]
        public double MaxBuildingCoveragePct { get; set; } = 60.0;

        [JsonProperty("maxFarPct")]
        public double MaxFarPct { get; set; } = 300.0;

        [JsonProperty("bonusFarPct")]
        public double BonusFarPct { get; set; } = 0.0;

        [JsonProperty("maxExcavationRatePct")]
        public double MaxExcavationRatePct { get; set; } = 70.0;

        [JsonProperty("exemptionBaseMode")]
        public string ExemptionBaseMode { get; set; } = "statutory";

        [JsonProperty("warningUtilizationPct")]
        public double WarningUtilizationPct { get; set; } = 95.0;
    }

    public class PermitRegulatoryLimits
    {
        [JsonProperty("exemption15CapRatio")]
        public double Exemption15CapRatio { get; set; } = 0.15;

        [JsonProperty("committeeMaxRatio")]
        public double CommitteeMaxRatio { get; set; } = 0.05;

        [JsonProperty("committeeMaxSqm")]
        public double CommitteeMaxSqm { get; set; } = 0.0;

        [JsonProperty("balconyCapBasis")]
        public string BalconyCapBasis { get; set; } = "building_area_one_eighth";

        [JsonProperty("balconyBuildingAreaRatio")]
        public double BalconyBuildingAreaRatio { get; set; } = 0.125;

        [JsonProperty("balconyFloorAreaRatio")]
        public double BalconyFloorAreaRatio { get; set; } = 0.10;

        [JsonProperty("balconyMinExemptSqm")]
        public double BalconyMinExemptSqm { get; set; } = 8.0;

        [JsonProperty("balconyMaxDepthM")]
        public double BalconyMaxDepthM { get; set; } = 2.0;

        [JsonProperty("balconyDepthToleranceM")]
        public double BalconyDepthToleranceM { get; set; } = 0.03;

        [JsonProperty("penthouseMaxRatioOfBuildingArea")]
        public double PenthouseMaxRatioOfBuildingArea { get; set; } = 0.125;

        [JsonProperty("penthouseMinAllowedSqm")]
        public double PenthouseMinAllowedSqm { get; set; } = 25.0;

        [JsonProperty("carryBackExcessToFar")]
        public bool CarryBackExcessToFar { get; set; } = true;
    }

    public class AreaSchemePatternsConfig
    {
        [JsonProperty("farAreaSchemePatterns")]
        public List<string> FarAreaSchemePatterns { get; set; } = new List<string>
        {
            "容積", "樓地板", "建照面積", "執照面積", "Gross Building", "總樓地板", "面積計算"
        };

        [JsonProperty("buildingCoverageSchemePatterns")]
        public List<string> BuildingCoverageSchemePatterns { get; set; } = new List<string>
        {
            "建築面積", "建蔽", "Building Area"
        };

        [JsonProperty("excavationSchemePatterns")]
        public List<string> ExcavationSchemePatterns { get; set; } = new List<string>
        {
            "開挖", "地下室開挖", "Excavation"
        };

        [JsonProperty("referenceSchemePatterns")]
        public List<string> ReferenceSchemePatterns { get; set; } = new List<string>
        {
            "防火區劃", "總樓地板", "Gross Building", "參考"
        };
    }

    public class AreaParameterAliases
    {
        [JsonProperty("category")]
        public List<string> Category { get; set; } = new List<string> { "執照面積分類", "面積分類", "空間類型", "區域類型" };

        [JsonProperty("farStatus")]
        public List<string> FarStatus { get; set; } = new List<string> { "容積計入狀態", "容積狀態" };

        [JsonProperty("codeArticle")]
        public List<string> CodeArticle { get; set; } = new List<string> { "免計法條代碼", "法條依據" };

        [JsonProperty("building")]
        public List<string> Building { get; set; } = new List<string> { "建照面積棟別", "防火區劃棟別", "棟別" };

        [JsonProperty("formulaText")]
        public List<string> FormulaText { get; set; } = new List<string> { "建照計算式", "面積計算式", "計算式" };

        [JsonProperty("formulaCode")]
        public List<string> FormulaCode { get; set; } = new List<string> { "面積算式編號", "編號", "Number" };
    }

    public class AreaCategoryDefinition
    {
        [JsonProperty("canonicalName")]
        public string CanonicalName { get; set; } = "";

        [JsonProperty("farBucket")]
        public string FarBucket { get; set; } = "FAR";

        [JsonProperty("farStatusLabel")]
        public string FarStatusLabel { get; set; } = "計入容積";

        [JsonProperty("codeArticle")]
        public string CodeArticle { get; set; } = "";

        [JsonProperty("codePrefix")]
        public string CodePrefix { get; set; } = "A";

        [JsonProperty("keywords")]
        public List<string> Keywords { get; set; } = new List<string>();

        [JsonProperty("rgb")]
        public List<int> Rgb { get; set; } = new List<int> { 186, 230, 253 };

        [JsonProperty("fillPatternNames")]
        public List<string> FillPatternNames { get; set; } = new List<string>();
    }

    public class PermitFormulaStandardsConfig
    {
        [JsonProperty("decimals")]
        public int Decimals { get; set; } = 2;

        [JsonProperty("areaToleranceSqm")]
        public double AreaToleranceSqm { get; set; } = 0.05;

        [JsonProperty("angleToleranceDeg")]
        public double AngleToleranceDeg { get; set; } = 1.0;

        [JsonProperty("areaUnitLabel")]
        public string AreaUnitLabel { get; set; } = "m²";

        [JsonProperty("enableOrthogonalDecomposition")]
        public bool EnableOrthogonalDecomposition { get; set; } = true;

        [JsonProperty("includeInnerLoopDeduction")]
        public bool IncludeInnerLoopDeduction { get; set; } = true;

        [JsonProperty("defaultFormulaStyle")]
        public string DefaultFormulaStyle { get; set; } = "permit_detailed";

        [JsonProperty("requireFormulaNoteInViews")]
        public bool RequireFormulaNoteInViews { get; set; } = true;
    }

    public class PermitDrawingStandardsConfig
    {
        [JsonProperty("expectedViewTemplatePatterns")]
        public List<string> ExpectedViewTemplatePatterns { get; set; } = new List<string> { "執照面積", "建照面積", "面積計算" };

        [JsonProperty("expectedLegendNamePatterns")]
        public List<string> ExpectedLegendNamePatterns { get; set; } = new List<string> { "建照面積", "面積圖例" };

        [JsonProperty("expectedSchedulePatterns")]
        public List<string> ExpectedSchedulePatterns { get; set; } = new List<string> { "建照", "面積算式", "容積" };
    }

    public class AreaReconciliationConfig
    {
        [JsonProperty("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonProperty("toleranceSqm")]
        public double ToleranceSqm { get; set; } = 1.0;

        [JsonProperty("tolerancePercent")]
        public double TolerancePercent { get; set; } = 1.0;

        [JsonProperty("checkMissingFloors")]
        public bool CheckMissingFloors { get; set; } = true;

        [JsonProperty("minRefFloorAreaSqm")]
        public double MinRefFloorAreaSqm { get; set; } = 5.0;
    }

    public class AreaCalculationRules
    {
        [JsonProperty("profileName")]
        public string ProfileName { get; set; } = "台灣建照面積檢討標準版";

        [JsonProperty("description")]
        public string Description { get; set; } = "";

        [JsonProperty("siteConfig")]
        public SitePermitConfig SiteConfig { get; set; } = new SitePermitConfig();

        [JsonProperty("regulatoryLimits")]
        public PermitRegulatoryLimits RegulatoryLimits { get; set; } = new PermitRegulatoryLimits();

        [JsonProperty("schemePatterns")]
        public AreaSchemePatternsConfig SchemePatterns { get; set; } = new AreaSchemePatternsConfig();

        [JsonProperty("parameterAliases")]
        public AreaParameterAliases ParameterAliases { get; set; } = new AreaParameterAliases();

        [JsonProperty("categoryDefinitions")]
        public Dictionary<string, AreaCategoryDefinition> CategoryDefinitions { get; set; }
            = CreateDefaultCategoryDefinitions();

        [JsonProperty("formulaStandards")]
        public PermitFormulaStandardsConfig FormulaStandards { get; set; } = new PermitFormulaStandardsConfig();

        [JsonProperty("drawingStandards")]
        public PermitDrawingStandardsConfig DrawingStandards { get; set; } = new PermitDrawingStandardsConfig();

        [JsonProperty("reconciliation")]
        public AreaReconciliationConfig Reconciliation { get; set; } = new AreaReconciliationConfig();

        public static Dictionary<string, AreaCategoryDefinition> CreateDefaultCategoryDefinitions()
        {
            return new Dictionary<string, AreaCategoryDefinition>(StringComparer.OrdinalIgnoreCase)
            {
                ["FAR_COUNTED"] = new AreaCategoryDefinition
                {
                    CanonicalName = "計入容積樓地板",
                    FarBucket = "FAR",
                    FarStatusLabel = "計入容積",
                    CodeArticle = "建技規 §161",
                    CodePrefix = "F",
                    Keywords = new List<string> { "計入容積", "居室", "商業", "辦公", "住宅", "一般樓地板", "室內", "廳", "客房", "商場", "店鋪", "餐飲", "餐廳", "看台", "座席", "觀眾席", "半戶外", "儲藏", "倉庫", "廁", "盥洗", "茶水", "走道", "走廊", "門廳", "大廳", "後勤", "更衣", "會議", "廚房", "備餐", "行政", "管理", "FAR" },
                    Rgb = new List<int> { 186, 230, 253 },
                    FillPatternNames = new List<string> { "<單色填滿>", "Solid fill", "單色填滿" }
                },
                ["EXEMPT_15_MEP"] = new AreaCategoryDefinition
                {
                    CanonicalName = "免計容積-機電空間",
                    FarBucket = "EXEMPT_15_MEP",
                    FarStatusLabel = "免計15%",
                    CodeArticle = "建技規 §162-1(2)",
                    CodePrefix = "M",
                    Keywords = new List<string> { "機電", "機房", "配電", "變電", "水箱", "空調", "管道", "排煙", "排煙管道", "風道", "管道間", "風機", "弱電", "給排水", "消防", "MEP" },
                    Rgb = new List<int> { 253, 230, 138 },
                    FillPatternNames = new List<string> { "對角向上 3mm", "Diagonal up", "鋼" }
                },
                ["EXEMPT_15_STAIR"] = new AreaCategoryDefinition
                {
                    CanonicalName = "免計容積-安全梯梯廳",
                    FarBucket = "EXEMPT_15_STAIR",
                    FarStatusLabel = "免計15%",
                    CodeArticle = "建技規 §162-1(2)",
                    CodePrefix = "S",
                    Keywords = new List<string> { "安全梯", "梯廳", "排煙室", "緊急昇降機", "電梯間", "戶外梯", "室外梯", "直通梯", "逃生梯", "Stair", "Lobby" },
                    Rgb = new List<int> { 254, 215, 170 },
                    FillPatternNames = new List<string> { "對角向下 3mm", "Diagonal down", "對角交叉填充線 3mm" }
                },
                ["EXEMPT_15_COMMITTEE"] = new AreaCategoryDefinition
                {
                    CanonicalName = "免計容積-管委會空間",
                    FarBucket = "EXEMPT_15_COMMITTEE",
                    FarStatusLabel = "免計15%",
                    CodeArticle = "建技規 §162-1(3)",
                    CodePrefix = "C",
                    Keywords = new List<string> { "管委會", "管理委員會", "管理服務", "警衛", "交誼" },
                    Rgb = new List<int> { 221, 214, 254 },
                    FillPatternNames = new List<string> { "水平線 3mm", "Horizontal" }
                },
                ["EXEMPT_BALCONY"] = new AreaCategoryDefinition
                {
                    CanonicalName = "陽台面積",
                    FarBucket = "EXEMPT_BALCONY",
                    FarStatusLabel = "免計陽台",
                    CodeArticle = "建技規 §1·§162-1(1)",
                    CodePrefix = "B",
                    Keywords = new List<string> { "陽台", "陽臺", "花台", "Balcony" },
                    Rgb = new List<int> { 167, 243, 208 },
                    FillPatternNames = new List<string> { "對角交叉填充線 3mm", "Crosshatch" }
                },
                ["EXEMPT_PENTHOUSE"] = new AreaCategoryDefinition
                {
                    CanonicalName = "屋頂突出物",
                    FarBucket = "EXEMPT_PENTHOUSE",
                    FarStatusLabel = "免計屋突",
                    CodeArticle = "建技規 §1 第10款",
                    CodePrefix = "P",
                    Keywords = new List<string> { "屋突", "屋頂突出物", "水箱層", "機房層", "Penthouse", "PRF" },
                    Rgb = new List<int> { 251, 207, 232 },
                    FillPatternNames = new List<string> { "交叉線 3mm", "Grid" }
                },
                ["EXEMPT_BASEMENT_PARKING"] = new AreaCategoryDefinition
                {
                    CanonicalName = "地下停車防空避難",
                    FarBucket = "EXEMPT_BASEMENT_PARKING",
                    FarStatusLabel = "免計地下停車",
                    CodeArticle = "建技規 §162-1(4)",
                    CodePrefix = "K",
                    Keywords = new List<string> { "停車", "車道", "防空", "避難", "機車", "裝卸", "Parking", "Shelter" },
                    Rgb = new List<int> { 203, 213, 225 },
                    FillPatternNames = new List<string> { "鋼", "Steel" }
                },
                ["NON_FLOOR_VOID"] = new AreaCategoryDefinition
                {
                    CanonicalName = "不計樓地板挑空",
                    FarBucket = "NON_FLOOR_VOID",
                    FarStatusLabel = "不計樓地板",
                    CodeArticle = "建技規 §1 第5款",
                    CodePrefix = "V",
                    Keywords = new List<string> { "挑空", "中庭", "天井", "Void", "Atrium" },
                    Rgb = new List<int> { 241, 245, 249 },
                    FillPatternNames = new List<string> { "點狀 3mm", "Dots" }
                },
                ["BUILDING_COVERAGE"] = new AreaCategoryDefinition
                {
                    CanonicalName = "建築面積（建蔽率）",
                    FarBucket = "BUILDING_COVERAGE",
                    FarStatusLabel = "建蔽檢討",
                    CodeArticle = "建技規 §1 第3款",
                    CodePrefix = "G",
                    Keywords = new List<string> { "建築面積", "建蔽", "投影面積", "Coverage" },
                    Rgb = new List<int> { 147, 197, 253 },
                    FillPatternNames = new List<string> { "<單色填滿>", "Solid fill" }
                },
                ["EXCAVATION"] = new AreaCategoryDefinition
                {
                    CanonicalName = "地下開挖面積",
                    FarBucket = "EXCAVATION",
                    FarStatusLabel = "開挖檢討",
                    CodeArticle = "開挖率檢討",
                    CodePrefix = "E",
                    Keywords = new List<string> { "開挖", "擋土", "連續壁", "Excavation" },
                    Rgb = new List<int> { 217, 249, 157 },
                    FillPatternNames = new List<string> { "對角交叉填充線 3mm", "Crosshatch" }
                }
            };
        }

        public static AreaCalculationRules LoadFromFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                throw new FileNotFoundException("找不到建照面積規則 JSON 檔案。", path);
            }
            string raw = File.ReadAllText(path, Encoding.UTF8);
            AreaCalculationRules rules = JsonConvert.DeserializeObject<AreaCalculationRules>(raw) ?? new AreaCalculationRules();
            if (rules.SiteConfig == null) rules.SiteConfig = new SitePermitConfig();
            if (rules.RegulatoryLimits == null) rules.RegulatoryLimits = new PermitRegulatoryLimits();
            if (rules.SchemePatterns == null) rules.SchemePatterns = new AreaSchemePatternsConfig();
            if (rules.ParameterAliases == null) rules.ParameterAliases = new AreaParameterAliases();
            if (rules.CategoryDefinitions == null || rules.CategoryDefinitions.Count == 0)
            {
                rules.CategoryDefinitions = CreateDefaultCategoryDefinitions();
            }
            if (rules.FormulaStandards == null) rules.FormulaStandards = new PermitFormulaStandardsConfig();
            if (rules.DrawingStandards == null) rules.DrawingStandards = new PermitDrawingStandardsConfig();
            if (rules.Reconciliation == null) rules.Reconciliation = new AreaReconciliationConfig();
            return rules;
        }

        public AreaCalculationRules Clone()
        {
            string json = JsonConvert.SerializeObject(this);
            return JsonConvert.DeserializeObject<AreaCalculationRules>(json) ?? new AreaCalculationRules();
        }

        public static Regex ToRegex(string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return null;
            RegexOptions opts = RegexOptions.Compiled;
            string body = pattern;
            if (body.StartsWith("(?i)", StringComparison.Ordinal))
            {
                opts |= RegexOptions.IgnoreCase;
                body = body.Substring(4);
            }
            return new Regex(body, opts);
        }

        public string ResolveExplicitCategoryKey(string categoryParam)
        {
            if (string.IsNullOrWhiteSpace(categoryParam) || CategoryDefinitions == null) return null;
            string t = categoryParam.Trim();

            foreach (KeyValuePair<string, AreaCategoryDefinition> kv in CategoryDefinitions)
            {
                if (string.Equals(kv.Key, t, StringComparison.OrdinalIgnoreCase)) return kv.Key;
                if (kv.Value != null && string.Equals(kv.Value.CanonicalName, t, StringComparison.OrdinalIgnoreCase)) return kv.Key;
            }

            foreach (KeyValuePair<string, AreaCategoryDefinition> kv in CategoryDefinitions)
            {
                if (kv.Value == null) continue;
                if (!string.IsNullOrWhiteSpace(kv.Value.CanonicalName) &&
                    t.IndexOf(kv.Value.CanonicalName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return kv.Key;
                }
                if (kv.Value.Keywords != null)
                {
                    foreach (string kw in kv.Value.Keywords)
                    {
                        if (!string.IsNullOrWhiteSpace(kw) && t.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return kv.Key;
                        }
                    }
                }
            }
            return null;
        }

        public string InferCategoryKeyFromText(string name, string comments, string levelName)
        {
            string combined = ((name ?? "") + " " + (comments ?? "")).Trim();
            if (CategoryDefinitions != null && !string.IsNullOrEmpty(combined))
            {
                // Prioritize specific exemption categories before broad FAR_COUNTED keywords
                string[] orderedKeys = new[]
                {
                    "EXEMPT_BALCONY",
                    "EXEMPT_PENTHOUSE",
                    "EXEMPT_BASEMENT_PARKING",
                    "EXEMPT_15_COMMITTEE",
                    "EXEMPT_15_MEP",
                    "EXEMPT_15_STAIR",
                    "NON_FLOOR_VOID",
                    "BUILDING_COVERAGE",
                    "EXCAVATION",
                    "FAR_COUNTED"
                };

                foreach (string key in orderedKeys)
                {
                    if (!CategoryDefinitions.TryGetValue(key, out AreaCategoryDefinition def) || def == null || def.Keywords == null)
                        continue;
                    foreach (string kw in def.Keywords)
                    {
                        if (!string.IsNullOrWhiteSpace(kw) && combined.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return key;
                        }
                    }
                }

                foreach (KeyValuePair<string, AreaCategoryDefinition> kv in CategoryDefinitions)
                {
                    if (kv.Value == null || kv.Value.Keywords == null) continue;
                    foreach (string kw in kv.Value.Keywords)
                    {
                        if (!string.IsNullOrWhiteSpace(kw) && combined.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return kv.Key;
                        }
                    }
                }
            }

            if (IsPenthouseLevel(levelName))
            {
                return "EXEMPT_PENTHOUSE";
            }

            return "UNKNOWN";
        }

        public string GetCategoryBucket(string categoryKey)
        {
            if (string.IsNullOrWhiteSpace(categoryKey) || CategoryDefinitions == null) return "UNKNOWN";
            if (CategoryDefinitions.TryGetValue(categoryKey, out AreaCategoryDefinition def) && def != null && !string.IsNullOrWhiteSpace(def.FarBucket))
            {
                return def.FarBucket.Trim().ToUpperInvariant();
            }
            return "UNKNOWN";
        }

        public string GetCategoryCanonicalName(string categoryKey)
        {
            if (string.IsNullOrWhiteSpace(categoryKey) || CategoryDefinitions == null) return "未分類";
            if (CategoryDefinitions.TryGetValue(categoryKey, out AreaCategoryDefinition def) && def != null && !string.IsNullOrWhiteSpace(def.CanonicalName))
            {
                return def.CanonicalName.Trim();
            }
            return categoryKey;
        }

        public string GetCategoryCodePrefix(string categoryKey)
        {
            if (!string.IsNullOrWhiteSpace(categoryKey) && CategoryDefinitions != null &&
                CategoryDefinitions.TryGetValue(categoryKey, out AreaCategoryDefinition def) &&
                def != null && !string.IsNullOrWhiteSpace(def.CodePrefix))
            {
                return def.CodePrefix.Trim().ToUpperInvariant();
            }
            return "A";
        }

        public string GetCategoryArticle(string categoryKey)
        {
            if (!string.IsNullOrWhiteSpace(categoryKey) && CategoryDefinitions != null &&
                CategoryDefinitions.TryGetValue(categoryKey, out AreaCategoryDefinition def) &&
                def != null && !string.IsNullOrWhiteSpace(def.CodeArticle))
            {
                return def.CodeArticle.Trim();
            }
            return "";
        }

        public static bool IsBasementLevel(string levelName)
        {
            if (string.IsNullOrWhiteSpace(levelName)) return false;
            return Regex.IsMatch(levelName, @"(?i)(?:^|\b)B\s*\d+|地下\s*\d*") ;
        }

        public static bool IsPenthouseLevel(string levelName)
        {
            if (string.IsNullOrWhiteSpace(levelName)) return false;
            return Regex.IsMatch(levelName, @"(?i)(?:屋突|PRF|PH\s*\d*|\bR\s*\d+\s*F?\b)");
        }

        public static bool IsRoofLevel(string levelName)
        {
            if (string.IsNullOrWhiteSpace(levelName)) return false;
            if (IsPenthouseLevel(levelName)) return true;
            return Regex.IsMatch(levelName, @"(?i)(?:^|\b)RF(?:L)?(?:\b|$)|屋頂層?");
        }

        public static int? ParseFloorNumber(string levelName)
        {
            if (string.IsNullOrWhiteSpace(levelName)) return null;
            if (IsPenthouseLevel(levelName))
            {
                Match pm = Regex.Match(levelName, @"(?i)(?:R|PH|屋突)\s*(\d+)");
                if (pm.Success && int.TryParse(pm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pn))
                {
                    return 1000 + pn;
                }
                return 1000;
            }
            if (Regex.IsMatch(levelName, @"(?i)(?:^|\b)RF(?:L)?(?:\b|$)|屋頂"))
            {
                return 999;
            }
            Match bm = Regex.Match(levelName, @"(?i)(?:B|地下)\s*(\d+)");
            if (bm.Success && int.TryParse(bm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bn))
            {
                return -bn;
            }
            Match fm = Regex.Match(levelName, @"(?i)(\d+)\s*F");
            if (fm.Success && int.TryParse(fm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fn))
            {
                return fn;
            }
            Match dm = Regex.Match(levelName, @"(\d+)");
            if (dm.Success && int.TryParse(dm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dn))
            {
                return dn;
            }
            return null;
        }

        public static string NormalizeShortFloorToken(string levelName)
        {
            if (string.IsNullOrWhiteSpace(levelName)) return "X";
            if (IsPenthouseLevel(levelName))
            {
                Match pm = Regex.Match(levelName, @"(?i)(?:R|PH|屋突)\s*(\d+)");
                return pm.Success ? ("R" + pm.Groups[1].Value + "F") : "RF";
            }
            Match bm = Regex.Match(levelName, @"(?i)(?:B|地下)\s*(\d+)");
            if (bm.Success) return "B" + bm.Groups[1].Value + "F";
            Match fm = Regex.Match(levelName, @"(?i)(\d+)\s*F");
            if (fm.Success) return fm.Groups[1].Value + "F";
            return levelName.Trim();
        }
    }
}
