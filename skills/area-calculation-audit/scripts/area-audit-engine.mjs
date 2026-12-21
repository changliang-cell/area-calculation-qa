#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { writeAreaHtml } from './html-reporter.mjs';
import { writeXlsxWorkbook, fCell, nCell } from './xlsx-writer.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const DEFAULT_RULES_PATH = path.resolve(__dirname, '..', 'rules', 'tw-permit-national-standard.preset.json');

export function roundHalfUp(v, d = 2) {
  const f = 10 ** Math.max(0, Math.min(6, d));
  return Math.round((Number(v || 0) + Number.EPSILON) * f) / f;
}

export function isBasementLevel(lvl) {
  return /(?:^|\b)B\s*\d+|地下\s*\d*/i.test(String(lvl || ''));
}

export function isPenthouseLevel(lvl) {
  return /(?:屋突|PRF|PH\s*\d*|\bR\s*\d+\s*F?\b)/i.test(String(lvl || ''));
}

export function isRoofLevel(lvl) {
  if (isPenthouseLevel(lvl)) return true;
  return /(?:^|\b)RF(?:L)?(?:\b|$)|屋頂層?/i.test(String(lvl || ''));
}

export function parseFloorNumber(lvl) {
  const s = String(lvl || '');
  if (isPenthouseLevel(s)) {
    const pm = s.match(/(?:R|PH|屋突)\s*(\d+)/i);
    return pm ? 1000 + Number(pm[1]) : 1000;
  }
  if (/(?:^|\b)RF(?:L)?(?:\b|$)|屋頂/i.test(s)) return 999;
  const bm = s.match(/(?:B|地下)\s*(\d+)/i);
  if (bm) return -Number(bm[1]);
  const fm = s.match(/(\d+)\s*F/i);
  if (fm) return Number(fm[1]);
  const dm = s.match(/(\d+)/);
  return dm ? Number(dm[1]) : null;
}

function shortFloorToken(lvl) {
  const s = String(lvl || '').trim();
  if (!s) return 'X';
  if (isPenthouseLevel(s)) {
    const pm = s.match(/(?:R|PH|屋突)\s*(\d+)/i);
    return pm ? `R${pm[1]}F` : 'RF';
  }
  const bm = s.match(/(?:B|地下)\s*(\d+)/i);
  if (bm) return `B${bm[1]}F`;
  const fm = s.match(/(\d+)\s*F/i);
  if (fm) return `${fm[1]}F`;
  return s;
}

function dist(a, b) {
  return Math.hypot(a[0] - b[0], a[1] - b[1]);
}

function simplifyPoly(points, dupTol = 1.0, colTol = 1.0) {
  const cleaned = [];
  for (const p of (points || [])) {
    if (!Array.isArray(p) || p.length < 2) continue;
    if (cleaned.length === 0 || dist(cleaned[cleaned.length - 1], p) > dupTol) {
      cleaned.push([p[0], p[1]]);
    }
  }
  while (cleaned.length > 1 && dist(cleaned[0], cleaned[cleaned.length - 1]) <= dupTol) {
    cleaned.pop();
  }
  let changed = true;
  while (changed && cleaned.length > 3) {
    changed = false;
    for (let i = 0; i < cleaned.length; i++) {
      const prev = cleaned[(i - 1 + cleaned.length) % cleaned.length];
      const cur = cleaned[i];
      const next = cleaned[(i + 1) % cleaned.length];
      const baseLen = dist(prev, next);
      if (baseLen <= dupTol) {
        cleaned.splice(i, 1);
        changed = true;
        break;
      }
      const cross = Math.abs((next[0] - prev[0]) * (cur[1] - prev[1]) - (next[1] - prev[1]) * (cur[0] - prev[0]));
      if (cross / baseLen <= colTol) {
        cleaned.splice(i, 1);
        changed = true;
        break;
      }
    }
  }
  return cleaned;
}

function polyAreaSqm(pts) {
  if (!pts || pts.length < 3) return 0;
  let sum = 0;
  for (let i = 0; i < pts.length; i++) {
    const a = pts[i];
    const b = pts[(i + 1) % pts.length];
    sum += a[0] * b[1] - b[0] * a[1];
  }
  return Math.abs(sum) / 2 / 1_000_000;
}

export function estimateMinimumBoundingDepthM(pts) {
  if (!pts || pts.length < 3) return 0;
  let minSpan = Infinity;
  for (let i = 0; i < pts.length; i++) {
    const a = pts[i];
    const b = pts[(i + 1) % pts.length];
    const dx = b[0] - a[0];
    const dy = b[1] - a[1];
    const len = Math.hypot(dx, dy);
    if (len <= 1e-6) continue;
    const nx = -dy / len;
    const ny = dx / len;
    let lo = Infinity;
    let hi = -Infinity;
    for (const p of pts) {
      const proj = p[0] * nx + p[1] * ny;
      if (proj < lo) lo = proj;
      if (proj > hi) hi = proj;
    }
    if (hi - lo < minSpan) minSpan = hi - lo;
  }
  return Number.isFinite(minSpan) ? roundHalfUp(minSpan / 1000, 3) : 0;
}

