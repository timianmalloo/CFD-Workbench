#!/usr/bin/env node
// Headless Chromium browser oracle for docs/mockups/guided-ai-assistant.html.
// Verifies: 0 external network requests, 0 console/page errors, all 8 states x 3 themes WCAG 2.2 AA contrast,
// 4 viewports (1440/1280/1024/640) 0 horizontal overflow, all 4 canonical conversational CAD prompts
// (live SVG morph, Before->After diff, Apply rev increment, 1-step Undo baseline restore), free-text parser,
// refused-floor repair link, base-drift guard, contextual tooltips + Escape, AI-04 modal, and 0 LAB-01 banned claims.
// Usage: node tools/check-mockup-guided-ai.mjs [<node_modules dir containing playwright or playwright-core>]
// Writes docs/proof/guided-ai-assistant-browser-check.json (PII-free) and exits 1 if any gate fails.
import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const moduleRoot = process.argv[2];

async function loadPlaywright() {
  const candidates = moduleRoot
    ? [
        pathToFileURL(path.join(moduleRoot, 'playwright', 'index.mjs')).href,
        pathToFileURL(path.join(moduleRoot, 'playwright', 'index.js')).href,
        pathToFileURL(path.join(moduleRoot, 'playwright-core', 'index.mjs')).href,
        pathToFileURL(path.join(moduleRoot, 'playwright-core', 'index.js')).href
      ]
    : ['playwright', 'playwright-core'];
  for (const spec of candidates) {
    try {
      const mod = await import(spec);
      if (mod?.chromium) return mod;
      if (mod?.default?.chromium) return mod.default;
    } catch {
      // try next candidate
    }
  }
  throw new Error('Could not load playwright or playwright-core. Pass <node_modules dir> as argv[2].');
}

const { chromium } = await loadPlaywright();
const htmlPath = path.join(repo, 'docs', 'mockups', 'guided-ai-assistant.html');
const htmlStat = await fs.stat(htmlPath);

const LAB01_FORBIDDEN = /(?<![A-Za-z0-9-])(?:cavitation-free|ventilation-safe|optimized|best|recommended|certified|validated|converged)(?![A-Za-z0-9-])/gi;

const browser = await chromium.launch({ channel: 'chrome', headless: true });
const page = await browser.newPage({ viewport: { width: 1480, height: 960 } });

const pageErrors = [];
const consoleErrors = [];
const externalRequests = [];
page.on('pageerror', err => pageErrors.push(String(err)));
page.on('console', msg => {
  if (msg.type() === 'error') consoleErrors.push(msg.text());
});
page.on('request', req => {
  const url = req.url();
  if (!url.startsWith('file://') && !url.startsWith('data:')) {
    externalRequests.push(url);
  }
});

await page.goto(pathToFileURL(htmlPath).href, { waitUntil: 'load' });
const wait = ms => page.waitForTimeout(ms);

const STATES = [
  'guided-idle',
  'tooltip-coach',
  'qa-grounded',
  'cad-edit-preview',
  'no-key',
  'base-drift',
  'refused-floor',
  'withheld-lab01'
];
const THEMES = ['dark', 'light', 'contrast'];
const VIEWPORTS = [
  { key: 'desktop', width: 1480, height: 960 },
  { key: 'laptop', width: 1320, height: 860 },
  { key: 'compact', width: 1060, height: 780 },
  { key: 'reflow', width: 680, height: 940 }
];

// 1. Verify all 8 states x 3 themes: WCAG AA contrast + zero LAB-01 forbidden claims
const themeContrast = {};
const lab01Hits = [];
const stateMatrix = [];

for (const theme of THEMES) {
  await page.selectOption('#h-theme', theme);
  await wait(20);
  for (const st of STATES) {
    await page.selectOption('#h-state', st);
    await wait(25);
    const audit = await page.evaluate(() => window.__auditResult);
    const visibleText = await page.evaluate(() => document.body.innerText);
    const matches = [...visibleText.matchAll(LAB01_FORBIDDEN)].map(m => m[0]);
    if (matches.length > 0) {
      lab01Hits.push({ theme, state: st, matches });
    }
    if (!themeContrast[theme]) {
      themeContrast[theme] = {
        fails: audit.fails,
        worstText: audit.worstText,
        worstUi: audit.worstUi,
        pairsAudited: audit.pairs.length
      };
    }
    stateMatrix.push({ theme, state: st, contrastFails: audit.fails, lab01Violations: matches.length });
  }
}

