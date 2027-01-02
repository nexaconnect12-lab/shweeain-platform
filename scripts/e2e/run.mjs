// The real app on an Android emulator against the real services, on this computer (K-185).
//
//   node scripts/e2e/run.mjs          starts everything, runs the test, removes everything
//   node scripts/e2e/run.mjs up       starts and keeps the services (to work on the test)
//   node scripts/e2e/run.mjs test     runs the test against them
//   node scripts/e2e/run.mjs down     removes them
//
// Everything is its own: containers and volumes "shweeain-e2e", ports 58xxx, made-up members with random passwords and
// the app ID com.toheain.app.e2e. The local stack, its .env, the user secrets and an installed TohEain app are not used.
// Needs Docker, the .NET SDK, Flutter on the PATH and a running emulator (never a phone). OneMap, AI and push are off.
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const work = path.join(os.tmpdir(), 'shweeain-e2e');
const stateFile = path.join(work, 'state.json');
const windows = process.platform === 'win32';
const project = 'shweeain-e2e';
const appId = 'com.toheain.app.e2e';
const ports = { postgres: 58432, redis: 58379, rabbit: 58672, rabbitUi: 58673, keycloak: 58180, mail: 58125, storage: 58900, core: 58101, search: 58102, indexer: 58103, gateway: 58110 };
const compose = path.join(root, 'infrastructure/docker/docker-compose.yml');
const secret = () => randomBytes(18).toString('hex');
const say = (text) => console.log(`[e2e] ${text}`);
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

function run(command, args, options = {}) {
  const result = spawnSync(command, args, { cwd: root, encoding: 'utf8', maxBuffer: 1 << 28, ...options });
  if (result.error) throw result.error;
  if (result.status !== 0) throw new Error(`${command} ${args.slice(0, 3).join(' ')} failed (${result.status}):\n${`${result.stdout ?? ''}${result.stderr ?? ''}`.slice(-3000)}`);
  return result.stdout ?? '';
}

async function until(what, check, seconds = 120) {
  const end = Date.now() + seconds * 1000;
  for (;;) {
    try { if (await check()) return; } catch { /* not there yet */ }
    if (Date.now() > end) throw new Error(`${what} did not get ready in ${seconds} seconds. Logs: ${work}`);
    await sleep(500);
  }
}

const dockerCompose = (...args) => run('docker', ['compose', '--project-name', project, '--env-file', path.join(work, 'compose.txt'), '--file', compose, '--profile', 'storage', ...args]);

function serviceEnvironment(s) {
  const env = {
    ...process.env,
    // No user secrets of the developer: they are looked up under this folder.
    APPDATA: path.join(work, 'profile'), HOME: windows ? process.env.HOME : path.join(work, 'profile'),
    ASPNETCORE_ENVIRONMENT: 'Development', DOTNET_ENVIRONMENT: 'Development',
    Postgres__Host: 'localhost', Postgres__Port: `${ports.postgres}`,
    RabbitMq__Host: 'localhost', RabbitMq__Port: `${ports.rabbit}`,
    Redis__Host: 'localhost', Redis__Port: `${ports.redis}`, Redis__Password: s.redis,
    Auth__Authority: `http://localhost:${ports.keycloak}/realms/shweeain`,
    KeycloakAdmin__BaseUrl: `http://localhost:${ports.keycloak}`, KeycloakAdmin__ClientSecret: s.accountAdmin,
    Export__SearchApiBaseUrl: `http://localhost:${ports.search}`,
    Media__S3__ServiceUrl: `http://localhost:${ports.storage}`, Media__S3__AccessKey: 'shweeain', Media__S3__SecretKey: s.storage,
    DataProtection__KeysPath: path.join(work, 'keys'),
    ReverseProxy__Clusters__core__Destinations__primary__Address: `http://localhost:${ports.core}/`,
    ReverseProxy__Clusters__search__Destinations__primary__Address: `http://localhost:${ports.search}/`,
    Ai__Enabled: 'false', Push__Enabled: 'false',
    // A first ad would wait for a moderator. The review itself is covered by JourneyTests (.NET).
    Listing__ReviewFirstListing: 'false',
  };
  return env;
}

const dll = (folder, name) => path.join(root, folder, 'bin/Release/net10.0', `${name}.dll`);

