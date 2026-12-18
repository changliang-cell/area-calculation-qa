# 八大建照面積檢核群組細則（`AC-01` ~ `AC-08`）

| 群組 | 規則碼範例 | 等級 | 檢核內容 |
|---|---|---|---|
| **AC-01** | `MISSING-SCHEME`, `UNPLACED-AREA`, `UNCLOSED-AREA`, `UNKNOWN-CATEGORY`, `CATEGORY-INFERRED` | BLOCKER / WARNING | 面積方案就緒度、6 項共用參數、未放置/未封閉面積、10 類標準分類完整性 |
| **AC-02** | `MISSING-SITE-AREA`, `COVERAGE-EXCEEDED`, `FAR-EXCEEDED`, `*-NEAR-LIMIT`, `COVERAGE-ESTIMATED` | BLOCKER / WARNING / INFO | 建蔽率、法定/獎勵容積率檢核與 90%/95% 控管預警 |
| **AC-03** | `EXEMPT15-EXCEEDED`, `EXEMPT15-NEAR-LIMIT`, `COMMITTEE-EXCEEDED` | WARNING / BLOCKER | §162 機電＋梯廳安全梯＋管委會 15% 上限與管委會子上限檢討 |
| **AC-04** | `BALCONY-CAP-EXCEEDED`, `BALCONY-DEPTH` | WARNING / BLOCKER | 每層陽台免計限額（建面 1/8 或樓地板 10%，最低 8 m²）及旋轉卡尺/短邊 `2.0 m` 突出深度實測 |
| **AC-05** | `PENTHOUSE-EXCEEDED`, `EXCAVATION-EXCEEDED`, `EXCAVATION-NEAR-LIMIT` | BLOCKER / WARNING | 屋突 1/8（或 25 m²）水平投影上限與地下室開挖率管制檢核 |
| **AC-06** | `FORMULA-TOLERANCE`, `STORED-FORMULA-DRIFT`, `UNDECOMPOSED-INFO` | WARNING / INFO | 幾何拆解算式 vs 模型面積精度（`≤ 0.05 m²`）及既有 `建照計算式` 參數過期飄移檢查 |
| **AC-07** | `MISSING-FLOOR`, `RECON-MISMATCH`, `DUP-FORMULA-CODE` | BLOCKER / WARNING | 跨方案（如防火區劃／總樓地板）逐層對帳、漏繪樓層與同層算式編號唯一性 |
| **AC-08** | `MISSING-AREAPLAN`, `MISSING-TAGS`, `MISSING-COLORFILL`, `MISSING-FLOOR-NOTE`, `MISSING-SCHEDULE`, `MISSING-LEGEND` | WARNING / INFO | AreaPlan 完整度、AreaTag 漏標、配色、樓層計算式 TextNote、雙明細表與純圖例檢查 |