// 2. Verify all 4 viewports x key states: 0 horizontal overflow on shell & document
await page.selectOption('#h-theme', 'dark');
const viewportChecks = [];
for (const vp of VIEWPORTS) {
  await page.setViewportSize({ width: vp.width, height: vp.height });
  await page.selectOption('#h-viewport', vp.key);
  for (const st of ['guided-idle', 'tooltip-coach', 'cad-edit-preview', 'no-key']) {
    await page.selectOption('#h-state', st);
    await wait(25);
    const metrics = await page.evaluate(() => {
      const shell = document.getElementById('shell');
      const docOverflow = Math.max(0, document.documentElement.scrollWidth - window.innerWidth);
      const shellOverflow = Math.max(0, shell.scrollWidth - shell.clientWidth);
      return { docOverflow, shellOverflow, shellW: Math.round(shell.getBoundingClientRect().width) };
    });
    viewportChecks.push({ viewport: vp.key, state: st, ...metrics });
  }
}

// Restore Desktop 1480x960 for interactive verification
await page.setViewportSize({ width: 1480, height: 960 });
await page.selectOption('#h-viewport', 'desktop');
await page.selectOption('#h-theme', 'dark');
await page.selectOption('#h-state', 'cad-edit-preview');
await wait(30);

// 3. Interactive verification of all 4 user examples + Apply + Undo baseline restore
const exampleResults = {};
const presets = [
  { key: 'rounder', expectedDiffSubstr: 'Vertical · 24.0 mm', expectSectionMorph: false, expectPlanformMorph: true },
  { key: 'ar10', expectedDiffSubstr: '10.00', expectSectionMorph: false, expectPlanformMorph: true },
  { key: 'lift', expectedDiffSubstr: 'cfdw-surf-118', expectSectionMorph: true, expectPlanformMorph: false },
  { key: 'sweep', expectedDiffSubstr: '+14.5°', expectSectionMorph: false, expectPlanformMorph: true }
];

for (const pr of presets) {
  await page.locator(`.edit-chip[data-preset="${pr.key}"]`).click();
  await wait(30);

  const pre = await page.evaluate(() => ({
    rev: document.getElementById('rev-badge').textContent,
    planGhost: document.getElementById('planform-ghost')?.getAttribute('d') || '',
    planProp: document.getElementById('planform-proposed')?.getAttribute('d') || '',
    secGhost: document.getElementById('section-ghost')?.getAttribute('d') || '',
    secProp: document.getElementById('section-proposed')?.getAttribute('d') || '',
    diffText: document.getElementById('diff-table')?.innerText || '',
    opCount: document.querySelectorAll('#preview-op-list li').length
  }));

  let holdPolicyChangedSvg = null;
  if (pr.key === 'ar10') {
    const beforeHoldD = pre.planProp;
    await page.locator('.hold-btn[data-hold="HoldArea"]').click();
    await wait(25);
    const afterHoldD = await page.evaluate(() => document.getElementById('planform-proposed')?.getAttribute('d') || '');
    holdPolicyChangedSvg = beforeHoldD !== afterHoldD && afterHoldD.length > 0;
    await page.locator('.hold-btn[data-hold="HoldSpan"]').click();
    await wait(20);
  }

  // Apply -> verify rev increments r4 -> r5 and Undo enables
  await page.locator('#btn-apply-edit').click();
  await wait(25);
  const afterApply = await page.evaluate(() => ({
    rev: document.getElementById('rev-badge').textContent,
    undoDisabled: document.getElementById('btn-undo').disabled,
    acceptedPath: document.getElementById('planform-accepted')?.getAttribute('d') || ''
  }));

  // Undo -> verify rev returns to r4 and exact baseline path restored
  await page.locator('#btn-undo').click();
  await wait(25);
  const afterUndo = await page.evaluate(() => ({
    rev: document.getElementById('rev-badge').textContent,
    undoDisabled: document.getElementById('btn-undo').disabled,
    restoredPath: document.getElementById('planform-accepted')?.getAttribute('d') || ''
  }));

  exampleResults[pr.key] = {
    opCount: pr.key ? pre.opCount : 0,
    diffMatched: pre.diffText.includes(pr.expectedDiffSubstr),
    planformMorphPresent: pre.planGhost.length > 0 && pre.planProp.length > 0 && (pr.expectPlanformMorph ? pre.planGhost !== pre.planProp : pre.planGhost === pre.planProp),
    sectionMorphPresent: pr.expectSectionMorph ? (pre.secGhost.length > 0 && pre.secProp.length > 0 && pre.secGhost !== pre.secProp) : true,
    holdPolicyChangedSvg,
    applyIncrementedRev: pre.rev.startsWith('r4') && afterApply.rev.startsWith('r5') && !afterApply.undoDisabled,
    undoRestoredExactBaseline: afterUndo.rev === pre.rev && afterUndo.undoDisabled && afterUndo.restoredPath === pre.planGhost
  };
}

