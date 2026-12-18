# 台灣建照面積／容積與免計上限 QA 及圖面生成套件（`area-calculation-qa`）

跨電腦可移植的台灣建造執照面積／容積檢核與執照圖面建置套件，依據 **《建築技術規則建築設計施工編》§1、§161、§162** 及 Revit `AreaScheme` 執照面積製圖規範打造。

支援三種使用模式，無需任何 hard-coded 路徑即可複製到任何同事電腦使用：
1. **Revit 2024 / 2025 / 2026 / 2027 原生視覺化按鈕外掛（`AreaCalculationQA`）**：免 AI、免 MCP、免安裝 Node.js。
2. **AI + `revit-mcp` 自動化審圖與製圖規則套件**：支援 Antigravity、Claude Code、Codex、Gemini CLI。
3. **純離線 JSON 快照引擎 & PDF／圖面人工審圖提示詞**。

---

## 快速開始（一）：同事電腦一鍵安裝 Revit 視覺化按鈕

1. 先關閉執行中的 Autodesk Revit，進入 `revit-addin\dist\`。
2. 雙擊執行 **`install-revit-addin.cmd`**（自動偵測 **Revit 2024 / 2025 / 2026 / 2027**，純 Windows Batch 不受 PowerShell 執行原則限制）。
3. 重開 Revit 後切換至上方頁籤 **`建照面積 QA`**，包含兩個功能面板：

| 面板名稱 | 按鈕名稱 | 模式與安全邊界 | 核心功能 |
|---|---|---|---|
| **法規與面積檢核** | **建照面積 法規檢核** | **100% 純唯讀**（零 Transaction） | 執行 `AC-01`~`AC-08` 八大檢核（建蔽率、容積率、§162 免計 15% 上限與管委會子上限、各層陽台上限與旋轉陽台 `2.0 m` 深度實測、屋突 `1/8`、地下開挖率、幾何算式對帳、跨方案對帳）、支援即時覆寫基地參數、雙擊定位元素、匯出**離線 HTML 儀表板**與**含活公式 6 工作表台灣建照 Excel 總表** |
| **法規與面積檢核** | **規則檔 資料夾** | **唯讀開啟目錄** | 開啟 `rules\*.json`，切換或客製全國標準版／台北市從嚴版／新專案範本 |
| **法規與面積檢核** | **開啟上次 HTML報告** | **唯讀開啟檔案** | 以瀏覽器開啟本次工作階段最新匯出的離線 HTML 儀表板 |
| **執照圖面建置** | **底盤與圖面 一鍵建置** | **預檢 ＋ 二次確認 ＋ 單一 Transaction** | 一鍵綁定 6 項標準共用參數、批次補建缺漏 `AreaPlan`、自動幾何分解並回寫 `建照計算式` 與 `面積算式編號`、建立並自動補齊缺漏 `AreaTag`、建立算式與彙總雙明細表、8 類標準配色方案、標準樣板、純圖例 `建照面積圖例 標示`、多欄總表 `建照面積法規與計算式總表`、各層 `TextNote` 及選用自動建照圖紙排版 |

> 移除外掛：雙擊執行 `revit-addin\dist\uninstall-revit-addin.cmd` 即可完整清除。

---

## 快速開始（二）：JSON 規則範本與測試驗證

規則檔位於 `skills/area-calculation-audit/rules/`（外掛對應於 `revit-addin/dist/rules/`）：
- **`tw-permit-national-standard.preset.json`**（預設）：全國通案建技規標準（建蔽 60%、容積 300%、免計 15%、陽台依建築面積 1/8 且深 `≤ 2.0 m`、屋突 `1/8`、開挖 70%）。
- **`tw-permit-taipei-strict.preset.json`**：台北市都審從嚴參考版（住三 45%/225%、90% 預警、陽台採該層樓地板 10%、管委會 `≤ 5%` 且 `≤ 100 m²`）。
- **`project-area-profile.template.json`**：新專案空白起手範本。

```bash
# 驗證 JSON 規則檔
node skills/area-calculation-audit/scripts/validate-rules.mjs

# 執行 Node.js 合成審圖與 Excel / HTML 完整性測試
node skills/area-calculation-audit/scripts/verify-area-audit.mjs

# 安裝跨平台 AI Skill / Plugin
node install/install.mjs --target antigravity-plugin
```