function tools(s, ...args) {
  return run('dotnet', [dll('src/Services/Core/ShweEain.Core.Tools', 'ShweEain.Core.Tools'), ...args], { env: { ...serviceEnvironment(s), Postgres__Password: s.migrator } });
}

function start(s, name, folder, assembly, extra) {
  const log = fs.openSync(path.join(work, `${name}.log`), 'w');
  const file = dll(folder, assembly);
  const child = spawn('dotnet', [file], {
    cwd: path.dirname(file), detached: true, windowsHide: true, stdio: ['ignore', log, log],
    env: { ...serviceEnvironment(s), ASPNETCORE_URLS: `http://localhost:${ports[name]}`, ...extra },
  });
  child.unref();
  s.pids[name] = child.pid;
  fs.writeFileSync(stateFile, JSON.stringify(s));
}

const ready = (name) => until(name, async () => (await fetch(`http://localhost:${ports[name]}/health/ready`)).ok);

/** Two new members for this run; returns their names and passwords. */
async function createMembers(s) {
  const members = {};
  const base = `http://localhost:${ports.keycloak}`;
  const token = await (await fetch(`${base}/realms/master/protocol/openid-connect/token`, {
    method: 'POST', body: new URLSearchParams({ grant_type: 'password', client_id: 'admin-cli', username: 'e2e-admin', password: s.keycloakAdmin }),
  })).json();
  for (const member of ['advertiser', 'tenant']) {
    const email = `${member}-${randomBytes(4).toString('hex')}@example.test`;
    const password = secret();
    const response = await fetch(`${base}/admin/realms/shweeain/users`, {
      method: 'POST', headers: { authorization: `Bearer ${token.access_token}`, 'content-type': 'application/json' },
      body: JSON.stringify({ username: email, email, firstName: 'Synthetic', lastName: member, enabled: true, emailVerified: true, credentials: [{ type: 'password', value: password, temporary: false }] }),
    });
    if (response.status !== 201) throw new Error(`The member ${member} was not created (${response.status}).`);
    members[`E2E_${member.toUpperCase()}_NAME`] = email;
    members[`E2E_${member.toUpperCase()}_PASSWORD`] = password;
  }
  return members;
}

