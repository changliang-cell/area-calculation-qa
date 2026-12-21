using System;
using System.Globalization;
using System.IO;
using System.Text;
using AreaCalculationQA.Models;
using Newtonsoft.Json;

namespace AreaCalculationQA.Engine
{
    public static class AreaHtmlExporter
    {
        private static string EscapeHtml(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("&", "&amp;")
                    .Replace("<", "&lt;")
                    .Replace(">", "&gt;")
                    .Replace("\"", "&quot;")
                    .Replace("'", "&#39;");
        }

        private static string SafeJsonEmbed(PermitAuditResult result)
        {
            string json = JsonConvert.SerializeObject(result);
            return json.Replace("</", "<\\/");
        }

        public static void Export(PermitAuditResult result, string filePath)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException(nameof(filePath));

            string html = Render(result);
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(filePath, html, new UTF8Encoding(false));
        }

        private static double ClampPct(double ratioPct)
        {
            if (double.IsNaN(ratioPct) || double.IsInfinity(ratioPct) || ratioPct < 0) return 0.0;
            return Math.Min(100.0, ratioPct);
        }

        public static string Render(PermitAuditResult result)
        {
            PermitAuditMeta meta = result.Meta ?? new PermitAuditMeta();
            PermitAuditSummary s = result.Summary ?? new PermitAuditSummary();
            Exemption15Breakdown e15 = result.Exemption15 ?? new Exemption15Breakdown();
            string embeddedData = SafeJsonEmbed(result);

            string statusLabel = s.BlockerCount > 0
                ? "禁止送審 (含 BLOCKER)"
                : (s.WarningCount > 0 ? "須設計複核 (WARNING)" : "合規通過 (PASS)");
            string statusClass = s.BlockerCount > 0
                ? "pill-blocker"
                : (s.WarningCount > 0 ? "pill-warning" : "pill-pass");

            double covUtil = s.MaxCoveragePct > 0 ? (s.ActualCoveragePct / s.MaxCoveragePct * 100.0) : 0.0;
            double farUtil = s.MaxAllowedFarSqm > 0 ? (s.EffectiveFarAreaSqm / s.MaxAllowedFarSqm * 100.0) : 0.0;
            double phUtil = s.PenthouseAllowedSqm > 0 ? (s.PenthouseProjectedSqm / s.PenthouseAllowedSqm * 100.0) : 0.0;
            double excUtil = s.MaxExcavationPct > 0 ? (s.ActualExcavationPct / s.MaxExcavationPct * 100.0) : 0.0;

            string BarColor(double u, bool isBlocker) => isBlocker ? "#dc2626" : (u >= 90.0 ? "#d97706" : "#0ea5e9");

            string template = @"<!DOCTYPE html>
<html lang=""zh-Hant"">
<head>
  <meta charset=""UTF-8"">
  <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
  <title>台灣建照面積／容積與免計上限 QA 檢核儀表板 — __DOC_TITLE__</title>
  <style>
    :root {
      --bg: #f8fafc; --surface: #ffffff; --border: #e2e8f0; --text: #0f172a; --muted: #64748b;
      --primary: #0f172a; --accent: #0284c7;
      --blocker-bg: #fee2e2; --blocker-fg: #991b1b;
      --warning-bg: #fef3c7; --warning-fg: #92400e;
      --info-bg: #dbeafe; --info-fg: #1e40af;
      --pass-bg: #dcfce7; --pass-fg: #166534;
    }
    * { box-sizing: border-box; }
    body { margin: 0; font-family: ""Microsoft JhengHei"", ""Segoe UI"", sans-serif; background: var(--bg); color: var(--text); line-height: 1.5; }
    .container { max-width: 1480px; margin: 0 auto; padding: 20px 24px 48px; }
    .header {
      background: linear-gradient(135deg, #0f172a, #1e3a8a); color: #fff; padding: 22px 26px;
      border-radius: 14px; display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 18px;
    }
    .header h1 { margin: 0 0 6px; font-size: 21px; }
    .meta-line { font-size: 13px; color: #cbd5e1; display: flex; flex-wrap: wrap; gap: 14px; }
    .pill { display: inline-block; padding: 4px 10px; border-radius: 999px; font-size: 12px; font-weight: 700; white-space: nowrap; }
    .pill-blocker { background: var(--blocker-bg); color: var(--blocker-fg); }
    .pill-warning { background: var(--warning-bg); color: var(--warning-fg); }
    .pill-info { background: var(--info-bg); color: var(--info-fg); }
    .pill-pass { background: var(--pass-bg); color: var(--pass-fg); }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 14px; margin: 18px 0; }
    .kpi-card { background: var(--surface); border: 1px solid var(--border); border-radius: 12px; padding: 14px 16px; }
    .kpi-title { font-size: 12px; color: var(--muted); font-weight: 600; }
    .kpi-val { font-size: 22px; font-weight: 800; margin-top: 4px; }
    .kpi-sub { font-size: 12px; color: var(--muted); margin-top: 2px; }
    .bar-bg { width: 100%; height: 7px; background: #e2e8f0; border-radius: 999px; overflow: hidden; margin-top: 8px; }
    .bar-fg { height: 100%; border-radius: 999px; }
    .tabs { display: flex; gap: 8px; border-bottom: 2px solid var(--border); margin-bottom: 14px; flex-wrap: wrap; }
    .tab-btn { border: none; background: transparent; padding: 10px 16px; font-size: 14px; font-weight: 700; color: var(--muted); cursor: pointer; border-bottom: 3px solid transparent; margin-bottom: -2px; font-family: inherit; }
    .tab-btn.active { color: var(--accent); border-bottom-color: var(--accent); }
    .tab-pane { display: none; }
    .tab-pane.active { display: block; }
    .toolbar { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; margin-bottom: 12px; background: var(--surface); padding: 12px 14px; border: 1px solid var(--border); border-radius: 10px; }
    .toolbar input, .toolbar select { padding: 7px 11px; border: 1px solid #cbd5e1; border-radius: 8px; font-size: 13px; font-family: inherit; background: #fff; }
    .toolbar input { min-width: 240px; flex: 1; }
    .table-wrap { background: var(--surface); border: 1px solid var(--border); border-radius: 12px; overflow: auto; max-height: 660px; }
    table { width: 100%; border-collapse: collapse; font-size: 13px; }
    th, td { padding: 9px 12px; border-bottom: 1px solid var(--border); text-align: left; vertical-align: top; }
    th { background: #f1f5f9; position: sticky; top: 0; z-index: 2; font-weight: 700; white-space: nowrap; }
    .mono { font-family: ui-monospace, Consolas, monospace; font-size: 12px; }
    .num { text-align: right; font-family: ui-monospace, Consolas, monospace; }
  </style>
</head>
<body>
<div class=""container"">
  <div class=""header"">
    <div>
      <h1>台灣建照面積／容積與免計上限 QA 檢核儀表板（建技規 §1·§161·§162）</h1>
      <div class=""meta-line"">
        <span>專案：<strong>__DOC_TITLE__</strong></span>
        <span>規則檔：<strong>__PROFILE_NAME__</strong></span>
        <span>主容積方案：<strong>__FAR_SCHEME__</strong></span>
        <span>產出時間：__GENERATED_AT__</span>
      </div>
    </div>
    <span class=""pill __STATUS_CLASS__"" style=""font-size:14px;padding:8px 16px"">__STATUS_LABEL__</span>
  </div>

  <div class=""kpi-grid"">
    <div class=""kpi-card"">
      <div class=""kpi-title"">建蔽率檢討 (§1)</div>
      <div class=""kpi-val"">__ACT_COV__%</div>
      <div class=""kpi-sub"">__COV_SQM__ m² / 上限 __MAX_COV__%</div>
      <div class=""bar-bg""><div class=""bar-fg"" style=""width:__BAR_COV_W__%;background:__BAR_COV_C__""></div></div>
    </div>
    <div class=""kpi-card"">
      <div class=""kpi-title"">實設容積率 (§161)</div>
      <div class=""kpi-val"">__ACT_FAR__%</div>
      <div class=""kpi-sub"">__EFF_FAR_SQM__ / 上限 __MAX_FAR_SQM__ m²</div>
      <div class=""bar-bg""><div class=""bar-fg"" style=""width:__BAR_FAR_W__%;background:__BAR_FAR_C__""></div></div>
    </div>
    <div class=""kpi-card"">
      <div class=""kpi-title"">§162 免計 15% 使用率</div>
      <div class=""kpi-val"">__UTIL_15__%</div>
      <div class=""kpi-sub"">__ACT_15_SQM__ / 上限 __CAP_15_SQM__ m²</div>
      <div class=""bar-bg""><div class=""bar-fg"" style=""width:__BAR_15_W__%;background:__BAR_15_C__""></div></div>
    </div>
    <div class=""kpi-card"">
      <div class=""kpi-title"">屋突 1/8 (§1 第10款)</div>
      <div class=""kpi-val"">__PH_SQM__ m²</div>
      <div class=""kpi-sub"">上限 __PH_ALLOW_SQM__ m²</div>
      <div class=""bar-bg""><div class=""bar-fg"" style=""width:__BAR_PH_W__%;background:__BAR_PH_C__""></div></div>
    </div>
    <div class=""kpi-card"">
      <div class=""kpi-title"">地下室開挖率</div>
      <div class=""kpi-val"">__ACT_EXC__%</div>
      <div class=""kpi-sub"">__EXC_SQM__ m² / 上限 __MAX_EXC__%</div>
      <div class=""bar-bg""><div class=""bar-fg"" style=""width:__BAR_EXC_W__%;background:__BAR_EXC_C__""></div></div>
    </div>
    <div class=""kpi-card"">
      <div class=""kpi-title"">異常統計 (B / W / I)</div>
      <div class=""kpi-val""><span style=""color:#dc2626"">__BLK_CNT__</span> / <span style=""color:#d97706"">__WRN_CNT__</span> / <span style=""color:#2563eb"">__INF_CNT__</span></div>
      <div class=""kpi-sub"">總樓地板 __TOTAL_FLOOR_SQM__ m² (__AREA_CNT__ 區)</div>
    </div>
  </div>

  <div class=""tabs"">
    <button class=""tab-btn active"" data-tab=""issues"">待修正清單 (<span id=""issueCnt"">0</span>)</button>
    <button class=""tab-btn"" data-tab=""metrics"">執照指標總覽 (__METRIC_CNT__)</button>
    <button class=""tab-btn"" data-tab=""floors"">分層面積統計 (__FLOOR_CNT__)</button>
    <button class=""tab-btn"" data-tab=""balcony"">陽台上限與深度檢討 (__BAL_CNT__)</button>
    <button class=""tab-btn"" data-tab=""formulas"">建照幾何計算式 (__FORMULA_CNT__)</button>
    <button class=""tab-btn"" data-tab=""recon"">跨方案對帳 (__RECON_CNT__)</button>
  </div>

  <div id=""tab-issues"" class=""tab-pane active"">
    <div class=""toolbar"">
      <input type=""text"" id=""qSearch"" placeholder=""搜尋樓層、算式編號、規則碼或法條..."">
      <select id=""qSev""><option value="""">全部等級</option><option value=""BLOCKER"">BLOCKER</option><option value=""WARNING"">WARNING</option><option value=""INFO"">INFO</option></select>
      <select id=""qGroup""><option value="""">全部群組</option></select>
    </div>
    <div class=""table-wrap""><table><thead><tr><th>規則碼</th><th>群組</th><th>等級</th><th>法規依據</th><th>棟別</th><th>樓層</th><th>所在空間</th><th>元件名稱</th><th>實測 / 基準</th><th>異常說明</th><th>建議處置</th></tr></thead><tbody id=""tbIssues""></tbody></table></div>
  </div>

  <div id=""tab-metrics"" class=""tab-pane"">
    <div class=""table-wrap""><table><thead><tr><th>執照檢核項目</th><th>法規依據</th><th>實測值</th><th>法定上限</th><th>使用率</th><th>判定</th><th>計算說明</th></tr></thead><tbody id=""tbMetrics""></tbody></table></div>
  </div>

  <div id=""tab-floors"" class=""tab-pane"">
    <div class=""table-wrap""><table><thead><tr><th>棟別</th><th>樓層</th><th class=""num"">一般容積</th><th class=""num"">機電</th><th class=""num"">梯廳安全梯</th><th class=""num"">管委會</th><th class=""num"">陽台(超限)</th><th class=""num"">屋突</th><th class=""num"">停車避難</th><th class=""num"">樓地板合計</th><th class=""num"">實計容積</th><th>狀態</th></tr></thead><tbody id=""tbFloors""></tbody></table></div>
  </div>

  <div id=""tab-balcony"" class=""tab-pane"">
    <div class=""table-wrap""><table><thead><tr><th>樓層</th><th class=""num"">計算基準(m²)</th><th class=""num"">陽台實設(m²)</th><th class=""num"">免計上限(m²)</th><th class=""num"">超限回計(m²)</th><th class=""num"">最大深度(m)</th><th>狀態</th><th>檢討說明</th></tr></thead><tbody id=""tbBalcony""></tbody></table></div>
  </div>

  <div id=""tab-formulas"" class=""tab-pane"">
    <div class=""table-wrap""><table><thead><tr><th>棟別</th><th>樓層</th><th>編號</th><th>分類</th><th>名稱</th><th>形狀</th><th>幾何計算式</th><th class=""num"">短邊深(m)</th><th class=""num"">算式面積</th><th class=""num"">實測面積</th><th>狀態</th></tr></thead><tbody id=""tbFormulas""></tbody></table></div>
  </div>

  <div id=""tab-recon"" class=""tab-pane"">
    <div class=""table-wrap""><table><thead><tr><th>樓層</th><th class=""num"">建照總面積(m²)</th><th class=""num"">參考方案面積(m²)</th><th class=""num"">面積差(m²)</th><th class=""num"">偏差率(%)</th><th>狀態</th><th>說明</th></tr></thead><tbody id=""tbRecon""></tbody></table></div>
  </div>
</div>

<script id=""qaData"" type=""application/json"">__EMBEDDED_JSON__</script>
<script>
const D = JSON.parse(document.getElementById('qaData').textContent);
function esc(v){return String(v??'').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/""/g,'&quot;');}
function fmt(n){return Number(n||0).toLocaleString('en-US',{minimumFractionDigits:2,maximumFractionDigits:2});}
function pill(s){const u=String(s||'').toUpperCase();const c=u==='BLOCKER'?'pill-blocker':(u==='WARNING'?'pill-warning':(u==='INFO'?'pill-info':'pill-pass'));return '<span class=""pill '+c+'"">'+esc(u)+'</span>';}

document.querySelectorAll('.tab-btn').forEach(b=>b.addEventListener('click',()=>{
  document.querySelectorAll('.tab-btn').forEach(x=>x.classList.remove('active'));
  document.querySelectorAll('.tab-pane').forEach(x=>x.classList.remove('active'));
  b.classList.add('active');
  document.getElementById('tab-'+b.dataset.tab).classList.add('active');
}));

const groups=[...new Set((D.issues||[]).map(x=>x.group).filter(Boolean))].sort();
const gSel=document.getElementById('qGroup');
groups.forEach(g=>{const o=document.createElement('option');o.value=g;o.textContent=g;gSel.appendChild(o);});

function renderIssues(){
  const q=document.getElementById('qSearch').value.trim().toLowerCase();
  const sv=document.getElementById('qSev').value;
  const gp=gSel.value;
  const rows=(D.issues||[]).filter(i=>{
    if(sv && i.severity!==sv) return false;
    if(gp && i.group!==gp) return false;
    if(q){const blob=[i.code,i.group,i.codeArticle,i.building,i.level,i.spaceLocation,i.elementName,i.targetName,i.message,i.suggestion].join(' ').toLowerCase(); if(!blob.includes(q)) return false;}
    return true;
  });
  document.getElementById('issueCnt').textContent=rows.length;
  document.getElementById('tbIssues').innerHTML=rows.map(i=>'<tr><td class=""mono"">'+esc(i.code)+'</td><td class=""mono"">'+esc(i.group)+'</td><td>'+pill(i.severity)+'</td><td>'+esc(i.codeArticle)+'</td><td>'+esc(i.building)+'</td><td>'+esc(i.level)+'</td><td>'+esc(i.spaceLocation)+'</td><td>'+esc(i.elementName)+'</td><td class=""mono"">'+esc(i.measuredValue)+' / '+esc(i.limitValue)+'</td><td>'+esc(i.message)+'</td><td>'+esc(i.suggestion)+'</td></tr>').join('')||'<tr><td colspan=""11"" style=""text-align:center;color:#64748b;padding:24px"">無符合項目</td></tr>';
}
document.getElementById('qSearch').addEventListener('input',renderIssues);
document.getElementById('qSev').addEventListener('change',renderIssues);
gSel.addEventListener('change',renderIssues);
renderIssues();

document.getElementById('tbMetrics').innerHTML=(D.metricRows||[]).map(m=>'<tr><td><strong>'+esc(m.metricName)+'</strong></td><td>'+esc(m.codeArticle)+'</td><td class=""mono"">'+esc(m.measuredValue)+'</td><td class=""mono"">'+esc(m.limitValue)+'</td><td class=""mono"">'+esc(m.utilizationText)+'</td><td>'+pill(m.status)+'</td><td>'+esc(m.formulaNote)+'</td></tr>').join('');
document.getElementById('tbFloors').innerHTML=(D.floorRows||[]).map(f=>'<tr><td>'+esc(f.building)+'</td><td><strong>'+esc(f.level)+'</strong></td><td class=""num"">'+fmt(f.farAreaSqm)+'</td><td class=""num"">'+fmt(f.mepExemptSqm)+'</td><td class=""num"">'+fmt(f.stairExemptSqm)+'</td><td class=""num"">'+fmt(f.committeeExemptSqm)+'</td><td class=""num"">'+fmt(f.balconyAreaSqm)+' ('+fmt(f.balconyExcessSqm)+')</td><td class=""num"">'+fmt(f.penthouseAreaSqm)+'</td><td class=""num"">'+fmt(f.basementParkingSqm)+'</td><td class=""num""><strong>'+fmt(f.totalFloorAreaSqm)+'</strong></td><td class=""num""><strong>'+fmt(f.effectiveFarSqm)+'</strong></td><td>'+pill(f.status)+'</td></tr>').join('');
document.getElementById('tbBalcony').innerHTML=(D.balconyRows||[]).map(b=>'<tr><td><strong>'+esc(b.level)+'</strong></td><td class=""num"">'+fmt(b.floorBaseSqm)+'</td><td class=""num"">'+fmt(b.balconyAreaSqm)+'</td><td class=""num"">'+fmt(b.allowedSqm)+'</td><td class=""num"">'+fmt(b.excessSqm)+'</td><td class=""num"">'+Number(b.maxDepthM||0).toFixed(2)+'</td><td>'+pill(b.status)+'</td><td>'+esc(b.notes)+'</td></tr>').join('')||'<tr><td colspan=""8"" style=""text-align:center;color:#64748b;padding:24px"">本案無陽台面積資料</td></tr>';
document.getElementById('tbFormulas').innerHTML=(D.formulaItems||[]).map(x=>'<tr><td>'+esc(x.building)+'</td><td>'+esc(x.level)+'</td><td class=""mono"">'+esc(x.formulaCode)+'</td><td>'+esc(x.categoryName)+'</td><td>'+esc(x.name)+'</td><td>'+esc(x.shapeType)+'</td><td class=""mono"">'+esc(x.geometricFormula)+'</td><td class=""num"">'+Number(x.measuredShortSideM||0).toFixed(2)+'</td><td class=""num"">'+fmt(x.formulaAreaSqm)+'</td><td class=""num"">'+fmt(x.modelAreaSqm)+'</td><td>'+pill(x.status)+'</td></tr>').join('');
document.getElementById('tbRecon').innerHTML=(D.reconciliations||[]).map(r=>'<tr><td><strong>'+esc(r.level)+'</strong></td><td class=""num"">'+fmt(r.permitTotalSqm)+'</td><td class=""num"">'+fmt(r.referenceAreaSqm)+'</td><td class=""num"">'+fmt(r.diffSqm)+'</td><td class=""num"">'+Number(r.diffPercent||0).toFixed(2)+'%</td><td>'+pill(r.status)+'</td><td>'+esc(r.notes)+'</td></tr>').join('')||'<tr><td colspan=""7"" style=""text-align:center;color:#64748b;padding:24px"">未啟用跨方案對帳或無對帳資料</td></tr>';
</script>
</body>
</html>";

            return template
                .Replace("__DOC_TITLE__", EscapeHtml(meta.DocumentTitle))
                .Replace("__PROFILE_NAME__", EscapeHtml(meta.ProfileName))
                .Replace("__FAR_SCHEME__", EscapeHtml(string.IsNullOrEmpty(meta.FarSchemeName) ? "未指定" : meta.FarSchemeName))
                .Replace("__GENERATED_AT__", EscapeHtml(meta.GeneratedAt))
                .Replace("__STATUS_CLASS__", statusClass)
                .Replace("__STATUS_LABEL__", statusLabel)
                .Replace("__ACT_COV__", s.ActualCoveragePct.ToString("F2", CultureInfo.InvariantCulture))
                .Replace("__COV_SQM__", s.BuildingCoverageAreaSqm.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("__MAX_COV__", s.MaxCoveragePct.ToString("F2", CultureInfo.InvariantCulture))
                .Replace("__BAR_COV_W__", ClampPct(covUtil).ToString("F1", CultureInfo.InvariantCulture))
                .Replace("__BAR_COV_C__", BarColor(covUtil, s.SiteAreaSqm > 0 && s.ActualCoveragePct > s.MaxCoveragePct + 0.01))
                .Replace("__ACT_FAR__", s.ActualFarPct.ToString("F2", CultureInfo.InvariantCulture))
                .Replace("__EFF_FAR_SQM__", s.EffectiveFarAreaSqm.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("__MAX_FAR_SQM__", s.MaxAllowedFarSqm.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("__BAR_FAR_W__", ClampPct(farUtil).ToString("F1", CultureInfo.InvariantCulture))
                .Replace("__BAR_FAR_C__", BarColor(farUtil, s.SiteAreaSqm > 0 && s.EffectiveFarAreaSqm > s.MaxAllowedFarSqm + 0.01))
                .Replace("__UTIL_15__", e15.UtilizationPct.ToString("F1", CultureInfo.InvariantCulture))
                .Replace("__ACT_15_SQM__", e15.TotalExempt15Sqm.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("__CAP_15_SQM__", e15.Cap15Sqm.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("__BAR_15_W__", ClampPct(e15.UtilizationPct).ToString("F1", CultureInfo.InvariantCulture))
                .Replace("__BAR_15_C__", BarColor(e15.UtilizationPct, e15.ExcessExempt15Sqm > 0.01))
                .Replace("__PH_SQM__", s.PenthouseProjectedSqm.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("__PH_ALLOW_SQM__", s.PenthouseAllowedSqm.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("__BAR_PH_W__", ClampPct(phUtil).ToString("F1", CultureInfo.InvariantCulture))
                .Replace("__BAR_PH_C__", BarColor(phUtil, s.PenthouseProjectedSqm > s.PenthouseAllowedSqm + 0.01))
                .Replace("__ACT_EXC__", s.ActualExcavationPct.ToString("F2", CultureInfo.InvariantCulture))
                .Replace("__EXC_SQM__", s.ExcavationAreaSqm.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("__MAX_EXC__", s.MaxExcavationPct.ToString("F2", CultureInfo.InvariantCulture))
                .Replace("__BAR_EXC_W__", ClampPct(excUtil).ToString("F1", CultureInfo.InvariantCulture))
                .Replace("__BAR_EXC_C__", BarColor(excUtil, s.SiteAreaSqm > 0 && s.ActualExcavationPct > s.MaxExcavationPct + 0.01))
                .Replace("__BLK_CNT__", s.BlockerCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__WRN_CNT__", s.WarningCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__INF_CNT__", s.InfoCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__TOTAL_FLOOR_SQM__", s.TotalFloorAreaSqm.ToString("N2", CultureInfo.InvariantCulture))
                .Replace("__AREA_CNT__", s.TotalAreaCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__METRIC_CNT__", (result.MetricRows?.Count ?? 0).ToString(CultureInfo.InvariantCulture))
                .Replace("__FLOOR_CNT__", (result.FloorRows?.Count ?? 0).ToString(CultureInfo.InvariantCulture))
                .Replace("__BAL_CNT__", (result.BalconyRows?.Count ?? 0).ToString(CultureInfo.InvariantCulture))
                .Replace("__FORMULA_CNT__", (result.FormulaItems?.Count ?? 0).ToString(CultureInfo.InvariantCulture))
                .Replace("__RECON_CNT__", (result.Reconciliations?.Count ?? 0).ToString(CultureInfo.InvariantCulture))
                .Replace("__EMBEDDED_JSON__", embeddedData);
        }
    }
}
