# Area Calculation QA Suite — 台灣建照面積檢核與圖面寫入標準

1. **檢核純唯讀（0 Transaction）**：`AreaCalculationAuditEngine.cs`、`AreaRuleEvaluator.cs` 與 `area-audit-engine.mjs` 禁止任何寫入。
2. **建置隔離**：底盤建置與執照圖面生成僅能透過 **`底盤與圖面 一鍵建置`** 精靈，於二次確認後包入單一 `Transaction` 執行。
3. **建照數值嚴謹性**：
   - §162 免計 15% 超標與各層陽台超限須自動回計入實設容積；
   - 陽台突出深度採旋轉卡尺／正交拆解短邊偵測（門檻 `2.0 m`）；
   - 幾何計算式必須誠實對帳 Revit 實測面積（容差 `≤ 0.05 m²`），含弧線或不規則多邊形禁止偽造矩形算式。
4. **全離線與活公式報表**：HTML 儀表板不得含有任何外部網址；`.xlsx` 必須內建真實 Excel `<f>` 公式並通過 XML 解析驗證。