async function up() {
  if (fs.existsSync(stateFile)) throw new Error('The test services exist already. Remove them first: node scripts/e2e/run.mjs down');
  fs.mkdirSync(path.join(work, 'profile'), { recursive: true });
  const s = { pids: {} };
  for (const name of ['migrator', 'core', 'search', 'searchApi', 'redis', 'rabbitCore', 'rabbitIndexer', 'accountAdmin', 'storage', 'keycloakAdmin']) s[name] = secret();
  fs.writeFileSync(stateFile, JSON.stringify(s), { mode: 0o600 });
  fs.writeFileSync(path.join(work, 'compose.txt'), Object.entries({
    POSTGRES_ADMIN_USER: 'shweeain_admin', POSTGRES_ADMIN_PASSWORD: secret(), POSTGRES_MIGRATOR_PASSWORD: s.migrator, POSTGRES_CORE_PASSWORD: s.core,
    POSTGRES_SEARCH_PASSWORD: s.search, POSTGRES_SEARCH_API_PASSWORD: s.searchApi, KEYCLOAK_DB_PASSWORD: secret(), REDIS_PASSWORD: s.redis,
    RABBITMQ_USER: 'e2e', RABBITMQ_PASSWORD: secret(), RABBITMQ_CORE_PASSWORD: s.rabbitCore, RABBITMQ_SEARCH_INDEXER_PASSWORD: s.rabbitIndexer,
    KEYCLOAK_ADMIN_USER: 'e2e-admin', KEYCLOAK_ADMIN_PASSWORD: s.keycloakAdmin, KEYCLOAK_ACCOUNT_ADMIN_CLIENT_SECRET: s.accountAdmin,
    KEYCLOAK_ADMIN_PORTAL_CLIENT_SECRET: secret(), MINIO_ROOT_USER: 'shweeain', MINIO_ROOT_PASSWORD: s.storage,
    POSTGRES_PORT: ports.postgres, REDIS_PORT: ports.redis, RABBITMQ_PORT: ports.rabbit, RABBITMQ_MANAGEMENT_PORT: ports.rabbitUi,
    KEYCLOAK_PORT: ports.keycloak, MAILPIT_UI_PORT: ports.mail, MINIO_PORT: ports.storage,
  }).map(([key, value]) => `${key}=${value}\n`).join(''), { mode: 0o600 });

  say('Building the services and starting the containers');
  const build = new Promise((resolve, reject) => {
    const child = spawn('dotnet', ['build', path.join(root, 'src/ShweEain.slnx'), '-c', 'Release', '-v', 'quiet', '--nologo'], { stdio: ['ignore', 'pipe', 'pipe'] });
    let output = '';
    for (const stream of [child.stdout, child.stderr]) stream.on('data', (data) => { output += data; });
    child.on('error', reject).on('close', (code) => (code === 0 ? resolve() : reject(new Error(`The build failed:\n${output.slice(-3000)}`))));
  });
  build.catch(() => {});
  dockerCompose('up', '--detach', '--wait', '--wait-timeout', '240', 'postgres', 'redis', 'rabbitmq', 'mailpit', 'keycloak', 'storage');
  await build;

  say('Preparing the test database');
  tools(s, 'migrate');
  tools(s, 'import-location', path.join(root, 'data/seed/location/synthetic-location-v2.json'));
  tools(s, 'import-reference', path.join(root, 'data/seed/reference/reference-v3.json'));
  tools(s, 'seed-listings');

  // The indexer first: its queue must exist before Core.Api publishes.
  start(s, 'indexer', 'src/Services/Search/ShweEain.Search.Indexer', 'ShweEain.Search.Indexer', { Postgres__Password: s.search, RabbitMq__Password: s.rabbitIndexer });
  await ready('indexer');
  start(s, 'search', 'src/Services/Search/ShweEain.Search.Api', 'ShweEain.Search.Api', { Postgres__Password: s.searchApi });
  start(s, 'core', 'src/Services/Core/ShweEain.Core.Api', 'ShweEain.Core.Api', { Postgres__Password: s.core, RabbitMq__Password: s.rabbitCore });
  start(s, 'gateway', 'src/Gateway/ShweEain.Gateway', 'ShweEain.Gateway', {});
  await Promise.all(['search', 'core', 'gateway'].map(ready));
  await until('The five made-up rooms in the search', async () => {
    const response = await fetch(`http://localhost:${ports.gateway}/search/v1/listings`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: '{"country":"SG"}' });
    return (await response.json()).items?.length === 5;
  });
  say('The services are ready');
}

function adb(...args) {
  const sdk = process.env.ANDROID_HOME ?? process.env.ANDROID_SDK_ROOT;
  return execFileSync(sdk ? path.join(sdk, 'platform-tools', windows ? 'adb.exe' : 'adb') : 'adb', args, { encoding: 'utf8' });
}

function emulator() {
  const found = adb('devices').split('\n').map((line) => line.trim().split(/\s+/)).filter(([id, state]) => id?.startsWith('emulator-') && state === 'device').map(([id]) => id);
  if (found.length === 0) throw new Error('No emulator is running. Start one: flutter emulators --launch Pixel_10a');
  // Another project's emulator may run beside ours: E2E_DEVICE chooses.
  const wanted = process.env.E2E_DEVICE;
  if (wanted && !found.includes(wanted)) throw new Error(`${wanted} is not running. Running: ${found.join(', ')}`);
  if (!wanted && found.length > 1) throw new Error(`Several emulators run (${found.join(', ')}). Choose one: E2E_DEVICE=${found[0]}`);
  return wanted ?? found[0];
}

