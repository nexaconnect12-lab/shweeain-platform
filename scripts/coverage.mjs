// Merges the Cobertura files of a test run and checks line coverage (NFR-MNT-01: at least 80 % in every Domain and
// Search project). Usage: node scripts/coverage.mjs <results folder> [--min 80] [--lines <project>]
// A line counts as covered when any test project ran it. Migrations and generated code do not count.
import { appendFileSync, readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';

const [folder, ...rest] = process.argv.slice(2);
const option = (name) => (rest.includes(name) ? rest[rest.indexOf(name) + 1] : undefined);
const min = Number(option('--min') ?? 80);
if (!folder || Number.isNaN(min)) {
  console.error('Usage: node scripts/coverage.mjs <results folder> [--min 80] [--lines <project>]');
  process.exit(2);
}

const reports = readdirSync(folder, { recursive: true }).filter((f) => f.endsWith('coverage.cobertura.xml'));
if (reports.length === 0) {
  console.error(`No coverage.cobertura.xml below ${folder}.`);
  process.exit(2);
}

const projects = new Map(); // project -> "file:line" -> covered
for (const report of reports) {
  const xml = readFileSync(join(folder, report), 'utf8');
  const sources = [...xml.matchAll(/<source>([^<]*)<\/source>/g)].map(([, source]) => source.replaceAll('\\', '/'));
  for (const [, name, body] of xml.matchAll(/<package name="([^"]+)"[^>]*>([\s\S]*?)<\/package>/g)) {
    const lines = projects.get(name) ?? projects.set(name, new Map()).get(name);
    for (const [, file, code] of body.matchAll(/<class [^>]*filename="([^"]+)"[^>]*>([\s\S]*?)<\/class>/g)) {
      // File names are relative to a source folder that differs between reports: compare them from the project folder on.
      const relative = file.replaceAll('\\', '/');
      const path = relative.includes(`${name}/`) ? relative : `${sources.find((source) => source.includes(`${name}/`)) ?? `${name}/`}${relative}`;
      if (/\/(Migrations|obj)\/|\.g\.cs$/.test(path)) continue;
      const short = path.slice(path.lastIndexOf(`${name}/`) + name.length + 1);
      for (const [, line, hits] of code.matchAll(/<line number="(\d+)" hits="(\d+)"/g)) {
        const key = `${short}:${line}`;
        lines.set(key, (lines.get(key) ?? false) || hits !== '0');
      }
    }
  }
}

const required = (name) => /\.Domain$|^ShweEain\.Search\.(Contracts|Domain|Application|Infrastructure|Api|Indexer)$/.test(name);
const rows = [...projects]
  .filter(([, lines]) => lines.size > 0)
  .map(([name, lines]) => {
    const covered = [...lines.values()].filter(Boolean).length;
    return { name, covered, total: lines.size, percent: (100 * covered) / lines.size, required: required(name) };
  })
  .sort((a, b) => Number(b.required) - Number(a.required) || a.percent - b.percent);

const table = ['| Project | Lines | Covered | Required |', '|---|---|---|---|',
  ...rows.map((r) => `| ${r.name} | ${r.total} | ${r.percent.toFixed(1)} % | ${r.required ? `${min} %` : ''} |`)].join('\n');
console.log(table);
if (process.env.GITHUB_STEP_SUMMARY) appendFileSync(process.env.GITHUB_STEP_SUMMARY, `## Line coverage\n\n${table}\n`);

const detail = option('--lines');
if (detail) {
  const missing = new Map();
  for (const [key, hit] of projects.get(detail) ?? []) {
    if (hit) continue;
    const at = key.lastIndexOf(':');
    const file = key.slice(0, at);
    missing.set(file, [...(missing.get(file) ?? []), Number(key.slice(at + 1))]);
  }
  for (const [file, lines] of missing) console.log(`${file}: ${lines.sort((a, b) => a - b).join(' ')}`);
}

const low = rows.filter((r) => r.required && r.percent < min);
for (const r of low) console.error(`${r.name}: ${r.percent.toFixed(1)} % is below ${min} %.`);
process.exit(low.length > 0 ? 1 : 0);
