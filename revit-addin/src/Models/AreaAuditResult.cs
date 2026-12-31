using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace AreaCalculationQA.Models
{
    public class PermitAreaBoundaryLoop
    {
        [JsonProperty("pointsMm")]
        public List<double[]> PointsMm { get; set; } = new List<double[]>();

        [JsonProperty("hasNonLinearEdge")]
        public bool HasNonLinearEdge { get; set; }
    }

    public class PermitAreaSnapshot
    {
        [JsonProperty("elementId")]
        public long ElementId { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; } = "";

        [JsonProperty("number")]
        public string Number { get; set; } = "";

        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("levelElevationM")]
        public double LevelElevationM { get; set; }

        [JsonProperty("building")]
        public string Building { get; set; } = "";

        [JsonProperty("explicitCategory")]
        public string ExplicitCategory { get; set; } = "";

        [JsonProperty("farStatusParam")]
        public string FarStatusParam { get; set; } = "";

        [JsonProperty("codeArticleParam")]
        public string CodeArticleParam { get; set; } = "";

        [JsonProperty("storedFormulaText")]
        public string StoredFormulaText { get; set; } = "";

        [JsonProperty("formulaCode")]
        public string FormulaCode { get; set; } = "";

        [JsonProperty("comments")]
        public string Comments { get; set; } = "";

        [JsonProperty("areaSqm")]
        public double AreaSqm { get; set; }

        [JsonProperty("isPlaced")]
        public bool IsPlaced { get; set; } = true;

        [JsonProperty("isEnclosed")]
        public bool IsEnclosed { get; set; } = true;

        [JsonProperty("viewId")]
        public long ViewId { get; set; }

        [JsonProperty("boundaryLoops")]
        public List<PermitAreaBoundaryLoop> BoundaryLoops { get; set; } = new List<PermitAreaBoundaryLoop>();
    }

    public class PermitAreaViewSnapshot
    {
        [JsonProperty("viewId")]
        public long ViewId { get; set; }

        [JsonProperty("viewName")]
        public string ViewName { get; set; } = "";

        [JsonProperty("levelName")]
        public string LevelName { get; set; } = "";

        [JsonProperty("scale")]
        public int Scale { get; set; }

        [JsonProperty("hasTemplate")]
        public bool HasTemplate { get; set; }

        [JsonProperty("templateName")]
        public string TemplateName { get; set; } = "";

        [JsonProperty("hasColorFillScheme")]
        public bool HasColorFillScheme { get; set; }

        [JsonProperty("colorFillSchemeName")]
        public string ColorFillSchemeName { get; set; } = "";

        [JsonProperty("placedAreaCountInLevel")]
        public int PlacedAreaCountInLevel { get; set; }

        [JsonProperty("taggedAreaCountInView")]
        public int TaggedAreaCountInView { get; set; }

        [JsonProperty("hasFormulaTextNote")]
        public bool HasFormulaTextNote { get; set; }
    }

    public class PermitLevelSnapshot
    {
        [JsonProperty("levelId")]
        public long LevelId { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; } = "";

        [JsonProperty("elevationM")]
        public double ElevationM { get; set; }
    }

    public class PermitModelSnapshot
    {
        [JsonProperty("documentTitle")]
        public string DocumentTitle { get; set; } = "";

        [JsonProperty("farSchemeFound")]
        public bool FarSchemeFound { get; set; }

        [JsonProperty("farSchemeName")]
        public string FarSchemeName { get; set; } = "";

        [JsonProperty("coverageSchemeFound")]
        public bool CoverageSchemeFound { get; set; }

        [JsonProperty("coverageSchemeName")]
        public string CoverageSchemeName { get; set; } = "";

        [JsonProperty("excavationSchemeFound")]
        public bool ExcavationSchemeFound { get; set; }

        [JsonProperty("excavationSchemeName")]
        public string ExcavationSchemeName { get; set; } = "";

        [JsonProperty("referenceSchemeFound")]
        public bool ReferenceSchemeFound { get; set; }

        [JsonProperty("referenceSchemeName")]
        public string ReferenceSchemeName { get; set; } = "";

        [JsonProperty("detectedSiteAreaSqm")]
        public double? DetectedSiteAreaSqm { get; set; }

        [JsonProperty("missingSharedParams")]
        public List<string> MissingSharedParams { get; set; } = new List<string>();

        [JsonProperty("modelLevels")]
        public List<PermitLevelSnapshot> ModelLevels { get; set; } = new List<PermitLevelSnapshot>();

        [JsonProperty("farAreas")]
        public List<PermitAreaSnapshot> FarAreas { get; set; } = new List<PermitAreaSnapshot>();

        [JsonProperty("coverageAreas")]
        public List<PermitAreaSnapshot> CoverageAreas { get; set; } = new List<PermitAreaSnapshot>();

        [JsonProperty("excavationAreas")]
        public List<PermitAreaSnapshot> ExcavationAreas { get; set; } = new List<PermitAreaSnapshot>();

        [JsonProperty("referenceLevelTotalsSqm")]
        public Dictionary<string, double> ReferenceLevelTotalsSqm { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        [JsonProperty("farAreaViews")]
        public List<PermitAreaViewSnapshot> FarAreaViews { get; set; } = new List<PermitAreaViewSnapshot>();

        [JsonProperty("hasPermitSchedule")]
        public bool HasPermitSchedule { get; set; }

        [JsonProperty("permitScheduleName")]
        public string PermitScheduleName { get; set; } = "";

        [JsonProperty("hasLegendView")]
        public bool HasLegendView { get; set; }

        [JsonProperty("legendViewName")]
        public string LegendViewName { get; set; } = "";

        [JsonProperty("runDrawingCheck")]
        public bool RunDrawingCheck { get; set; } = true;

        [JsonProperty("runReconciliationCheck")]
        public bool RunReconciliationCheck { get; set; } = true;
    }

    public class AreaAuditRunOptions
    {
        public string RulesFilePath { get; set; } = "";
        public long SelectedFarSchemeId { get; set; } = -1;
        public long SelectedCoverageSchemeId { get; set; } = -1;
        public long SelectedExcavationSchemeId { get; set; } = -1;
        public long SelectedReferenceSchemeId { get; set; } = -1;

        public double? SiteAreaSqmOverride { get; set; }
        public double? MaxCoveragePctOverride { get; set; }
        public double? MaxFarPctOverride { get; set; }
        public double? BonusFarPctOverride { get; set; }
        public double? MaxExcavationPctOverride { get; set; }

        public bool CheckDrawingStandards { get; set; } = true;
        public bool CheckReconciliation { get; set; } = true;
    }

    public class PermitFormulaItem
    {
        [JsonProperty("elementId")]
        public long ElementId { get; set; }

        [JsonProperty("viewId")]
        public long ViewId { get; set; }

        [JsonProperty("building")]
        public string Building { get; set; } = "";

        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("formulaCode")]
        public string FormulaCode { get; set; } = "";

        [JsonProperty("name")]
        public string Name { get; set; } = "";

        [JsonProperty("categoryKey")]
        public string CategoryKey { get; set; } = "";

        [JsonProperty("categoryName")]
        public string CategoryName { get; set; } = "";

        [JsonProperty("farBucket")]
        public string FarBucket { get; set; } = "";

        [JsonProperty("comments")]
        public string Comments { get; set; } = "";

        [JsonProperty("shapeType")]
        public string ShapeType { get; set; } = "";

        [JsonProperty("geometricFormula")]
        public string GeometricFormula { get; set; } = "";

        [JsonProperty("formulaAreaSqm")]
        public double FormulaAreaSqm { get; set; }

        [JsonProperty("modelAreaSqm")]
        public double ModelAreaSqm { get; set; }

        [JsonProperty("deltaSqm")]
        public double DeltaSqm { get; set; }

        [JsonProperty("isDecomposed")]
        public bool IsDecomposed { get; set; }

        [JsonProperty("withinTolerance")]
        public bool WithinTolerance { get; set; } = true;

        [JsonProperty("measuredShortSideM")]
        public double MeasuredShortSideM { get; set; }

        [JsonProperty("codeArticle")]
        public string CodeArticle { get; set; } = "";

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";

        [JsonProperty("undecomposedReason")]
        public string UndecomposedReason { get; set; } = "";
    }

    public class FloorAreaBreakdownRow
    {
        [JsonProperty("building")]
        public string Building { get; set; } = "";

        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("sortOrder")]
        public double SortOrder { get; set; }

        [JsonProperty("areaCount")]
        public int AreaCount { get; set; }

        [JsonProperty("farAreaSqm")]
        public double FarAreaSqm { get; set; }

        [JsonProperty("mepExemptSqm")]
        public double MepExemptSqm { get; set; }

        [JsonProperty("stairExemptSqm")]
        public double StairExemptSqm { get; set; }

        [JsonProperty("committeeExemptSqm")]
        public double CommitteeExemptSqm { get; set; }

        [JsonProperty("balconyAreaSqm")]
        public double BalconyAreaSqm { get; set; }

        [JsonProperty("balconyAllowedSqm")]
        public double BalconyAllowedSqm { get; set; }

        [JsonProperty("balconyExcessSqm")]
        public double BalconyExcessSqm { get; set; }

        [JsonProperty("penthouseAreaSqm")]
        public double PenthouseAreaSqm { get; set; }

        [JsonProperty("basementParkingSqm")]
        public double BasementParkingSqm { get; set; }

        [JsonProperty("voidAreaSqm")]
        public double VoidAreaSqm { get; set; }

        [JsonProperty("totalFloorAreaSqm")]
        public double TotalFloorAreaSqm { get; set; }

        [JsonProperty("effectiveFarSqm")]
        public double EffectiveFarSqm { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";

        [JsonProperty("floorFormulaSummary")]
        public string FloorFormulaSummary { get; set; } = "";
    }

    public class Exemption15Breakdown
    {
        [JsonProperty("statutoryFarSqm")]
        public double StatutoryFarSqm { get; set; }

        [JsonProperty("baseFarFor15Sqm")]
        public double BaseFarFor15Sqm { get; set; }

        [JsonProperty("cap15Sqm")]
        public double Cap15Sqm { get; set; }

        [JsonProperty("mepSqm")]
        public double MepSqm { get; set; }

        [JsonProperty("stairSqm")]
        public double StairSqm { get; set; }

        [JsonProperty("committeeSqm")]
        public double CommitteeSqm { get; set; }

        [JsonProperty("totalExempt15Sqm")]
        public double TotalExempt15Sqm { get; set; }

        [JsonProperty("excessExempt15Sqm")]
        public double ExcessExempt15Sqm { get; set; }

        [JsonProperty("utilizationPct")]
        public double UtilizationPct { get; set; }

        [JsonProperty("committeeLimitSqm")]
        public double CommitteeLimitSqm { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";
    }

    public class BalconyFloorCheckRow
    {
        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("floorBaseSqm")]
        public double FloorBaseSqm { get; set; }

        [JsonProperty("balconyAreaSqm")]
        public double BalconyAreaSqm { get; set; }

        [JsonProperty("allowedSqm")]
        public double AllowedSqm { get; set; }

        [JsonProperty("excessSqm")]
        public double ExcessSqm { get; set; }

        [JsonProperty("maxDepthM")]
        public double MaxDepthM { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";

        [JsonProperty("notes")]
        public string Notes { get; set; } = "";
    }

    public class PermitMetricRow
    {
        [JsonProperty("metricName")]
        public string MetricName { get; set; } = "";

        [JsonProperty("codeArticle")]
        public string CodeArticle { get; set; } = "";

        [JsonProperty("measuredValue")]
        public string MeasuredValue { get; set; } = "";

        [JsonProperty("limitValue")]
        public string LimitValue { get; set; } = "";

        [JsonProperty("utilizationText")]
        public string UtilizationText { get; set; } = "";

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";

        [JsonProperty("formulaNote")]
        public string FormulaNote { get; set; } = "";
    }

    public class PermitIssueItem
    {
        [JsonProperty("code")]
        public string Code { get; set; } = "";

        [JsonProperty("group")]
        public string Group { get; set; } = "";

        [JsonProperty("severity")]
        public string Severity { get; set; } = "INFO";

        [JsonProperty("track")]
        public string Track { get; set; } = "法規檢討";

        [JsonProperty("codeArticle")]
        public string CodeArticle { get; set; } = "";

        [JsonProperty("building")]
        public string Building { get; set; } = "";

        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("targetName")]
        public string TargetName { get; set; } = "";

        [JsonProperty("spaceLocation")]
        public string SpaceLocation { get; set; } = "";

        [JsonProperty("elementName")]
        public string ElementName { get; set; } = "";

        [JsonProperty("elementIdText")]
        public string ElementIdText { get; set; } = "";

        [JsonProperty("measuredValue")]
        public string MeasuredValue { get; set; } = "";

        [JsonProperty("limitValue")]
        public string LimitValue { get; set; } = "";

        [JsonProperty("message")]
        public string Message { get; set; } = "";

        [JsonProperty("suggestion")]
        public string Suggestion { get; set; } = "";

        [JsonProperty("viewId")]
        public long ViewId { get; set; }

        [JsonProperty("elementIds")]
        public List<long> ElementIds { get; set; } = new List<long>();
    }

    public class AreaReconciliationRow
    {
        [JsonProperty("level")]
        public string Level { get; set; } = "";

        [JsonProperty("permitTotalSqm")]
        public double PermitTotalSqm { get; set; }

        [JsonProperty("referenceAreaSqm")]
        public double ReferenceAreaSqm { get; set; }

        [JsonProperty("diffSqm")]
        public double DiffSqm { get; set; }

        [JsonProperty("diffPercent")]
        public double DiffPercent { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";

        [JsonProperty("notes")]
        public string Notes { get; set; } = "";
    }

    public class PermitAuditMeta
    {
        [JsonProperty("documentTitle")]
        public string DocumentTitle { get; set; } = "";

        [JsonProperty("profileName")]
        public string ProfileName { get; set; } = "";

        [JsonProperty("farSchemeName")]
        public string FarSchemeName { get; set; } = "";

        [JsonProperty("coverageSchemeName")]
        public string CoverageSchemeName { get; set; } = "";

        [JsonProperty("excavationSchemeName")]
        public string ExcavationSchemeName { get; set; } = "";

        [JsonProperty("referenceSchemeName")]
        public string ReferenceSchemeName { get; set; } = "";

        [JsonProperty("detectedSiteAreaSqm")]
        public double? DetectedSiteAreaSqm { get; set; }

        [JsonProperty("generatedAt")]
        public string GeneratedAt { get; set; } = "";

        [JsonProperty("elapsedMs")]
        public long ElapsedMs { get; set; }
    }

    public class PermitAuditSummary
    {
        [JsonProperty("siteAreaSqm")]
        public double SiteAreaSqm { get; set; }

        [JsonProperty("buildingCoverageAreaSqm")]
        public double BuildingCoverageAreaSqm { get; set; }

        [JsonProperty("buildingCoverageBasis")]
        public string BuildingCoverageBasis { get; set; } = "";

        [JsonProperty("actualCoveragePct")]
        public double ActualCoveragePct { get; set; }

        [JsonProperty("maxCoveragePct")]
        public double MaxCoveragePct { get; set; }

        [JsonProperty("statutoryFarSqm")]
        public double StatutoryFarSqm { get; set; }

        [JsonProperty("bonusFarSqm")]
        public double BonusFarSqm { get; set; }

        [JsonProperty("maxAllowedFarSqm")]
        public double MaxAllowedFarSqm { get; set; }

        [JsonProperty("rawFarAreaSqm")]
        public double RawFarAreaSqm { get; set; }

        [JsonProperty("excessBalconyCarryBackSqm")]
        public double ExcessBalconyCarryBackSqm { get; set; }

        [JsonProperty("excessExempt15CarryBackSqm")]
        public double ExcessExempt15CarryBackSqm { get; set; }

        [JsonProperty("effectiveFarAreaSqm")]
        public double EffectiveFarAreaSqm { get; set; }

        [JsonProperty("actualFarPct")]
        public double ActualFarPct { get; set; }

        [JsonProperty("maxFarPct")]
        public double MaxFarPct { get; set; }

        [JsonProperty("bonusFarPct")]
        public double BonusFarPct { get; set; }

        [JsonProperty("maxAllowedFarPct")]
        public double MaxAllowedFarPct { get; set; }

        [JsonProperty("penthouseProjectedSqm")]
        public double PenthouseProjectedSqm { get; set; }

        [JsonProperty("penthouseTotalFloorSqm")]
        public double PenthouseTotalFloorSqm { get; set; }

        [JsonProperty("penthouseAllowedSqm")]
        public double PenthouseAllowedSqm { get; set; }

        [JsonProperty("excavationAreaSqm")]
        public double ExcavationAreaSqm { get; set; }

        [JsonProperty("actualExcavationPct")]
        public double ActualExcavationPct { get; set; }

        [JsonProperty("maxExcavationPct")]
        public double MaxExcavationPct { get; set; }

        [JsonProperty("totalFloorAreaSqm")]
        public double TotalFloorAreaSqm { get; set; }

        [JsonProperty("totalAreaCount")]
        public int TotalAreaCount { get; set; }

        [JsonProperty("formulaTotalCount")]
        public int FormulaTotalCount { get; set; }

        [JsonProperty("formulaDecomposedCount")]
        public int FormulaDecomposedCount { get; set; }

        [JsonProperty("formulaMismatchCount")]
        public int FormulaMismatchCount { get; set; }

        [JsonProperty("blockerCount")]
        public int BlockerCount { get; set; }

        [JsonProperty("warningCount")]
        public int WarningCount { get; set; }

        [JsonProperty("infoCount")]
        public int InfoCount { get; set; }
    }

    public class PermitAuditResult
    {
        [JsonProperty("meta")]
        public PermitAuditMeta Meta { get; set; } = new PermitAuditMeta();

        [JsonProperty("summary")]
        public PermitAuditSummary Summary { get; set; } = new PermitAuditSummary();

        [JsonProperty("exemption15")]
        public Exemption15Breakdown Exemption15 { get; set; } = new Exemption15Breakdown();

        [JsonProperty("metricRows")]
        public List<PermitMetricRow> MetricRows { get; set; } = new List<PermitMetricRow>();

        [JsonProperty("issues")]
        public List<PermitIssueItem> Issues { get; set; } = new List<PermitIssueItem>();

        [JsonProperty("floorRows")]
        public List<FloorAreaBreakdownRow> FloorRows { get; set; } = new List<FloorAreaBreakdownRow>();

        [JsonProperty("balconyRows")]
        public List<BalconyFloorCheckRow> BalconyRows { get; set; } = new List<BalconyFloorCheckRow>();

        [JsonProperty("formulaItems")]
        public List<PermitFormulaItem> FormulaItems { get; set; } = new List<PermitFormulaItem>();

        [JsonProperty("reconciliations")]
        public List<AreaReconciliationRow> Reconciliations { get; set; } = new List<AreaReconciliationRow>();
    }

    public class AreaSchemeOption
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public int AreaCount { get; set; }
        public bool IsGrossBuildingArea { get; set; }

        public string DisplayText => Id <= 0 ? Name : $"{Name} ({AreaCount} 區)";
    }

    public class AreaSchemeDiscoveryResult
    {
        public string DocumentTitle { get; set; } = "";
        public List<AreaSchemeOption> Schemes { get; set; } = new List<AreaSchemeOption>();
        public long SuggestedFarSchemeId { get; set; } = -1;
        public long SuggestedCoverageSchemeId { get; set; } = -1;
        public long SuggestedExcavationSchemeId { get; set; } = -1;
        public long SuggestedReferenceSchemeId { get; set; } = -1;
        public double? DetectedSiteAreaSqm { get; set; }
        public string ParameterSummary { get; set; } = "";
    }
}