async function test(device) {
  await until(`Android on ${device}`, () => adb('-s', device, 'shell', 'getprop', 'sys.boot_completed').trim() === '1' && adb('-s', device, 'shell', 'pm', 'list', 'packages', 'android').includes('package:android'), 180);
  const s = JSON.parse(fs.readFileSync(stateFile, 'utf8'));
  const forwarded = [ports.gateway, ports.keycloak];
  for (const port of forwarded) adb('-s', device, 'reverse', `tcp:${port}`, `tcp:${port}`);
  const defines = path.join(work, 'defines.json');   // a file, so that no password is on a command line
  fs.writeFileSync(defines, JSON.stringify({
    SHWEEAIN_API_BASE_URL: `http://localhost:${ports.gateway}`, SHWEEAIN_AUTH_ISSUER: `http://localhost:${ports.keycloak}/realms/shweeain`,
    ...await createMembers(s),
  }), { mode: 0o600 });
  const mobile = path.join(root, 'apps/mobile');
  const flutter = (...args) => {
    // One command line without spaces in the arguments: Windows starts flutter.bat through a shell.
    const result = windows ? spawnSync(['flutter', ...args.map((a) => `"${a}"`)].join(' '), { cwd: mobile, stdio: 'inherit', shell: true }) : spawnSync('flutter', args, { cwd: mobile, stdio: 'inherit' });
    if (result.error) throw result.error;
    return result.status === 0;
  };
  try {
    say('Building the app');
    const ndk = process.env.E2E_NDK_VERSION ? [`--android-project-arg=shweeainNdkVersion=${process.env.E2E_NDK_VERSION}`] : [];
    if (!flutter('build', 'apk', '--debug', '--no-pub', '--target=integration_test/app_test.dart', '--target-platform=android-x64', `--dart-define-from-file=${defines}`,
      `--android-project-arg=shweeainApplicationId=${appId}`, `--android-project-arg=shweeainAuthScheme=${appId}`, '--android-project-arg=shweeainFirebaseFile=none.json', ...ndk)) throw new Error('The app was not built.');
    // Flutter removes an installed app with the same ID and another signature, with its data: only ever our own ID.
    const output = path.join(mobile, 'build/app/outputs/apk/debug');
    const built = JSON.parse(fs.readFileSync(path.join(output, 'output-metadata.json'), 'utf8'));
    if (built.applicationId !== appId) throw new Error(`The app was built as ${built.applicationId}, not ${appId}. Nothing was installed.`);
    const apk = path.join(work, 'app-e2e.apk');
    fs.copyFileSync(path.join(output, built.elements[0].outputFile), apk);
    // Flutter also reports success when the app is closed from outside before the test ran: only this file counts.
    const proof = path.join(work, 'finished.txt');
    fs.rmSync(proof, { force: true });
    process.env.E2E_FINISHED_FILE = proof;
    say(`Running the test on ${device}`);
    if (!flutter('drive', '--no-pub', '--driver=test_driver/integration_test.dart', `--use-application-binary=${apk}`, '-d', device)) throw new Error(`The app test failed. Logs of the services: ${work}`);
    if (!fs.existsSync(proof)) throw new Error('The app test did not reach its end: the app was closed or never answered.');
    say('The app test passed');
  } finally {
    flutter('gen-l10n');   // a build writes the generated texts without formatting them; CI compares them formatted
    for (const port of forwarded) { try { adb('-s', device, 'reverse', '--remove', `tcp:${port}`); } catch { /* already gone */ } }
    if (adb('-s', device, 'shell', 'pm', 'list', 'packages', appId).includes(`package:${appId}`)) adb('-s', device, 'uninstall', appId);
  }
}

function down({ keepLogs = false } = {}) {
  if (!fs.existsSync(stateFile)) { say('Nothing to remove'); return; }
  const s = JSON.parse(fs.readFileSync(stateFile, 'utf8'));
  for (const pid of Object.values(s.pids)) {
    // After a restart of the computer the number can belong to another program.
    const ours = !windows || execFileSync('tasklist', ['/FI', `PID eq ${pid}`, '/NH'], { encoding: 'utf8' }).includes('dotnet.exe');
    try { if (ours) process.kill(pid); } catch { /* already ended */ }
  }
  if (fs.existsSync(path.join(work, 'compose.txt'))) dockerCompose('down', '--volumes', '--remove-orphans');
  for (const name of ['state.json', 'compose.txt', 'defines.json']) fs.rmSync(path.join(work, name), { force: true });
  if (!keepLogs) fs.rmSync(work, { recursive: true, force: true, maxRetries: 10, retryDelay: 300 });
  say('The test services are removed');
}

const command = process.argv[2] ?? 'all';
let failed = false;
try {
  if (command === 'up') await up();
  else if (command === 'test') await test(emulator());
  else if (command === 'down') down();
  else if (command === 'all') {
    const device = emulator();   // before the slow part
    if (fs.existsSync(stateFile)) throw new Error('The test services exist already. Use "test", or remove them with "down".');
    try { await up(); await test(device); } catch (error) { failed = true; throw error; } finally { down({ keepLogs: failed }); }
  } else throw new Error('Usage: node scripts/e2e/run.mjs [up | test | down]');
} catch (error) {
  console.error(`[e2e] ${error.message}`);
  process.exitCode = 1;
}
