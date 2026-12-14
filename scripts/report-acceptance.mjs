// Node 22+. Exercise the built CLI, never a device, broker or model.
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, rmdirSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual } from 'node:util';

const [exe, ...args] = process.argv.slice(2);
if (!exe || !(args.length === 0 || (args.length === 3 && args[0] === '--reports'))) {
  console.error('Usage: node scripts/report-acceptance.mjs CLI [--reports BASELINE.json CANDIDATE.json]');
  process.exit(2);
}
const cli = resolve(exe);
const env = Object.fromEntries(Object.entries(process.env)
  .filter(([key]) => /^(systemroot|windir|dotnet_root.*|tmp|tmpdir|temp|home|userprofile)$/i.test(key)));
env.PATH = '';
const registration = fileURLToPath(new URL('../community/registration.json', import.meta.url));
const app = 'org.droidlink.demo';
const name = 'Offline registration';
const steps = [
  { op: 'open' },
  { op: 'tap', target: 'label:reset' },
  { op: 'tap', target: 'label:register' },
  { op: 'assert', target: 'text:Use 3 to 24 letters or digits', retries: 1 },
  { op: 'tap', target: 'label:alias' },
  { op: 'text', value: 'Nova42' },
  { op: 'tap', target: 'label:register' },
  { op: 'assert', target: 'text:Registration passed', retries: 2 }
].map(step => ({ ms: 0, retries: 0, continueOnError: false, ...step }));

// Surface only fixed diagnostics, not user paths, command output or report contents.
class CheckFailed extends Error {}
function check(ok, message) {
  if (!ok) throw new CheckFailed(message);
}

function invoke(status, ...command) {
  const { status: actual, stdout, stderr, error } = spawnSync(cli, command, {
    encoding: 'utf8', windowsHide: true, timeout: 15000, env
  });
  check(!error && actual === status && stderr === '', 'Unexpected CLI result; check the build and selected reports.');
  return JSON.parse(stdout);
}

function readReport(path) {
  const file = statSync(path);
  check(file.isFile() && file.size <= 512 * 1024, 'Choose local report files up to 512 KiB.');
  return JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, ''));
}

// This demo has no conditional steps. Even two identical partial or skipped
// runs must not count as a successful end-to-end registration.
function complete(report) {
  return report.app === app && report.name === name && report.passed === true &&
    typeof report.started === 'string' && Number.isFinite(Date.parse(report.started)) &&
    report.steps?.length === steps.length && steps.every(({ op, retries }, i) => {
      const row = report.steps[i];
      return row?.number === i + 1 && row.op === op && row.status === 'passed' &&
        Number.isInteger(row.attempts) && row.attempts >= 1 && row.attempts <= retries + 1 &&
        Number.isSafeInteger(row.elapsedMs) && row.elapsedMs >= 0 && row.artifact == null;
    });
}

function accept(before, after) {
  const a = readReport(before), b = readReport(after);
  check(complete(a) && complete(b), 'Both runs must pass every step of the demo within its retry limits.');
  check(Date.parse(a.started) !== Date.parse(b.started), 'Choose two different runs, not a copy of one report.');
  const result = invoke(0, 'compare', before, after);
  const rows = steps.map(({ op }, i) => ({
    number: i + 1, op, baselineStatus: 'passed', candidateStatus: 'passed', change: 'unchanged',
    baselineAttempts: a.steps[i].attempts, candidateAttempts: b.steps[i].attempts,
    baselineMs: a.steps[i].elapsedMs, candidateMs: b.steps[i].elapsedMs,
    elapsedDeltaMs: b.steps[i].elapsedMs - a.steps[i].elapsedMs
  }));
  check(isDeepStrictEqual(result, {
    version: 1, baselinePassed: true, candidatePassed: true, accepted: true,
    newFailures: 0, recoveries: 0, lostCoverage: 0, steps: rows
  }), 'Unexpected comparison data, counters or timing deltas.');
}

function synthetic() {
  const dir = mkdtempSync(join(tmpdir(), 'droidlink acceptance '));
  const before = join(dir, 'first.json'), after = join(dir, 'second.json');
  const first = {
    name, app, started: '2026-01-01T10:00:00Z', passed: true,
    steps: steps.map(({ op }, i) => ({
      number: i + 1, op, status: 'passed', attempts: 1, elapsedMs: 200 + i, detail: 'Synthetic only'
    }))
  };
  const second = structuredClone(first);
  second.started = '2026-01-01T10:30:00Z';
  second.steps[0].elapsedMs -= 10;
  second.steps[3].attempts = 2;
  second.steps[3].elapsedMs += 250;
  try {
    writeFileSync(before, JSON.stringify(first));
    writeFileSync(after, JSON.stringify(second));
    accept(before, after);
    const truncated = { ...second, steps: second.steps.slice(0, 4) };
    check(!complete(truncated), 'Partial report passed.');
    for (const change of [{ status: 'skipped' }, { attempts: 2 }, { op: 'open' }]) {
      const altered = structuredClone(second);
      Object.assign(altered.steps[6], change);
      check(!complete(altered), 'Skipped, retried or mismatched tap passed.');
    }
    const failed = { ...truncated, passed: false };
    failed.steps[3].status = 'failed';
    writeFileSync(after, JSON.stringify(failed));
    const regression = invoke(1, 'compare', before, after);
    check(regression.accepted === false && regression.newFailures === 1 && regression.lostCoverage === 4 &&
      regression.steps[3].change === 'newFailure' && regression.steps.length === 8 &&
      regression.steps.slice(4).every(row => row.candidateStatus === 'notRun' &&
        row.change === 'lostCoverage' && !('elapsedDeltaMs' in row)), 'Missed early failure or lost coverage.');
    const recovered = invoke(0, 'compare', after, before);
    check(recovered.accepted && recovered.recoveries === 1 && recovered.steps.length === 8 &&
      recovered.steps[3].change === 'recovered' &&
      recovered.steps.slice(4).every(row => row.change === 'newCoverage'), 'Missed recovery.');
  } finally {
    rmSync(before, { force: true });
    rmSync(after, { force: true });
    rmdirSync(dir);
  }
}

try {
  check(isDeepStrictEqual(invoke(0, 'validate', registration), { version: 1, name, app, steps }),
    'Review changes to the demo registration workflow before accepting reports.');
  if (args.length) {
    accept(resolve(args[1]), resolve(args[2]));
    console.log('PASS  Two supplied demo reports: 8/8 each, no lost coverage, timing deltas verified.');
  } else {
    synthetic();
    console.log('PASS  Synthetic registration reports: 8/8, regression, recovery and coverage. No device used.');
  }
} catch (error) {
  console.error(error instanceof CheckFailed ? error.message : 'Could not verify the local inputs or CLI output.');
  process.exitCode = 1;
}