function interiorAngleDeg(prev, cur, next) {
  const ux = prev[0] - cur[0], uy = prev[1] - cur[1];
  const vx = next[0] - cur[0], vy = next[1] - cur[1];
  const lu = Math.hypot(ux, uy), lv = Math.hypot(vx, vy);
  if (lu <= 1e-9 || lv <= 1e-9) return 0;
  const cos = Math.max(-1, Math.min(1, (ux * vx + uy * vy) / (lu * lv)));
  return Math.acos(cos) * 180 / Math.PI;
}

function decomposeLoop(rawPts, cfg) {
  const dec = cfg.decimals ?? 2;
  const angTol = cfg.angleToleranceDeg ?? 1.0;
  const pts = simplifyPoly(rawPts, 1, 1);
  const geo = polyAreaSqm(pts);
  if (pts.length < 3 || geo <= 0.0001) return { success: false, shapeType: '實測', terms: [], formulaAreaSqm: geo, pts };

  if (pts.length === 4) {
    let allRight = true;
    for (let i = 0; i < 4; i++) {
      if (Math.abs(interiorAngleDeg(pts[(i + 3) % 4], pts[i], pts[(i + 1) % 4]) - 90) > angTol) {
        allRight = false;
        break;
      }
    }
    if (allRight) {
      const d1 = dist(pts[0], pts[1]), d2 = dist(pts[1], pts[2]);
      const l = roundHalfUp(Math.max(d1, d2) / 1000, dec);
      const w = roundHalfUp(Math.min(d1, d2) / 1000, dec);
      const fa = roundHalfUp(l * w, dec);
      return { success: true, shapeType: '矩形', terms: [`${l.toFixed(dec)}×${w.toFixed(dec)}`], formulaAreaSqm: fa, shortSideM: roundHalfUp(Math.min(d1, d2) / 1000, 3), pts };
    }
  }
  return { success: false, shapeType: '多邊形實測', terms: [], formulaAreaSqm: geo, pts };
}

function resolveCategory(area, rules) {
  const defs = rules.categoryDefinitions || {};
  const explicit = String(area.explicitCategory || '').trim();
  if (explicit) {
    for (const [k, d] of Object.entries(defs)) {
      if (k.toUpperCase() === explicit.toUpperCase() || String(d.canonicalName || '').toUpperCase() === explicit.toUpperCase()) {
        return { key: k, inferred: false, invalidExplicit: false };
      }
    }
    for (const [k, d] of Object.entries(defs)) {
      if ((d.canonicalName && explicit.includes(d.canonicalName)) || (d.keywords || []).some(kw => explicit.toLowerCase().includes(kw.toLowerCase()))) {
        return { key: k, inferred: false, invalidExplicit: false };
      }
    }
    return { key: 'UNKNOWN', inferred: false, invalidExplicit: true };
  }

  const blob = `${area.name || ''} ${area.comments || ''}`.toLowerCase();
  const order = ['EXEMPT_BALCONY', 'EXEMPT_PENTHOUSE', 'EXEMPT_BASEMENT_PARKING', 'EXEMPT_15_COMMITTEE', 'EXEMPT_15_MEP', 'EXEMPT_15_STAIR', 'NON_FLOOR_VOID', 'BUILDING_COVERAGE', 'EXCAVATION', 'FAR_COUNTED'];
  for (const k of order) {
    const d = defs[k];
    if (d && (d.keywords || []).some(kw => blob.includes(kw.toLowerCase()))) {
      return { key: k, inferred: true, invalidExplicit: false };
    }
  }
  if (isPenthouseLevel(area.level)) return { key: 'EXEMPT_PENTHOUSE', inferred: true, invalidExplicit: false };
  return { key: 'UNKNOWN', inferred: true, invalidExplicit: false };
}

