// A gentle, read-only look at the speed of a running site from outside (K-184). One request at a time, a pause after
// each, so it stays far below the visitor limits and loads nothing. It opens no ad (that would count as a view); the
// searches do count in the staff's search statistics.
//   node tests/performance/live-check.mjs https://toheain.com https://api.toheain.com [rounds, default 15]
// "server" is the time to the first byte minus one round trip of the network (the median time to connect).
import https from 'node:https';
import { performance } from 'node:perf_hooks';

const [web, api, roundsText = '15'] = process.argv.slice(2);
const rounds = Number(roundsText);
if (!web || !api || !Number.isInteger(rounds) || rounds < 1 || rounds > 30) {
  console.error('Usage: node tests/performance/live-check.mjs <website> <API> [rounds 1-30]');
  process.exit(2);
}

const agent = new https.Agent({ keepAlive: true, maxSockets: 1 });
const connects = [];
const pause = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

function request(base, path, body) {
  return new Promise((resolve, reject) => {
    const start = performance.now();
    const req = https.request(new URL(path, base), {
      agent,
      method: body ? 'POST' : 'GET',
      headers: { 'user-agent': 'speed-check', 'accept-encoding': 'gzip, br', ...(body && { 'content-type': 'application/json' }) },
      timeout: 20_000,
    });
    req.on('socket', (socket) => {
      if (socket.connecting) {
        const from = performance.now();
        socket.once('connect', () => connects.push(performance.now() - from));
      }
    });
    req.on('timeout', () => req.destroy(new Error(`no answer in 20 s: ${path}`)));
    req.on('error', reject);
    req.on('response', (res) => {
      const first = performance.now() - start;
      const chunks = [];
      res.on('data', (c) => chunks.push(c));
      res.on('end', () => resolve({ status: res.statusCode, reused: req.reusedSocket, first, all: performance.now() - start, bytes: chunks.reduce((n, c) => n + c.length, 0), chunks }));
      res.on('error', reject);
    });
    req.end(body ? JSON.stringify(body) : undefined);
  });
}

const base = { filterVersion: 1, country: 'SG' };
const stations = { stations: [16], maxDistanceM: 1000 };
const list = '/search/v1/listings';
const targets = [
  ['Website: home', web, '/en', null, 200],
  ['Website: search page', web, '/en/search', null, 200],
  ['Website: MRT list', web, '/en/mrt', null, 200],
  ['Search: newest', api, list, { ...base, sort: 'latest' }, 200],
  ['Search: near a station', api, list, { ...base, location: stations, sort: 'best_match' }, 200],
  ['Search: count', api, `${list}/count`, { ...base, location: stations }, 200],
  ['Station suggestions', api, '/search/v1/transit/stations?q=bish&country=SG', null, 200],
  ['Ad that does not exist', api, '/listings/v1/listings/00000000-0000-7000-8000-000000000000', null, 404],
];

const page = await (await fetch(`${web}/en/search`)).text();
const photo = /\/photos\/[0-9a-f-]{36}\/[a-z]+/.exec(page)?.[0];
if (photo) {
  targets.push(['Website: photo', web, photo, null, 200]);
}

const seen = new Map(targets.map(([name]) => [name, []]));
const problems = [];
for (let round = 0; round < rounds; round++) {
  for (const [name, host, path, body, expected] of targets) {
    try {
      const answer = await request(host, path, body);
      if (answer.status !== expected) {
        problems.push(`${name}: status ${answer.status}`);
      } else {
        seen.get(name).push(answer);
      }
    } catch (error) {
      problems.push(`${name}: ${error.message}`);
    }

    await pause(200);
  }
}

agent.destroy();
const at = (numbers, share) => numbers.toSorted((a, b) => a - b)[Math.min(numbers.length - 1, Math.ceil(numbers.length * share) - 1)];
const trip = connects.length > 0 ? at(connects, 0.5) : 0;
console.log(`${new Date().toISOString()}  ${rounds} rounds, network round trip ${trip.toFixed(0)} ms`);
console.log('what'.padEnd(26), 'server median', ' slowest', ' whole answer median', '   KB');
for (const [name, answers] of seen) {
  const warm = answers.filter((a) => a.reused);
  if (warm.length === 0) {
    console.log(name.padEnd(26), 'no answers on an open connection');
    continue;
  }

  const server = warm.map((a) => Math.max(0, a.first - trip));
  console.log(
    name.padEnd(26),
    `${at(server, 0.5).toFixed(0)} ms`.padStart(13),
    `${Math.max(...server).toFixed(0)} ms`.padStart(8),
    `${at(warm.map((a) => a.all), 0.5).toFixed(0)} ms`.padStart(20),
    (at(warm.map((a) => a.bytes), 0.5) / 1024).toFixed(1).padStart(6),
  );
}

console.log(problems.length === 0 ? 'No failed requests.' : `Problems:\n${problems.join('\n')}`);
process.exitCode = problems.length === 0 ? 0 : 1;