// 4. Free-text parser + HTML escaping + Refused floor repair + AI-04 modal (+ Tab trap) + Tooltips (+ Escape focus restore) + Harness/Sidebar controls + Base drift + No-key
await page.fill('#composer-input', 'make AR < 10 <img src=x onerror=window.__xss=1>');
await page.click('#btn-send');
await wait(25);
const htmlEscapingSafe = await page.evaluate(() =>
  !window.__xss &&
  document.querySelector('#preview-prompt-text img') === null &&
  (document.getElementById('preview-prompt-text')?.textContent || '').includes('AR < 10')
);

await page.fill('#composer-input', 'make the top rounder');
await page.click('#btn-send');
await wait(25);
const freeTextTopRounder = await page.evaluate(() =>
  (document.getElementById('preview-prompt-text')?.textContent || '').includes('top rounder') &&
  (document.getElementById('diff-table')?.innerText || '').includes('Vertical · 24.0 mm')
);

await page.fill('#composer-input', 'make the tip radius 95mm');
await page.click('#btn-send');
await wait(25);
const refusedShown = await page.evaluate(() => document.body.innerText.includes('DSL-TIP-RADIUS-BOUNDS'));
await page.click('#btn-repair-radius');
await wait(25);
const repairRecovered = await page.evaluate(() =>
  (document.getElementById('diff-table')?.innerText || '').includes('Vertical · 46.8 mm') &&
  !document.getElementById('btn-apply-edit')?.disabled
);

// AI-04 modal open + Tab focus trap + Escape close
await page.click('#btn-inspect-payload');
await wait(25);
const modalOpen = await page.evaluate(() =>
  document.getElementById('payload-modal').classList.contains('open') &&
  document.getElementById('modal-payload-text').textContent.includes('<<<CFDW_QUOTED_DATA')
);
await page.keyboard.press('Tab');
await page.keyboard.press('Tab');
await wait(15);
const modalFocusTrapped = await page.evaluate(() =>
  document.getElementById('payload-modal').contains(document.activeElement)
);
await page.keyboard.press('Escape');
await wait(20);
const modalClosedByEscape = await page.evaluate(() => !document.getElementById('payload-modal').classList.contains('open'));

// Contextual tooltips pin + Escape close + focus restored to triggering pin
await page.selectOption('#h-state', 'tooltip-coach');
await wait(25);
const tooltipVisible = await page.evaluate(() => !document.getElementById('coach-card').classList.contains('hidden'));
await page.keyboard.press('Escape');
await wait(20);
const tooltipClosedByEscape = await page.evaluate(() => document.getElementById('coach-card').classList.contains('hidden'));
const tooltipFocusRestored = await page.evaluate(() => document.activeElement?.id === 'pin-tip');

// Tooltips Off toggle hides pins & coach card
await page.click('#btn-tooltips');
await wait(20);
const tooltipsToggledOff = await page.evaluate(() =>
  document.getElementById('btn-tooltips').getAttribute('aria-pressed') === 'false' &&
  document.getElementById('pin-tip').classList.contains('hidden')
);
await page.click('#btn-tooltips');
await wait(20);

// Reduced motion toggle updates dataset.motion and aria-pressed
await page.click('#h-motion');
await wait(20);
const motionToggledReduced = await page.evaluate(() =>
  document.documentElement.dataset.motion === 'reduced' &&
  document.getElementById('h-motion').getAttribute('aria-pressed') === 'true'
);
await page.click('#h-motion');
await wait(15);