export function evaluatePermitSnapshot(snap, rules) {
  const dec = rules.formulaStandards?.decimals ?? 2;
  const site = rules.siteConfig || {};
  const lim = rules.regulatoryLimits || {};
  const defs = rules.categoryDefinitions || {};
  const issues = [];
  const addIssue = (code, group, severity, codeArticle, building, level, targetName, measuredValue, limitValue, message, suggestion) => {
    const b = (!building || building === '-') ? '' : building;
    const l = (!level || level === '-') ? '' : level;
    const bl = `${b} ${l}`.trim();
    const spaceLocation = bl ? (targetName && targetName !== '-' ? `${bl} ${targetName}` : bl) : (targetName && targetName !== '-' ? targetName : '全棟 / 專案模型');
    issues.push({ code, group, severity, codeArticle, building: building || '-', level: level || '-', targetName, spaceLocation, elementName: targetName || '專案模型', measuredValue, limitValue, message, suggestion, elementIds: [] });
  };

  if (!snap.farSchemeFound) {
    addIssue('AC-01-MISSING-SCHEME', 'AC-01', 'BLOCKER', 'Revit 面積方案', '-', '-', '主容積方案', '未建立', '須存在容積/建照面積方案', '模型尚未建立主容積面積方案。', '請於 Revit 新增 AreaScheme 後執行底盤建置。');
  }

  const seqMap = new Map();
  const floorMap = new Map();
  const formulaItems = [];
  const penthouseByLvl = new Map();
  const aboveFootprintByLvl = new Map();
  const baseFootprintByLvl = new Map();
  const permitByLvl = new Map();

  let rawFar = 0, mepSum = 0, stairSum = 0, commSum = 0, balSum = 0, phFloorSum = 0, parkSum = 0;

  for (const a of (snap.farAreas || [])) {
    const lvl = String(a.level || '未指定樓層').trim();
    const bldg = String(a.building || '全區').trim();
    const label = String(a.name || `Area#${a.elementId}`).trim();
    if (!a.isPlaced) {
      addIssue('AC-01-UNPLACED-AREA', 'AC-01', 'BLOCKER', '面積閉合', bldg, lvl, label, '未放置', '已放置', `Area「${label}」未放置。`, '刪除或重新放置。');
      continue;
    }
    if (!a.isEnclosed || Number(a.areaSqm || 0) <= 0.0001) {
      addIssue('AC-01-UNCLOSED-AREA', 'AC-01', 'BLOCKER', '面積閉合', bldg, lvl, label, '0.00 m²', '> 0 m²', `Area「${label}」面積為 0 或未閉合。`, '檢查 Area Boundary。');
      continue;
    }

    const catRes = resolveCategory(a, rules);
    if (catRes.invalidExplicit) {
      addIssue('AC-01-UNKNOWN-CATEGORY', 'AC-01', 'BLOCKER', '執照面積分類', bldg, lvl, label, a.explicitCategory, '10 類標準分類', `分類「${a.explicitCategory}」無效。`, '改為標準分類。');
    } else if (catRes.inferred && catRes.key === 'UNKNOWN') {
      addIssue('AC-01-MISSING-CATEGORY', 'AC-01', 'BLOCKER', '執照面積分類', bldg, lvl, label, '空白', '須填寫分類', `Area「${label}」未填寫分類且無法推估。`, '補填「執照面積分類」。');
    } else if (catRes.inferred) {
      addIssue('AC-01-CATEGORY-INFERRED', 'AC-01', 'WARNING', '執照面積分類', bldg, lvl, label, '空白(推估)', '建議補填', `Area「${label}」暫依名稱推估為「${defs[catRes.key]?.canonicalName || catRes.key}」。`, '補填共用參數。');
    }

    const def = defs[catRes.key] || {};
    const bucket = (def.farBucket || 'UNKNOWN').toUpperCase();
    const prefix = def.codePrefix || 'A';
    const seqK = `${lvl}|${prefix}`;
    const seq = (seqMap.get(seqK) || 0) + 1;
    seqMap.set(seqK, seq);
    const fCode = a.formulaCode ? String(a.formulaCode).trim() : `${prefix}-${shortFloorToken(lvl)}-${String(seq).padStart(2, '0')}`;

    const modelSqm = roundHalfUp(a.areaSqm, dec);
    let shapeType = '模型面積實測', geomFormula = `Revit面積實測 = ${modelSqm.toFixed(dec)}`, fSqm = modelSqm, shortSideM = 0, isDec = false;
    if (Array.isArray(a.boundaryLoops) && a.boundaryLoops.length > 0) {
      const outer = a.boundaryLoops[0];
      const decRes = outer.hasNonLinearEdge ? { success: false, pts: simplifyPoly(outer.pointsMm) } : decomposeLoop(outer.pointsMm, rules.formulaStandards || {});
      shortSideM = decRes.shortSideM || estimateMinimumBoundingDepthM(decRes.pts);
      if (decRes.success) {
        shapeType = decRes.shapeType;
        fSqm = decRes.formulaAreaSqm;
        geomFormula = `${decRes.terms.join(' + ')} = ${fSqm.toFixed(dec)}`;
        isDec = true;
      }
    }
    const delta = roundHalfUp(Math.abs(fSqm - modelSqm), 4);
    const withinTol = delta <= (rules.formulaStandards?.areaToleranceSqm ?? 0.05);
    if (!withinTol) {
      addIssue('AC-06-FORMULA-TOLERANCE', 'AC-06', 'WARNING', '建照算式精度', bldg, lvl, `${fCode} ${label}`, `${delta.toFixed(3)} m²`, '<= 0.05 m²', `算式面積與實測差異過大。`, '檢查斜邊或分割矩形。');
    }

    if (a.storedFormulaText) {
      const m = String(a.storedFormulaText).match(/=\s*([0-9][0-9,]*(?:\.[0-9]+)?)\s*(?:m²|m2|㎡)?\s*$/i);
      if (m) {
        const parsed = Number(m[1].replace(/,/g, ''));
        if (Number.isFinite(parsed) && Math.abs(parsed - a.areaSqm) > (rules.formulaStandards?.areaToleranceSqm ?? 0.05)) {
          addIssue('AC-06-STORED-FORMULA-DRIFT', 'AC-06', 'WARNING', '圖面算式同步', bldg, lvl, `${fCode} ${label}`, `${parsed.toFixed(dec)} vs ${modelSqm.toFixed(dec)}`, '<= 0.05 m²', '既有建照計算式欄位與實測面積不符。', '重算並更新計算式。');
        }
      }
    }

    if (bucket === 'EXEMPT_BALCONY' && shortSideM > (lim.balconyMaxDepthM ?? 2.0) + (lim.balconyDepthToleranceM ?? 0.03)) {
      addIssue('AC-04-BALCONY-DEPTH', 'AC-04', 'WARNING', '建技規 §1 第3款・§162', bldg, lvl, `${fCode} ${label}`, `${shortSideM.toFixed(2)} m`, '<= 2.00 m', `陽台實測短邊深 ${shortSideM.toFixed(2)} m 超過 2.0 m。`, '超過 2.0 m 部分應計入建築面積與容積。');
    }

    formulaItems.push({
      elementId: a.elementId || 0, building: bldg, level: lvl, formulaCode: fCode, name: label,
      categoryKey: catRes.key, categoryName: def.canonicalName || '未分類', farBucket: bucket,
      shapeType, geometricFormula: geomFormula, formulaAreaSqm: fSqm, modelAreaSqm: modelSqm,
      deltaSqm: delta, isDecomposed: isDec, withinTolerance: withinTol, measuredShortSideM: shortSideM,
      codeArticle: def.codeArticle || '', status: bucket === 'UNKNOWN' ? 'BLOCKER' : (withinTol ? 'PASS' : 'WARNING')
    });

    const fk = `${bldg}|${lvl}`;
    if (!floorMap.has(fk)) {
      floorMap.set(fk, {
        building: bldg, level: lvl, sortOrder: parseFloorNumber(lvl) ?? (a.levelElevationM || 0),
        farAreaSqm: 0, mepExemptSqm: 0, stairExemptSqm: 0, committeeExemptSqm: 0,
        balconyAreaSqm: 0, balconyAllowedSqm: 0, balconyExcessSqm: 0,
        penthouseAreaSqm: 0, basementParkingSqm: 0, voidAreaSqm: 0,
        totalFloorAreaSqm: 0, effectiveFarSqm: 0, status: 'PASS'
      });
    }
    const fr = floorMap.get(fk);
    const sqm = Number(a.areaSqm);
    if (bucket === 'FAR') { fr.farAreaSqm += sqm; rawFar += sqm; }
    else if (bucket === 'EXEMPT_15_MEP') { fr.mepExemptSqm += sqm; mepSum += sqm; }
    else if (bucket === 'EXEMPT_15_STAIR') { fr.stairExemptSqm += sqm; stairSum += sqm; }
    else if (bucket === 'EXEMPT_15_COMMITTEE') { fr.committeeExemptSqm += sqm; commSum += sqm; }
    else if (bucket === 'EXEMPT_BALCONY') { fr.balconyAreaSqm += sqm; balSum += sqm; }
    else if (bucket === 'EXEMPT_PENTHOUSE') { fr.penthouseAreaSqm += sqm; phFloorSum += sqm; penthouseByLvl.set(lvl, (penthouseByLvl.get(lvl) || 0) + sqm); }
    else if (bucket === 'EXEMPT_BASEMENT_PARKING') { fr.basementParkingSqm += sqm; parkSum += sqm; }
    else if (bucket === 'NON_FLOOR_VOID') { fr.voidAreaSqm += sqm; }

    if (!['NON_FLOOR_VOID', 'BUILDING_COVERAGE', 'EXCAVATION', 'UNKNOWN'].includes(bucket)) {
      permitByLvl.set(lvl, (permitByLvl.get(lvl) || 0) + sqm);
    }
    if (!isBasementLevel(lvl) && !isPenthouseLevel(lvl) && !isRoofLevel(lvl) && ['FAR', 'EXEMPT_15_MEP', 'EXEMPT_15_STAIR', 'EXEMPT_15_COMMITTEE'].includes(bucket)) {
      aboveFootprintByLvl.set(lvl, (aboveFootprintByLvl.get(lvl) || 0) + sqm);
    }
    if (isBasementLevel(lvl) && !['NON_FLOOR_VOID', 'BUILDING_COVERAGE', 'EXCAVATION'].includes(bucket)) {
      baseFootprintByLvl.set(lvl, (baseFootprintByLvl.get(lvl) || 0) + sqm);
    }
  }

  let covSqm = 0, covBasis = '尚無地上層資料';
  const validCov = (snap.coverageAreas || []).filter(x => x.isPlaced !== false && Number(x.areaSqm || 0) > 0);
  if (validCov.length > 0) {
    const m = new Map();
    for (const c of validCov) m.set(c.level || '建築面積', (m.get(c.level || '建築面積') || 0) + Number(c.areaSqm));
    covSqm = Math.max(...m.values());
    covBasis = `專用方案：${snap.coverageSchemeName || '建築面積'}`;
  } else if (aboveFootprintByLvl.size > 0) {
    covSqm = Math.max(...aboveFootprintByLvl.values());
    covBasis = '推估自地上最大層';
  }
  covSqm = roundHalfUp(covSqm, dec);

  let totalExcessBal = 0;
  const balconyRows = [];
  const floorRows = [...floorMap.values()].sort((a, b) => a.sortOrder - b.sortOrder);
  const byLvl = new Map();
  for (const r of floorRows) {
    if (!byLvl.has(r.level)) byLvl.set(r.level, []);
    byLvl.get(r.level).push(r);
  }
  for (const [lvl, list] of byLvl.entries()) {
    const lvBal = list.reduce((acc, x) => acc + x.balconyAreaSqm, 0);
    if (lvBal <= 0.0001) continue;
    const lvBase = list.reduce((acc, x) => acc + x.farAreaSqm + x.mepExemptSqm + x.stairExemptSqm + x.committeeExemptSqm + x.balconyAreaSqm, 0);
    const useFloor = lim.balconyCapBasis === 'floor_area_10pct' || covSqm <= 0.01;
    const allowed = roundHalfUp(Math.max(useFloor ? lvBase * (lim.balconyFloorAreaRatio ?? 0.1) : covSqm * (lim.balconyBuildingAreaRatio ?? 0.125), lim.balconyMinExemptSqm ?? 8), dec);
    const excess = Math.max(0, roundHalfUp(lvBal - allowed, dec));
    totalExcessBal += excess;
    if (excess > 0.01) {
      addIssue('AC-04-BALCONY-CAP-EXCEEDED', 'AC-04', lim.carryBackExcessToFar !== false ? 'WARNING' : 'BLOCKER', '建技規 §162-1(1)', '-', lvl, `${lvl} 陽台合計`, `${lvBal.toFixed(dec)} m²`, `<= ${allowed.toFixed(dec)} m²`, `${lvl} 陽台超過免計上限 ${excess.toFixed(dec)} m²。`, '超標部分回計入實設容積。');
    }
    balconyRows.push({ level: lvl, floorBaseSqm: roundHalfUp(useFloor ? lvBase : covSqm, dec), balconyAreaSqm: roundHalfUp(lvBal, dec), allowedSqm: allowed, excessSqm: excess, status: excess > 0.01 ? 'WARNING' : 'PASS' });
    for (const r of list) {
      const share = lvBal > 0 ? r.balconyAreaSqm / lvBal : 0;
      r.balconyAllowedSqm = roundHalfUp(allowed * share, dec);
      r.balconyExcessSqm = roundHalfUp(excess * share, dec);
    }
  }

  let totalFloorAll = 0;
  for (const r of floorRows) {
    r.farAreaSqm = roundHalfUp(r.farAreaSqm, dec);
    r.mepExemptSqm = roundHalfUp(r.mepExemptSqm, dec);
    r.stairExemptSqm = roundHalfUp(r.stairExemptSqm, dec);
    r.committeeExemptSqm = roundHalfUp(r.committeeExemptSqm, dec);
    r.balconyAreaSqm = roundHalfUp(r.balconyAreaSqm, dec);
    r.penthouseAreaSqm = roundHalfUp(r.penthouseAreaSqm, dec);
    r.basementParkingSqm = roundHalfUp(r.basementParkingSqm, dec);
    r.totalFloorAreaSqm = roundHalfUp(r.farAreaSqm + r.mepExemptSqm + r.stairExemptSqm + r.committeeExemptSqm + r.balconyAreaSqm + r.penthouseAreaSqm + r.basementParkingSqm, dec);
    r.effectiveFarSqm = roundHalfUp(r.farAreaSqm + (lim.carryBackExcessToFar !== false ? r.balconyExcessSqm : 0), dec);
    r.status = r.balconyExcessSqm > 0.01 ? 'WARNING' : 'PASS';
    totalFloorAll += r.totalFloorAreaSqm;
  }

  const siteArea = Math.max(0, Number(site.siteAreaSqm || 0));
  const statutoryFarSqm = roundHalfUp(siteArea * (site.maxFarPct || 0) / 100, dec);
  const bonusFarSqm = roundHalfUp(siteArea * (site.bonusFarPct || 0) / 100, dec);
  const maxAllowedFarSqm = roundHalfUp(statutoryFarSqm + bonusFarSqm, dec);
  const base15 = site.exemptionBaseMode === 'total_allowed' ? maxAllowedFarSqm : statutoryFarSqm;
  const cap15Sqm = roundHalfUp(base15 * (lim.exemption15CapRatio ?? 0.15), dec);
  const total15 = roundHalfUp(mepSum + stairSum + commSum, dec);
  const excess15 = (siteArea > 0 && cap15Sqm > 0) ? Math.max(0, roundHalfUp(total15 - cap15Sqm, dec)) : 0;
  const util15 = cap15Sqm > 0 ? roundHalfUp(total15 / cap15Sqm * 100, 2) : 0;
  if (siteArea > 0 && excess15 > 0.01) {
    addIssue('AC-03-EXEMPT15-EXCEEDED', 'AC-03', lim.carryBackExcessToFar !== false ? 'WARNING' : 'BLOCKER', '建技規 §162-1(2)(3)', '-', '全棟', '免計 15% 合計', `${total15.toFixed(dec)} m²`, `<= ${cap15Sqm.toFixed(dec)} m²`, `免計 15% 超出 ${excess15.toFixed(dec)} m²。`, '超標部分回計容積。');
  }

  rawFar = roundHalfUp(rawFar, dec);
  totalExcessBal = roundHalfUp(totalExcessBal, dec);
  const effFar = roundHalfUp(rawFar + (lim.carryBackExcessToFar !== false ? (totalExcessBal + excess15) : 0), dec);
  const actCovPct = siteArea > 0 ? roundHalfUp(covSqm / siteArea * 100, 2) : 0;
  const actFarPct = siteArea > 0 ? roundHalfUp(effFar / siteArea * 100, 2) : 0;

  if (siteArea <= 0) {
    addIssue('AC-02-MISSING-SITE-AREA', 'AC-02', 'WARNING', '分區管制', '-', '全區', '基地面積', '0', '> 0', '基地面積為 0。', '補填基地面積。');
  } else {
    if (actCovPct > (site.maxBuildingCoveragePct || 0) + 0.01) {
      addIssue('AC-02-COVERAGE-EXCEEDED', 'AC-02', 'BLOCKER', '建技規 §1 第3款', '-', '全區', '實設建蔽率', `${actCovPct}%`, `<= ${site.maxBuildingCoveragePct}%`, '建蔽率超標！', '縮減最大水平投影。');
    }
    if (effFar > maxAllowedFarSqm + 0.01) {
      addIssue('AC-02-FAR-EXCEEDED', 'AC-02', 'BLOCKER', '建技規 §161', '-', '全棟', '實設容積', `${effFar.toFixed(dec)} m²`, `<= ${maxAllowedFarSqm.toFixed(dec)} m²`, '實設容積（含回計）超過上限！', '檢討容積與免計面積。');
    }
  }

  const phProj = penthouseByLvl.size > 0 ? roundHalfUp(Math.max(...penthouseByLvl.values()), dec) : 0;
  const phAllow = covSqm > 0 ? roundHalfUp(Math.max(covSqm * (lim.penthouseMaxRatioOfBuildingArea ?? 0.125), lim.penthouseMinAllowedSqm ?? 25), dec) : (lim.penthouseMinAllowedSqm ?? 25);
  if (phProj > phAllow + 0.01) {
    addIssue('AC-05-PENTHOUSE-EXCEEDED', 'AC-05', 'BLOCKER', '建技規 §1 第10款', '-', '屋突層', '屋突水平投影', `${phProj} m²`, `<= ${phAllow} m²`, '屋突投影超過建築面積 1/8！', '縮減屋突外廓。');
  }

  let excSqm = 0;
  const validExc = (snap.excavationAreas || []).filter(x => x.isPlaced !== false && Number(x.areaSqm || 0) > 0);
  if (validExc.length > 0) excSqm = roundHalfUp(Math.max(...validExc.map(x => Number(x.areaSqm))), dec);
  else if (baseFootprintByLvl.size > 0) excSqm = roundHalfUp(Math.max(...baseFootprintByLvl.values()), dec);
  const actExcPct = siteArea > 0 ? roundHalfUp(excSqm / siteArea * 100, 2) : 0;
  if (siteArea > 0 && excSqm > 0 && (site.maxExcavationRatePct || 0) > 0 && actExcPct > site.maxExcavationRatePct + 0.01) {
    addIssue('AC-05-EXCAVATION-EXCEEDED', 'AC-05', 'BLOCKER', '開挖率管制', '-', '地下層', '地下開挖率', `${actExcPct}%`, `<= ${site.maxExcavationRatePct}%`, '地下開挖率超標！', '縮減地下開挖範圍。');
  }

  const reconciliations = [];
  if (snap.referenceLevelTotalsSqm) {
    for (const [rl, rv] of Object.entries(snap.referenceLevelTotalsSqm)) {
      const pv = roundHalfUp(permitByLvl.get(rl) || 0, dec);
      const rSqm = roundHalfUp(rv, dec);
      const diff = roundHalfUp(pv - rSqm, dec);
      const diffPct = Math.max(pv, rSqm) > 0 ? roundHalfUp(Math.abs(diff) / Math.max(pv, rSqm) * 100, 2) : 0;
      let rStat = 'PASS';
      if (pv <= 0.01 && rSqm >= (rules.reconciliation?.minRefFloorAreaSqm ?? 5)) {
        rStat = 'BLOCKER';
        addIssue('AC-07-MISSING-FLOOR', 'AC-07', 'BLOCKER', '跨方案對帳', '-', rl, `${rl} 漏層`, '0 m²', `${rSqm} m²`, `建照方案於 ${rl} 漏繪面積。`, '補繪該層 Area。');
      }
      reconciliations.push({ level: rl, permitTotalSqm: pv, referenceAreaSqm: rSqm, diffSqm: diff, diffPercent: diffPct, status: rStat });
    }
  }

  return {
    meta: {
      documentTitle: snap.documentTitle || 'SnapshotModel',
      profileName: rules.profileName || '',
      farSchemeName: snap.farSchemeName || '',
      generatedAt: new Date().toISOString().replace('T', ' ').slice(0, 19)
    },
    summary: {
      siteAreaSqm: siteArea, buildingCoverageAreaSqm: covSqm, buildingCoverageBasis: covBasis,
      actualCoveragePct: actCovPct, maxCoveragePct: site.maxBuildingCoveragePct || 0,
      statutoryFarSqm, bonusFarSqm, maxAllowedFarSqm, rawFarAreaSqm: rawFar,
      excessBalconyCarryBackSqm: totalExcessBal, excessExempt15CarryBackSqm: excess15,
      effectiveFarAreaSqm: effFar, actualFarPct: actFarPct, maxFarPct: site.maxFarPct || 0,
      bonusFarPct: site.bonusFarPct || 0, maxAllowedFarPct: (site.maxFarPct || 0) + (site.bonusFarPct || 0),
      penthouseProjectedSqm: phProj, penthouseTotalFloorSqm: roundHalfUp(phFloorSum, dec), penthouseAllowedSqm: phAllow,
      excavationAreaSqm: excSqm, actualExcavationPct: actExcPct, maxExcavationPct: site.maxExcavationRatePct || 0,
      totalFloorAreaSqm: roundHalfUp(totalFloorAll, dec), totalAreaCount: formulaItems.length,
      blockerCount: issues.filter(i => i.severity === 'BLOCKER').length,
      warningCount: issues.filter(i => i.severity === 'WARNING').length,
      infoCount: issues.filter(i => i.severity === 'INFO').length
    },
    exemption15: {
      statutoryFarSqm, baseFarFor15Sqm: base15, cap15Sqm,
      mepSqm: roundHalfUp(mepSum, dec), stairSqm: roundHalfUp(stairSum, dec), committeeSqm: roundHalfUp(commSum, dec),
      totalExempt15Sqm: total15, excessExempt15Sqm: excess15, utilizationPct: util15,
      status: excess15 > 0.01 ? 'WARNING' : 'PASS'
    },
    issues, floorRows, balconyRows, formulaItems, reconciliations
  };
}

