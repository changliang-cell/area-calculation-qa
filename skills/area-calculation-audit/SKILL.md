---
name: area-calculation-audit
description: >-
  執行台灣建造執照面積／容積與免計上限 QA/QC 檢核（建蔽率、容積率、§162 免計 15% 上限與管委會子上限、
  各層陽台上限與 2.0 m 突出深度、屋突 1/8、地下開挖率、幾何計算式與跨方案對帳）及建照面積圖面底盤建置。
  當使用者提到建照面積、容積率檢核、免計 15%、陽台免計、屋突 1/8、開挖率、面積計算式總表或執照面積圖時啟用。
---

# 台灣建照面積／容積與免計上限 QA 技能（`area-calculation-audit`）

## 1. 適用情境與三種模式
- **Revit 獨立按鈕外掛（最推薦同事免 AI 使用）**：安裝 `revit-addin\dist\install-revit-addin.cmd` 後點選 **`建照面積 QA`** 頁籤。
- **AI + `revit-mcp` 模式**：唯讀讀取模型 `AreaScheme`、`Areas`、共用參數、邊界幾何與 `ViewSchedule` 產出快照 JSON，執行 `scripts/area-audit-engine.mjs`。
- **無 MCP / 離線通用模式**：直接閱讀建照面積計算表 PDF／Excel，依 [04-universal-manual-audit-prompt.md](./references/04-universal-manual-audit-prompt.md) 人工複核。

---

## 2. 標準執行 SOP（AI + `revit-mcp` 五步驟）
1. **確認地號／基地規則檔**：詢問或確認本案基地面積（`siteAreaSqm`）、法定建蔽率、基準與獎勵容積率、最大開挖率，選用 `rules/tw-permit-national-standard.preset.json` 或 `rules/tw-permit-taipei-strict.preset.json`（或客製專案 JSON）。
2. **唯讀採集模型面積與方案**：
   - 使用 `get_area_plan_info`、`query_elements`（`OST_Areas`）、`read_schedule`、`get_all_views` 收集各方案面積、共用參數值及幾何邊界頂點（不修改模型）。
   - 確認是否存在 `執照面積分類`、`容積計入狀態`、`免計法條代碼`、`建照面積棟別`、`建照計算式`、`面積算式編號` 6 項共用參數。
3. **執行離線檢核引擎**：
   - 將快照傳入 `node skills/area-calculation-audit/scripts/area-audit-engine.mjs --snapshot <raw.json> --rules <rule.json> --out <outDir>`。
   - 引擎自動產出 `area-qa-report.html`（離線互動儀表板）與 `area-qa-signoff.xlsx`（含 `<f>` 活公式 6 工作表台灣建照總表）。
4. **判讀 `AC-01` ~ `AC-08` 異常**：
   - 先排除 `BLOCKER`（建蔽/容積/屋突/開挖超限、未放置/未封閉 Area、未知分類、漏層）；
   - 再複核 `WARNING`（§162 15% 或陽台超標回計、陽台深度 > 2.0 m、算式精度／圖面漂移、缺漏標籤）。
5. **底盤與執照圖面建置（需經使用者明確確認）**：
   - 依 [02-revit-permit-area-sop.md](./references/02-revit-permit-area-sop.md) 引導或協助建立 `AreaScheme`、綁定 `templates/AreaCalculation_SharedParams.txt`、建立視圖／配色／標籤／明細表／圖例與各層計算式 `TextNote`。

---

## 3. 參考手冊清單
- 法規基準手冊：[references/01-tw-permit-area-regulations.md](./references/01-tw-permit-area-regulations.md)
- Revit 製圖與底盤 SOP：[references/02-revit-permit-area-sop.md](./references/02-revit-permit-area-sop.md)
- 八大檢核群組細則 (`AC-01`~`AC-08`)：[references/03-audit-checklist-ac01-ac08.md](./references/03-audit-checklist-ac01-ac08.md)
- 無 MCP 通用人工審圖提示詞：[references/04-universal-manual-audit-prompt.md](./references/04-universal-manual-audit-prompt.md)
