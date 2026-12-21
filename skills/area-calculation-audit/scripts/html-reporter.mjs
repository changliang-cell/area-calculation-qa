import fs from 'node:fs';
import path from 'node:path';

function escHtml(s) {
  return String(s ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

export function renderAreaHtml(result) {
  const meta = result.meta || {};
  const s = result.summary || {};
  const e15 = result.exemption15 || {};
  const embedded = JSON.stringify(result).replace(/<\//g, '<\\/');

  const statusLabel = s.blockerCount > 0 ? '禁止送審 (含 BLOCKER)' : (s.warningCount > 0 ? '須設計複核 (WARNING)' : '合規通過 (PASS)');
  const statusClass = s.blockerCount > 0 ? 'pill-blocker' : (s.warningCount > 0 ? 'pill-warning' : 'pill-pass');
  const clamp = (v) => (!Number.isFinite(v) || v < 0) ? 0 : Math.min(100, v);
  const barCol = (u, blk) => blk ? '#dc2626' : (u >= 90 ? '#d97706' : '#0ea5e9');

  const covU = s.maxCoveragePct > 0 ? (s.actualCoveragePct / s.maxCoveragePct) * 100 : 0;
  const farU = s.maxAllowedFarSqm > 0 ? (s.effectiveFarAreaSqm / s.maxAllowedFarSqm) * 100 : 0;
  const phU = s.penthouseAllowedSqm > 0 ? (s.penthouseProjectedSqm / s.penthouseAllowedSqm) * 100 : 0;
  const excU = s.maxExcavationPct > 0 ? (s.actualExcavationPct / s.maxExcavationPct) * 100 : 0;

  return `<!DOCTYPE html>
<html lang="zh-Hant">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>台灣建照面積／容積與免計上限 QA 檢核儀表板 — ${escHtml(meta.documentTitle)}</title>
  <style>
    :root { --bg:#f8fafc;--surface:#ffffff;--border:#e2e8f0;--text:#0f172a;--muted:#64748b;--accent:#0284c7;--blocker-bg:#fee2e2;--blocker-fg:#991b1b;--warning-bg:#fef3c7;--warning-fg:#92400e;--info-bg:#dbeafe;--info-fg:#1e40af;--pass-bg:#dcfce7;--pass-fg:#166534; }
    *{box-sizing:border-box}body{margin:0;font-family:"Microsoft JhengHei","Segoe UI",sans-serif;background:var(--bg);color:var(--text);line-height:1.5}
    .container{max-width:1480px;margin:0 auto;padding:20px 24px 48px}
    .header{background:linear-gradient(135deg,#0f172a,#1e3a8a);color:#fff;padding:22px 26px;border-radius:14px;display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:18px}
    .header h1{margin:0 0 6px;font-size:21px}.meta-line{font-size:13px;color:#cbd5e1;display:flex;flex-wrap:wrap;gap:14px}
    .pill{display:inline-block;padding:4px 10px;border-radius:999px;font-size:12px;font-weight:700;white-space:nowrap}
    .pill-blocker{background:var(--blocker-bg);color:var(--blocker-fg)}.pill-warning{background:var(--warning-bg);color:var(--warning-fg)}.pill-info{background:var(--info-bg);color:var(--info-fg)}.pill-pass{background:var(--pass-bg);color:var(--pass-fg)}
    .kpi-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(210px,1fr));gap:14px;margin:18px 0}
    .kpi-card{background:var(--surface);border:1px solid var(--border);border-radius:12px;padding:14px 16px}
    .kpi-title{font-size:12px;color:var(--muted);font-weight:600}.kpi-val{font-size:22px;font-weight:800;margin-top:4px}.kpi-sub{font-size:12px;color:var(--muted);margin-top:2px}
    .bar-bg{width:100%;height:7px;background:#e2e8f0;border-radius:999px;overflow:hidden;margin-top:8px}.bar-fg{height:100%;border-radius:999px}
    .tabs{display:flex;gap:8px;border-bottom:2px solid var(--border);margin-bottom:14px;flex-wrap:wrap}
    .tab-btn{border:none;background:transparent;padding:10px 16px;font-size:14px;font-weight:700;color:var(--muted);cursor:pointer;border-bottom:3px solid transparent;margin-bottom:-2px;font-family:inherit}
    .tab-btn.active{color:var(--accent);border-bottom-color:var(--accent)}.tab-pane{display:none}.tab-pane.active{display:block}
    .toolbar{display:flex;flex-wrap:wrap;gap:10px;align-items:center;margin-bottom:12px;background:var(--surface);padding:12px 14px;border:1px solid var(--border);border-radius:10px}
    .toolbar input,.toolbar select{padding:7px 11px;border:1px solid #cbd5e1;border-radius:8px;font-size:13px;font-family:inherit;background:#fff}.toolbar input{min-width:240px;flex:1}
    .table-wrap{background:var(--surface);border:1px solid var(--border);border-radius:12px;overflow:auto;max-height:660px}
    table{width:100%;border-collapse:collapse;font-size:13px}th,td{padding:9px 12px;border-bottom:1px solid var(--border);text-align:left;vertical-align:top}
    th{background:#f1f5f9;position:sticky;top:0;z-index:2;font-weight:700;white-space:nowrap}.mono{font-family:ui-monospace,Consolas,monospace;font-size:12px}.num{text-align:right;font-family:ui-monospace,Consolas,monospace}
  </style>
</head>
<body>
<div class="container">
  <div class="header">
    <div>
      <h1>台灣建照面積／容積與免計上限 QA 檢核儀表板（建技規 §1·§161·§162）</h1>
      <div class="meta-line">
        <span>專案：<strong>${escHtml(meta.documentTitle)}</strong></span>
        <span>規則檔：<strong>${escHtml(meta.profileName)}</strong></span>
        <span>主容積方案：<strong>${escHtml(meta.farSchemeName || '未指定')}</strong></span>
        <span>產出時間：${escHtml(meta.generatedAt)}</span>
      </div>
    </div>
    <span class="pill ${statusClass}" style="font-size:14px;padding:8px 16px">${statusLabel}</span>
  </div>
  <div class="kpi-grid">
    <div class="kpi-card"><div class="kpi-title">建蔽率 (§1)</div><div class="kpi-val">${Number(s.actualCoveragePct || 0).toFixed(2)}%</div><div class="kpi-sub">${Number(s.buildingCoverageAreaSqm || 0).toFixed(2)} m² / 上限 ${Number(s.maxCoveragePct || 0).toFixed(1)}%</div><div class="bar-bg"><div class="bar-fg" style="width:${clamp(covU).toFixed(1)}%;background:${barCol(covU, s.siteAreaSqm > 0 && s.actualCoveragePct > s.maxCoveragePct + 0.01)}"></div></div></div>
    <div class="kpi-card"><div class="kpi-title">實設容積率 (§161)</div><div class="kpi-val">${Number(s.actualFarPct || 0).toFixed(2)}%</div><div class="kpi-sub">${Number(s.effectiveFarAreaSqm || 0).toFixed(2)} / ${Number(s.maxAllowedFarSqm || 0).toFixed(2)} m²</div><div class="bar-bg"><div class="bar-fg" style="width:${clamp(farU).toFixed(1)}%;background:${barCol(farU, s.siteAreaSqm > 0 && s.effectiveFarAreaSqm > s.maxAllowedFarSqm + 0.01)}"></div></div></div>
    <div class="kpi-card"><div class="kpi-title">§162 免計 15%</div><div class="kpi-val">${Number(e15.utilizationPct || 0).toFixed(1)}%</div><div class="kpi-sub">${Number(e15.totalExempt15Sqm || 0).toFixed(2)} / ${Number(e15.cap15Sqm || 0).toFixed(2)} m²</div><div class="bar-bg"><div class="bar-fg" style="width:${clamp(e15.utilizationPct || 0).toFixed(1)}%;background:${barCol(e15.utilizationPct || 0, e15.excessExempt15Sqm > 0.01)}"></div></div></div>
    <div class="kpi-card"><div class="kpi-title">屋突 1/8 (§1)</div><div class="kpi-val">${Number(s.penthouseProjectedSqm || 0).toFixed(2)} m²</div><div class="kpi-sub">上限 ${Number(s.penthouseAllowedSqm || 0).toFixed(2)} m²</div><div class="bar-bg"><div class="bar-fg" style="width:${clamp(phU).toFixed(1)}%;background:${barCol(phU, s.penthouseProjectedSqm > s.penthouseAllowedSqm + 0.01)}"></div></div></div>
    <div class="kpi-card"><div class="kpi-title">地下開挖率</div><div class="kpi-val">${Number(s.actualExcavationPct || 0).toFixed(2)}%</div><div class="kpi-sub">${Number(s.excavationAreaSqm || 0).toFixed(2)} m² / 上限 ${Number(s.maxExcavationPct || 0).toFixed(1)}%</div><div class="bar-bg"><div class="bar-fg" style="width:${clamp(excU).toFixed(1)}%;background:${barCol(excU, s.siteAreaSqm > 0 && s.actualExcavationPct > s.maxExcavationPct + 0.01)}"></div></div></div>
    <div class="kpi-card"><div class="kpi-title">異常 (B / W / I)</div><div class="kpi-val">${s.blockerCount || 0} / ${s.warningCount || 0} / ${s.infoCount || 0}</div><div class="kpi-sub">總樓地板 ${Number(s.totalFloorAreaSqm || 0).toFixed(2)} m²</div></div>
  </div>
  <div class="tabs">
    <button class="tab-btn active" data-tab="issues">待修正清單 (<span id="issueCnt">0</span>)</button>
    <button class="tab-btn" data-tab="floors">分層面積統計 (${(result.floorRows || []).length})</button>
    <button class="tab-btn" data-tab="formulas">幾何計算式 (${(result.formulaItems || []).length})</button>
  </div>
  <div id="tab-issues" class="tab-pane active">
    <div class="toolbar"><input type="text" id="qSearch" placeholder="搜尋..."><select id="qSev"><option value="">全部等級</option><option value="BLOCKER">BLOCKER</option><option value="WARNING">WARNING</option><option value="INFO">INFO</option></select></div>
    <div class="table-wrap"><table><thead><tr><th>規則碼</th><th>群組</th><th>等級</th><th>法規</th><th>樓層</th><th>所在空間</th><th>元件名稱</th><th>實測 / 基準</th><th>異常說明</th><th>建議處置</th></tr></thead><tbody id="tbIssues"></tbody></table></div>
  </div>
  <div id="tab-floors" class="tab-pane"><div class="table-wrap"><table><thead><tr><th>棟別</th><th>樓層</th><th class="num">一般容積</th><th class="num">免計15%</th><th class="num">陽台(超限)</th><th class="num">屋突</th><th class="num">樓地板合計</th><th class="num">實計容積</th></tr></thead><tbody id="tbFloors"></tbody></table></div></div>
  <div id="tab-formulas" class="tab-pane"><div class="table-wrap"><table><thead><tr><th>樓層</th><th>編號</th><th>分類</th><th>名稱</th><th>形狀</th><th>幾何計算式</th><th class="num">實測(m²)</th></tr></thead><tbody id="tbFormulas"></tbody></table></div></div>
</div>
<script id="qaData" type="application/json">${embedded}</script>
<script>
const D=JSON.parse(document.getElementById('qaData').textContent);
function esc(v){return String(v??'').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;');}
document.querySelectorAll('.tab-btn').forEach(b=>b.addEventListener('click',()=>{document.querySelectorAll('.tab-btn').forEach(x=>x.classList.remove('active'));document.querySelectorAll('.tab-pane').forEach(x=>x.classList.remove('active'));b.classList.add('active');document.getElementById('tab-'+b.dataset.tab).classList.add('active');}));
function renderIssues(){
  const q=document.getElementById('qSearch').value.trim().toLowerCase(),sv=document.getElementById('qSev').value;
  const rows=(D.issues||[]).filter(i=>(!sv||i.severity===sv)&&(!q||JSON.stringify(i).toLowerCase().includes(q)));
  document.getElementById('issueCnt').textContent=rows.length;
  document.getElementById('tbIssues').innerHTML=rows.map(i=>'<tr><td class="mono">'+esc(i.code)+'</td><td>'+esc(i.group)+'</td><td>'+esc(i.severity)+'</td><td>'+esc(i.codeArticle)+'</td><td>'+esc(i.level)+'</td><td>'+esc(i.spaceLocation)+'</td><td>'+esc(i.elementName)+'</td><td class="mono">'+esc(i.measuredValue)+' / '+esc(i.limitValue)+'</td><td>'+esc(i.message)+'</td><td>'+esc(i.suggestion)+'</td></tr>').join('');
}
document.getElementById('qSearch').addEventListener('input',renderIssues);document.getElementById('qSev').addEventListener('change',renderIssues);renderIssues();
document.getElementById('tbFloors').innerHTML=(D.floorRows||[]).map(f=>'<tr><td>'+esc(f.building)+'</td><td>'+esc(f.level)+'</td><td class="num">'+Number(f.farAreaSqm||0).toFixed(2)+'</td><td class="num">'+Number((f.mepExemptSqm||0)+(f.stairExemptSqm||0)+(f.committeeExemptSqm||0)).toFixed(2)+'</td><td class="num">'+Number(f.balconyAreaSqm||0).toFixed(2)+' ('+Number(f.balconyExcessSqm||0).toFixed(2)+')</td><td class="num">'+Number(f.penthouseAreaSqm||0).toFixed(2)+'</td><td class="num">'+Number(f.totalFloorAreaSqm||0).toFixed(2)+'</td><td class="num">'+Number(f.effectiveFarSqm||0).toFixed(2)+'</td></tr>').join('');
document.getElementById('tbFormulas').innerHTML=(D.formulaItems||[]).map(x=>'<tr><td>'+esc(x.level)+'</td><td class="mono">'+esc(x.formulaCode)+'</td><td>'+esc(x.categoryName)+'</td><td>'+esc(x.name)+'</td><td>'+esc(x.shapeType)+'</td><td class="mono">'+esc(x.geometricFormula)+'</td><td class="num">'+Number(x.modelAreaSqm||0).toFixed(2)+'</td></tr>').join('');
</script>
</body>
</html>`;
}

export function writeAreaHtml(result, filePath) {
  fs.mkdirSync(path.dirname(path.resolve(filePath)), { recursive: true });
  fs.writeFileSync(filePath, renderAreaHtml(result), 'utf8');
}