export function exportPermitReports(result, outDir) {
  fs.mkdirSync(outDir, { recursive: true });
  const htmlPath = path.join(outDir, 'area-qa-report.html');
  const xlsxPath = path.join(outDir, 'area-qa-signoff.xlsx');
  writeAreaHtml(result, htmlPath);

  const s = result.summary;
  const e15 = result.exemption15;
  const floors = result.floorRows || [];
  const fLast = floors.length + 1;
  const fTotal = floors.length + 2;
  const s2Name = '02_分層面積統計表';

  const sheet1 = {
    name: '01_執照面積總表',
    enableAutoFilter: false,
    rowSeverityColIndex: 4,
    columns: [
      { header: '項目', width: 26 }, { header: '法規依據', width: 18 },
      { header: '實測 / 設定', width: 16 }, { header: '法定上限', width: 16 },
      { header: '判定 / 使用率', width: 14 }, { header: '說明', width: 42 }
    ],
    rows: [
      ['專案名稱', '-', result.meta.documentTitle, '', '', ''],
      ['基地面積 (m²)', '地籍', nCell(s.siteAreaSqm, 6), '', '', ''],
      ['法定建蔽率上限', '都計', nCell((s.maxCoveragePct || 0) / 100, 7), '', '', ''],
      ['實設建築面積 (m²)', '§1', nCell(s.buildingCoverageAreaSqm, 6), fCell('C3*C4', s.siteAreaSqm * s.maxCoveragePct / 100, 6), s.actualCoveragePct <= s.maxCoveragePct ? 'PASS' : 'BLOCKER', s.buildingCoverageBasis],
      ['實設容積總面積 (m²)', '§161', fCell(floors.length > 0 ? `'${s2Name}'!N${fTotal}` : String(s.effectiveFarAreaSqm), s.effectiveFarAreaSqm, 8), nCell(s.maxAllowedFarSqm, 8), s.effectiveFarAreaSqm <= s.maxAllowedFarSqm + 0.01 ? 'PASS' : 'BLOCKER', '含陽台與15%超限回計'],
      ['§162 免計 15% 合計 (m²)', '§162', nCell(e15.totalExempt15Sqm, 6), nCell(e15.cap15Sqm, 6), fCell('MAX(0,C7-D7)', e15.excessExempt15Sqm, 6), 'D7=上限 / E7=超限'],
      ['屋突水平投影 (m²)', '§1 第10款', nCell(s.penthouseProjectedSqm, 6), fCell('MAX(C5*0.125,25)', s.penthouseAllowedSqm, 6), s.penthouseProjectedSqm <= s.penthouseAllowedSqm + 0.01 ? 'PASS' : 'BLOCKER', 'Max(建築面積×1/8, 25)'],
      ['全棟總樓地板 (m²)', '總表', fCell(floors.length > 0 ? `'${s2Name}'!M${fTotal}` : String(s.totalFloorAreaSqm), s.totalFloorAreaSqm, 8), '', '', '']
    ]
  };

  const s2Rows = floors.map((fr, idx) => {
    const r = idx + 2;
    return [
      fr.building, fr.level,
      nCell(fr.farAreaSqm, 6), nCell(fr.mepExemptSqm, 6), nCell(fr.stairExemptSqm, 6), nCell(fr.committeeExemptSqm, 6),
      nCell(fr.balconyAreaSqm, 6), nCell(fr.balconyAllowedSqm, 6), fCell(`MAX(0,G${r}-H${r})`, fr.balconyExcessSqm, 6),
      nCell(fr.penthouseAreaSqm, 6), nCell(fr.basementParkingSqm, 6), nCell(fr.voidAreaSqm, 6),
      fCell(`SUM(C${r}:G${r},J${r}:K${r})`, fr.totalFloorAreaSqm, 6),
      fCell(`C${r}+I${r}`, fr.effectiveFarSqm, 6),
      fr.status
    ];
  });
  if (floors.length > 0) {
    s2Rows.push([
      '合計', `共 ${floors.length} 層`,
      fCell(`SUM(C2:C${fLast})`, s.rawFarAreaSqm, 8),
      fCell(`SUM(D2:D${fLast})`, e15.mepSqm, 8),
      fCell(`SUM(E2:E${fLast})`, e15.stairSqm, 8),
      fCell(`SUM(F2:F${fLast})`, e15.committeeSqm, 8),
      fCell(`SUM(G2:G${fLast})`, floors.reduce((a, b) => a + b.balconyAreaSqm, 0), 8),
      fCell(`SUM(H2:H${fLast})`, floors.reduce((a, b) => a + b.balconyAllowedSqm, 0), 8),
      fCell(`SUM(I2:I${fLast})`, s.excessBalconyCarryBackSqm, 8),
      fCell(`SUM(J2:J${fLast})`, s.penthouseTotalFloorSqm, 8),
      fCell(`SUM(K2:K${fLast})`, floors.reduce((a, b) => a + b.basementParkingSqm, 0), 8),
      fCell(`SUM(L2:L${fLast})`, 0, 8),
      fCell(`SUM(M2:M${fLast})`, s.totalFloorAreaSqm, 8),
      fCell(`SUM(N2:N${fLast})`, s.rawFarAreaSqm + s.excessBalconyCarryBackSqm, 8),
      'PASS'
    ]);
  }
  const sheet2 = {
    name: s2Name,
    rowSeverityColIndex: 14,
    enableAutoFilter: floors.length > 0,
    autoFilterLastRowOverride: floors.length > 0 ? fLast : 1,
    summaryRowExcelIndex: floors.length > 0 ? fTotal : null,
    columns: [
      { header: '棟別', width: 10 }, { header: '樓層', width: 10 },
      { header: '一般容積', width: 13 }, { header: '機電免計', width: 13 },
      { header: '梯廳安全梯', width: 14 }, { header: '管委會', width: 12 },
      { header: '陽台實設', width: 13 }, { header: '陽台上限', width: 13 },
      { header: '陽台超限', width: 13 }, { header: '屋突', width: 12 },
      { header: '停車避難', width: 14 }, { header: '挑空', width: 11 },
      { header: '樓地板合計', width: 14 }, { header: '實計容積', width: 14 },
      { header: '狀態', width: 10 }
    ],
    rows: s2Rows
  };

  const sheet3 = {
    name: '03_待修正簽核清單',
    rowSeverityColIndex: 2,
    columns: [
      { header: '規則碼', width: 22 }, { header: '群組', width: 8 },
      { header: '等級', width: 10 }, { header: '法規', width: 18 },
      { header: '樓層', width: 10 }, { header: '所在空間', width: 24 }, { header: '元件名稱', width: 24 },
      { header: '實測值', width: 16 }, { header: '基準值', width: 16 },
      { header: '異常說明', width: 42 }, { header: '建議處置', width: 38 }
    ],
    rows: (result.issues || []).map(i => [i.code, i.group, i.severity, i.codeArticle, i.level, i.spaceLocation, i.elementName, i.measuredValue, i.limitValue, i.message, i.suggestion])
  };

  writeXlsxWorkbook(xlsxPath, [sheet1, sheet2, sheet3]);
  return { htmlPath, xlsxPath };
}

function main() {
  const args = process.argv.slice(2);
  const getArg = (flag) => { const idx = args.indexOf(flag); return idx >= 0 ? args[idx + 1] : ''; };
  const snapPath = getArg('--snapshot');
  const rulesPath = getArg('--rules') || DEFAULT_RULES_PATH;
  const outDir = getArg('--out') || path.resolve(process.cwd(), 'area-qa-out');

  if (!snapPath || !fs.existsSync(snapPath)) {
    console.error('用法: node area-audit-engine.mjs --snapshot <raw.json> [--rules <rules.json>] [--out <outDir>]');
    process.exit(1);
  }
  const snap = JSON.parse(fs.readFileSync(snapPath, 'utf8'));
  const rules = JSON.parse(fs.readFileSync(rulesPath, 'utf8'));
  const result = evaluatePermitSnapshot(snap, rules);
  const files = exportPermitReports(result, outDir);
  console.log(`[OK] 檢核完成：BLOCKER=${result.summary.blockerCount}, WARNING=${result.summary.warningCount}, INFO=${result.summary.infoCount}`);
  console.log(`[OK] HTML: ${files.htmlPath}`);
  console.log(`[OK] XLSX: ${files.xlsxPath}`);
}

const isCli = process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isCli) main();
