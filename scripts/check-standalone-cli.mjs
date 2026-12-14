// Node 22+. Only run against your own trusted, self-contained publish directory.
import { spawnSync } from 'node:child_process';
import { accessSync, constants, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const [path, ...extra] = process.argv.slice(2);
if (!path || extra.length || basename(path) !== 'droidlink') {
  console.error('Usage: node scripts/check-standalone-cli.mjs path/to/droidlink');
  process.exit(2);
}
const cli = resolve(path);
const dir = dirname(cli);
const scripts = dirname(fileURLToPath(import.meta.url));
const community = join(scripts, '..', 'community');
const rid = `${process.platform === 'darwin' ? 'osx' : process.platform}-${process.arch}`;
const json = file => JSON.parse(readFileSync(file, 'utf8'));

function check(ok, message) {
  if (!ok) throw new Error(message);
}

// A framework-dependent apphost can start on an SDK machine even with an empty PATH.
// Check the actual publish layout before running it, not just its exit status.
function standalone() {
  check(['linux-x64', 'osx-arm64', 'osx-x64'].includes(rid), 'Use Linux x64 or macOS with a matching Node architecture.');
  const { runtimeOptions } = json(join(dir, 'droidlink.runtimeconfig.json'));
  const { runtimeTarget, libraries } = json(join(dir, 'droidlink.deps.json'));
  const runtime = runtimeOptions.includedFrameworks?.find(f => f.name === 'Microsoft.NETCore.App');
  check(runtime?.version?.startsWith('10.') && !runtimeOptions.framework && !runtimeOptions.frameworks,
    'Expected a self-contained .NET 10 publish, not a framework-dependent apphost.');
  check(runtimeTarget.name === `.NETCoreApp,Version=v10.0/${rid}` &&
    libraries[`runtimepack.Microsoft.NETCore.App.Runtime.${rid}/${runtime.version}`],
    `Expected a matching self-contained ${rid} publish. Cross-building is not a native test.`);
  const ext = process.platform === 'darwin' ? 'dylib' : 'so';
  for (const lib of ['libhostfxr', 'libhostpolicy', 'libcoreclr']) accessSync(join(dir, `${lib}.${ext}`), constants.R_OK);
  accessSync(cli, constants.X_OK);
  const version = Object.keys(libraries).find(key => key.startsWith('droidlink/'))?.split('/')[1];
  check(version, 'Missing CLI version in the dependency manifest.');
  return version;
}

function verify() {
  const version = standalone();
  const scratch = mkdtempSync(join(tmpdir(), 'droidlink standalone '));
  const env = { HOME: scratch, TMPDIR: scratch, PATH: '', DOTNET_ROOT: scratch,
    ANDROID_HOME: scratch, ANDROID_SDK_ROOT: scratch, DOTNET_EnableDiagnostics: '0' };
  function run(label, command, args, expected = 0) {
    const { error, status, signal, stdout, stderr } = spawnSync(command, args, {
      cwd: scratch, env, timeout: 60000, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe']
    });
    check(!error && status === expected, `${label}: expected exit ${expected}, got ${error?.code ?? signal ?? status}.`);
    check(expected === 0 ? stderr === '' : stdout === '' && stderr.trim(), `${label}: unexpected output stream.`);
    return stdout;
  }
  try {
    check(/^DROIDLINK/.test(run('help', cli, ['--help'])), 'CLI help was missing.');
    const examples = readdirSync(community).filter(file => file.endsWith('.json')).sort();
    check(examples.length, 'No community examples found.');
    for (const file of examples) {
      const flow = JSON.parse(run('validate', cli, ['validate', join(community, file)]));
      check(flow.version === 1 && flow.steps?.length, 'Expected a validated workflow.');
    }
    const invalid = join(scratch, 'unsupported version.json');
    writeFileSync(invalid, JSON.stringify({
      version: 2, name: 'Invalid', app: 'org.droidlink.demo', steps: [{ op: 'open' }]
    }));
    run('unsupported workflow', cli, ['validate', invalid], 2);
    console.log(`PASS  ${rid}: CLI ${version}, help, ${examples.length} examples and unsupported-version rejection`);
    for (const [file, ...args] of [['stdio-check.mjs', version], ['compare-check.mjs'], ['report-acceptance.mjs']]) {
      const result = run(file, process.execPath, [join(scripts, file), cli, ...args]);
      check(result.startsWith('PASS'), `${file}: missing completion marker.`);
      process.stdout.write(result);
    }
  } finally {
    rmSync(scratch, { recursive: true, force: true });
  }
}

try {
  verify();
} catch (error) {
  console.error('FAIL standalone CLI:', error.message);
  process.exitCode = 1;
}
