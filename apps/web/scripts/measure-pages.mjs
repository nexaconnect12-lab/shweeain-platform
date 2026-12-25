// Loads pages of a running website as a mid-range phone on a slow mobile connection (1.6 Mbit/s, 150 ms, CPU 4x slower)
// and prints the Core Web Vitals that can be measured without a user (LCP, CLS) and what was downloaded.
//   node scripts/measure-pages.mjs http://localhost:3002 /my /my/search ...
// Median of three loads with an empty cache, then one load with a filled cache. Local evidence, not field data.
import { chromium } from '@playwright/test';

const [base, ...paths] = process.argv.slice(2);
if (!base || paths.length === 0) {
  console.error('Usage: node scripts/measure-pages.mjs <base URL> <path> [path …]');
  process.exit(2);
}

const browser = await chromium.launch();
const kb = (bytes) => Math.round(bytes / 1024);

async function load(page, url) {
  const session = await page.context().newCDPSession(page);
  await session.send('Network.enable');
  await session.send('Network.emulateNetworkConditions', { offline: false, latency: 150, downloadThroughput: 1_600_000 / 8, uploadThroughput: 750_000 / 8 });
  await session.send('Emulation.setCPUThrottlingRate', { rate: 4 });
  const types = new Map();
  const bytes = {};
  session.on('Network.responseReceived', (e) => types.set(e.requestId, e.type));
  session.on('Network.loadingFinished', (e) => {
    const type = types.get(e.requestId) ?? 'Other';
    bytes[type] = (bytes[type] ?? 0) + e.encodedDataLength;
  });
  await page.goto(url, { waitUntil: 'networkidle' });
  const vitals = await page.evaluate(
    () =>
      new Promise((resolve) => {
        const result = { lcp: 0, cls: 0, fcp: performance.getEntriesByName('first-contentful-paint')[0]?.startTime ?? 0 };
        new PerformanceObserver((list) => list.getEntries().forEach((e) => (result.lcp = e.startTime))).observe({ type: 'largest-contentful-paint', buffered: true });
        new PerformanceObserver((list) => list.getEntries().forEach((e) => (result.cls += e.hadRecentInput ? 0 : e.value))).observe({ type: 'layout-shift', buffered: true });
        result.font = Math.max(0, ...performance.getEntriesByType('resource').filter((r) => /\.(woff2?|ttf)/.test(r.name)).map((r) => r.responseEnd));
        setTimeout(() => resolve(result), 300);
      }),
  );
  await session.detach();
  return { ...vitals, bytes, total: Object.values(bytes).reduce((a, b) => a + b, 0) };
}

const line = (label, r) =>
  console.log(
    `${label.padEnd(12)} FCP ${(r.fcp / 1000).toFixed(1)} s  LCP ${(r.lcp / 1000).toFixed(1)} s  CLS ${r.cls.toFixed(3)}  font ready ${(r.font / 1000).toFixed(1)} s  ${kb(r.total)} KB (${Object.entries(r.bytes)
      .map(([t, b]) => `${t} ${kb(b)}`)
      .join(', ')})`,
  );

for (const path of paths) {
  console.log(path);
  const visits = await Promise.all(
    [0, 1, 2].map(async () => {
      const context = await browser.newContext({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2 });
      return { context, result: await load(await context.newPage(), base + path) };
    }),
  );
  const middle = visits.toSorted((a, b) => a.result.lcp - b.result.lcp)[1];
  line('  first', middle.result);
  line('  again', await load(await middle.context.newPage(), base + path));
  await Promise.all(visits.map((v) => v.context.close()));
}
await browser.close();
