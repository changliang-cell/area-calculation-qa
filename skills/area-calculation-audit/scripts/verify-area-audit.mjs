#!/usr/bin/env node
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';
import { evaluatePermitSnapshot, exportPermitReports, estimateMinimumBoundingDepthM } from './area-audit-engine.mjs';
import { validateRulesObject } from './validate-rules.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const RULES_DIR = path.resolve(__dirname, '..', 'rules');

function rotatePts(pts, deg) {
  const rad = deg * Math.PI / 180;
  const c = Math.cos(rad), s = Math.sin(rad);
  return pts.map(([x, y]) => [x * c - y * s, x * s + y * c]);
}

function readZipEntries(buf) {
  const entries = new Map();
  let offset = 0;
  while (offset + 30 <= buf.length && buf.readUInt32LE(offset) === 0x04034b50) {
    const compLen = buf.readUInt32LE(offset + 18);
    const nameLen = buf.readUInt16LE(offset + 26);
    const extraLen = buf.readUInt16LE(offset + 28);
    const name = buf.slice(offset + 30, offset + 30 + nameLen).toString('utf8');
    const compStart = offset + 30 + nameLen + extraLen;
    const compBuf = buf.slice(compStart, compStart + compLen);
    entries.set(name, zlib.inflateRawSync(compBuf).toString('utf8'));
    offset = compStart + compLen;
  }
  return entries;
}

const natRules = JSON.parse(fs.readFileSync(path.join(RULES_DIR, 'tw-permit-national-standard.preset.json'), 'utf8'));
assert.equal(validateRulesObject(natRules).length, 0);

// Rotated balcony short-side check
const rotBalPts = rotatePts([[0, 0], [6000, 0], [6000, 2400], [0, 2400]], 35);
assert.ok(Math.abs(estimateMinimumBoundingDepthM(rotBalPts) - 2.4) < 0.01);

const snap = {
  documentTitle: 'NodeTest<script>xss</script>',
  farSchemeFound: true,
  farSchemeName: '建照容積方案',
  coverageSchemeName: '建築面積方案',
  farAreas: [
    { elementId: 1, name: '1F 商業區', level: '1F', building: 'A棟', explicitCategory: '計入容積樓地板', areaSqm: 1500, isPlaced: true, isEnclosed: true },
    { elementId: 2, name: '2F 辦公區', level: '2F', building: 'A棟', explicitCategory: '計入容積樓地板', areaSqm: 1500, isPlaced: true, isEnclosed: true, storedFormulaText: '30.00×40.00 = 1200.00' },
    { elementId: 3, name: '2F 深陽台', level: '2F', building: 'A棟', explicitCategory: '陽台面積', areaSqm: 95, isPlaced: true, isEnclosed: true, boundaryLoops: [{ pointsMm: rotBalPts, hasNonLinearEdge: false }] },
    { elementId: 4, name: '1F 機房', level: '1F', building: 'A棟', explicitCategory: '免計容積-機電空間', areaSqm: 480, isPlaced: true, isEnclosed: true },
    { elementId: 5, name: 'R1F 屋突', level: 'R1F', building: 'A棟', explicitCategory: '屋頂突出物', areaSqm: 100, isPlaced: true, isEnclosed: true }
  ],
  coverageAreas: [{ elementId: 10, name: '投影', level: '1F', areaSqm: 620, isPlaced: true }],
  referenceLevelTotalsSqm: { '1F': 1980, '2F': 1595, '3F': 400 }
};

const res = evaluatePermitSnapshot(snap, natRules);
const codes = new Set(res.issues.map(i => i.code));
for (const c of ['AC-02-COVERAGE-EXCEEDED', 'AC-02-FAR-EXCEEDED', 'AC-03-EXEMPT15-EXCEEDED', 'AC-04-BALCONY-CAP-EXCEEDED', 'AC-04-BALCONY-DEPTH', 'AC-05-PENTHOUSE-EXCEEDED', 'AC-06-STORED-FORMULA-DRIFT', 'AC-07-MISSING-FLOOR']) {
  assert.ok(codes.has(c), `Expected ${c}`);
}
assert.ok(res.issues.every(i => i.spaceLocation && i.elementName), 'All area issues have spaceLocation & elementName');

const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'area-node-qa-'));
try {
  const { htmlPath, xlsxPath } = exportPermitReports(res, tmp);
  const html = fs.readFileSync(htmlPath, 'utf8');
  assert.ok(!html.includes('<script>xss</script>'));
  assert.ok(!/https?:\/\//i.test(html), 'HTML must be 100% offline with zero http/https links');

  const entries = readZipEntries(fs.readFileSync(xlsxPath));
  assert.ok(entries.has('xl/worksheets/sheet1.xml'));
  assert.ok(entries.has('xl/worksheets/sheet2.xml'));
  assert.ok(entries.get('xl/worksheets/sheet1.xml').includes('<f>MAX(C5*0.125,25)</f>'));
  assert.ok(entries.get('xl/worksheets/sheet2.xml').includes('<f>SUM(C2:C'));
  console.log('ALL NODEJS AREA-CALCULATION-QA ASSERTIONS PASSED.');
} finally {
  fs.rmSync(tmp, { recursive: true, force: true });
}
