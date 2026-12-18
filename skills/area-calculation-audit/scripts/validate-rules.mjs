#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const RULES_DIR = path.resolve(__dirname, '..', 'rules');

export function validateRulesObject(obj, fileLabel = '<memory>') {
  const errors = [];
  if (!obj || typeof obj !== 'object') {
    return [`${fileLabel}: 根節點必須為 JSON Object`];
  }
  if (!obj.profileName || typeof obj.profileName !== 'string') {
    errors.push(`${fileLabel}: 缺少字串欄位 profileName`);
  }
  const sc = obj.siteConfig;
  if (!sc || typeof sc !== 'object') {
    errors.push(`${fileLabel}: 缺少 siteConfig`);
  } else {
    for (const numKey of ['siteAreaSqm', 'maxBuildingCoveragePct', 'maxFarPct', 'bonusFarPct', 'maxExcavationRatePct', 'warningUtilizationPct']) {
      if (typeof sc[numKey] !== 'number' || Number.isNaN(sc[numKey]) || sc[numKey] < 0) {
        errors.push(`${fileLabel}: siteConfig.${numKey} 必須為非負數值`);
      }
    }
  }
  const lim = obj.regulatoryLimits;
  if (!lim || typeof lim !== 'object') {
    errors.push(`${fileLabel}: 缺少 regulatoryLimits`);
  } else {
    if (typeof lim.exemption15CapRatio !== 'number' || lim.exemption15CapRatio <= 0) {
      errors.push(`${fileLabel}: regulatoryLimits.exemption15CapRatio 必須大於 0`);
    }
    if (typeof lim.balconyMaxDepthM !== 'number' || lim.balconyMaxDepthM <= 0) {
      errors.push(`${fileLabel}: regulatoryLimits.balconyMaxDepthM 必須大於 0`);
    }
  }
  if (!obj.categoryDefinitions || typeof obj.categoryDefinitions !== 'object' || Object.keys(obj.categoryDefinitions).length < 8) {
    errors.push(`${fileLabel}: categoryDefinitions 至少須包含 8 類標準執照面積分類`);
  } else {
    for (const [k, def] of Object.entries(obj.categoryDefinitions)) {
      if (!def.canonicalName || !def.farBucket) {
        errors.push(`${fileLabel}: categoryDefinitions.${k} 缺少 canonicalName 或 farBucket`);
      }
      if (!Array.isArray(def.rgb) || def.rgb.length !== 3) {
        errors.push(`${fileLabel}: categoryDefinitions.${k}.rgb 必須為 3 元 RGB 陣列`);
      }
    }
  }
  return errors;
}

function main() {
  const argPath = process.argv[2];
  const files = argPath
    ? [path.resolve(argPath)]
    : fs.readdirSync(RULES_DIR).filter(f => f.endsWith('.json')).sort().map(f => path.join(RULES_DIR, f));

  if (files.length === 0) {
    console.error('找不到任何規則 JSON 檔。');
    process.exit(1);
  }

  let totalErrors = 0;
  for (const file of files) {
    const raw = fs.readFileSync(file, 'utf8');
    let obj;
    try {
      obj = JSON.parse(raw);
    } catch (e) {
      console.error(`[FAIL] ${path.basename(file)}: JSON 解析失敗 -> ${e.message}`);
      totalErrors++;
      continue;
    }
    const errs = validateRulesObject(obj, path.basename(file));
    if (errs.length > 0) {
      totalErrors += errs.length;
      for (const err of errs) console.error(`[FAIL] ${err}`);
    } else {
      console.log(`[OK] ${path.basename(file)} 驗證通過（${Object.keys(obj.categoryDefinitions).length} 類分類）`);
    }
  }

  if (totalErrors > 0) process.exit(1);
}

const isCli = process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (isCli) main();