// Sidebar tablist arrow-key navigation (guide -> ask -> edit)
await page.focus('#tab-guide');
await page.keyboard.press('ArrowRight');
await wait(20);
const tabArrowMovedToAsk = await page.evaluate(() =>
  document.getElementById('tab-ask').getAttribute('aria-selected') === 'true' &&
  document.activeElement?.id === 'tab-ask'
);

// Sidebar collapse button + re-open toggle
await page.click('#btn-collapse-sidebar');
await wait(20);
const sidebarCollapsed = await page.evaluate(() =>
  document.getElementById('ai-sidebar').classList.contains('collapsed') &&
  document.getElementById('btn-toggle-sidebar').getAttribute('aria-pressed') === 'false'
);
await page.click('#btn-toggle-sidebar');
await wait(20);

// Base-drift disables Apply until Refresh
await page.selectOption('#h-state', 'base-drift');
await wait(25);
const driftBlocksApply = await page.evaluate(() => document.getElementById('btn-apply-edit')?.disabled === true);
await page.click('#btn-refresh-drift');
await wait(25);
const driftRefreshEnablesApply = await page.evaluate(() => document.getElementById('btn-apply-edit')?.disabled === false);

// No-key hides tooltips and shows AI-01 card
await page.selectOption('#h-state', 'no-key');
await wait(25);
const noKeyHonest = await page.evaluate(() =>
  !document.getElementById('panel-nokey').classList.contains('hidden') &&
  document.getElementById('pin-tip').classList.contains('hidden')
);

await browser.close();

const maxOverflow = Math.max(...viewportChecks.map(v => Math.max(v.docOverflow, v.shellOverflow)));
const totalContrastFails = stateMatrix.reduce((acc, r) => acc + r.contrastFails, 0);
const allExamplesPass = Object.values(exampleResults).every(r =>
  r.opCount > 0 && r.diffMatched && r.planformMorphPresent && r.sectionMorphPresent &&
  (r.holdPolicyChangedSvg === null || r.holdPolicyChangedSvg === true) &&
  r.applyIncrementedRev && r.undoRestoredExactBaseline
);

const allPassed =
  pageErrors.length === 0 &&
  consoleErrors.length === 0 &&
  externalRequests.length === 0 &&
  totalContrastFails === 0 &&
  lab01Hits.length === 0 &&
  maxOverflow === 0 &&
  allExamplesPass &&
  htmlEscapingSafe &&
  freeTextTopRounder &&
  refusedShown &&
  repairRecovered &&
  modalOpen &&
  modalFocusTrapped &&
  modalClosedByEscape &&
  tooltipVisible &&
  tooltipClosedByEscape &&
  tooltipFocusRestored &&
  tooltipsToggledOff &&
  motionToggledReduced &&
  tabArrowMovedToAsk &&
  sidebarCollapsed &&
  driftBlocksApply &&
  driftRefreshEnablesApply &&
  noKeyHonest;

const proof = {
  artifact: 'docs/mockups/guided-ai-assistant.html',
  oracle: 'tools/check-mockup-guided-ai.mjs',
  artifactSizeBytes: htmlStat.size,
  passed: allPassed,
  externalNetworkRequests: externalRequests.length,
  pageErrors: pageErrors.length,
  consoleErrors: consoleErrors.length,
  lab01ForbiddenHits: lab01Hits.length,
  statesTested: STATES.length,
  themesTested: THEMES.length,
  stateThemeCombinations: stateMatrix.length,
  totalContrastFailures: totalContrastFails,
  themeContrast,
  viewportsTested: VIEWPORTS.map(v => v.key),
  maxHorizontalOverflowPx: maxOverflow,
  viewportChecks,
  exampleResults,
  interactiveChecks: {
    htmlEscapingSafe,
    freeTextTopRounder,
    refusedShown,
    repairRecovered,
    modalOpen,
    modalFocusTrapped,
    modalClosedByEscape,
    tooltipVisible,
    tooltipClosedByEscape,
    tooltipFocusRestored,
    tooltipsToggledOff,
    motionToggledReduced,
    tabArrowMovedToAsk,
    sidebarCollapsed,
    driftBlocksApply,
    driftRefreshEnablesApply,
    noKeyHonest
  }
};

const proofPath = path.join(repo, 'docs', 'proof', 'guided-ai-assistant-browser-check.json');
await fs.writeFile(proofPath, JSON.stringify(proof, null, 2) + '\n', 'utf8');
console.log(JSON.stringify(proof, null, 2));
if (!allPassed) {
  process.exit(1);
}
