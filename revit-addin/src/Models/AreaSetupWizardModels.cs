using System.Collections.Generic;

namespace AreaCalculationQA.Models
{
    public class MissingPermitLevelItem
    {
        public long LevelId { get; set; }
        public string LevelName { get; set; } = "";
        public double ElevationM { get; set; }
        public bool IsSelected { get; set; } = true;

        public string DisplayText => $"{LevelName} ({ElevationM:F2}m)";
    }

    public class TitleBlockChoice
    {
        public long Id { get; set; }
        public string DisplayName { get; set; } = "";
    }

    public class AreaSetupPreflightState
    {
        public string DocumentTitle { get; set; } = "";
        public bool FarSchemeExists { get; set; }
        public long FarSchemeId { get; set; } = -1;
        public string FarSchemeName { get; set; } = "";

        public bool CategoryParamBound { get; set; }
        public bool FarStatusParamBound { get; set; }
        public bool CodeArticleParamBound { get; set; }
        public bool BuildingParamBound { get; set; }
        public bool FormulaTextParamBound { get; set; }
        public bool FormulaCodeParamBound { get; set; }

        public int BoundParamCount =>
            (CategoryParamBound ? 1 : 0) +
            (FarStatusParamBound ? 1 : 0) +
            (CodeArticleParamBound ? 1 : 0) +
            (BuildingParamBound ? 1 : 0) +
            (FormulaTextParamBound ? 1 : 0) +
            (FormulaCodeParamBound ? 1 : 0);

        public bool DetailScheduleExists { get; set; }
        public string ExistingDetailScheduleName { get; set; } = "";
        public bool SummaryScheduleExists { get; set; }
        public string ExistingSummaryScheduleName { get; set; } = "";

        public bool ColorFillSchemeExists { get; set; }
        public string ExistingColorFillName { get; set; } = "";

        public bool ViewTemplateExists { get; set; }
        public string ExistingViewTemplateName { get; set; } = "";

        public bool AreaTagExists { get; set; }
        public string ExistingAreaTagName { get; set; } = "";

        public bool PureLegendViewExists { get; set; }
        public string ExistingPureLegendName { get; set; } = "";
        public bool HasAnyBaseLegendInModel { get; set; }

        public bool SummaryFormulaViewExists { get; set; }
        public string ExistingSummaryFormulaViewName { get; set; } = "";

        public int FarAreaPlanViewCount { get; set; }
        public int TotalModelLevelCount { get; set; }
        public int PlacedFarAreaCount { get; set; }

        public string SharedParamsFilePath { get; set; } = "";
        public bool SharedParamsFileExists { get; set; }

        public List<AreaSchemeOption> AvailableSchemes { get; set; } = new List<AreaSchemeOption>();
        public List<MissingPermitLevelItem> MissingAreaPlanLevels { get; set; } = new List<MissingPermitLevelItem>();
        public List<TitleBlockChoice> TitleBlocks { get; set; } = new List<TitleBlockChoice>();
    }

    public class AreaSetupExecutionOptions
    {
        public string RulesFilePath { get; set; } = "";
        public string SharedParamsFilePath { get; set; } = "";
        public long TargetAreaSchemeId { get; set; } = -1;

        public bool BindSharedParameters { get; set; } = true;
        public bool CreateMissingAreaPlans { get; set; } = true;
        public int DefaultViewScale { get; set; } = 200;
        public List<long> SelectedMissingLevelIds { get; set; } = new List<long>();

        public bool WriteAreaFormulaParameters { get; set; } = true;
        public bool OverwriteExistingFormulaCodes { get; set; } = false;

        public bool CreatePermitAreaTag { get; set; } = true;
        public bool AutoPlaceMissingAreaTags { get; set; } = true;

        public bool CreateSchedules { get; set; } = true;
        public bool ConfigureColorFill { get; set; } = true;
        public bool ApplyColorFillToExistingViews { get; set; } = true;

        public bool CreateOrUpdateViewTemplate { get; set; } = true;
        public bool HideBoundaryLinesInTemplate { get; set; } = true;
        public bool ApplyTemplateToAreaViews { get; set; } = true;

        public bool CreatePureLegendView { get; set; } = true;
        public bool OverwriteLegendContent { get; set; } = false;

        public bool CreateSummaryFormulaView { get; set; } = true;
        public bool WriteFloorFormulaTextNotes { get; set; } = true;
        public string FormulaStyle { get; set; } = "permit_detailed";

        public bool CreatePermitSheet { get; set; } = false;
        public long SelectedTitleBlockId { get; set; } = -1;
        public string SheetNumberPrefix { get; set; } = "A1-面積";
    }

    public class AreaSetupExecutionResult
    {
        public bool Succeeded { get; set; }
        public string ErrorMessage { get; set; } = "";
        public List<string> Logs { get; set; } = new List<string>();
    }
}
