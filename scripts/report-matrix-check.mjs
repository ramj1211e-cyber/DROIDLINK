// Node 22+, native CLI. All reports are synthetic and local to this process.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, readdirSync, rmdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join, resolve } from 'node:path';
import { droidlink } from '../sdk/droidlink.mjs';

if (!process.argv[2]) throw new Error('Pass the built droidlink executable.');
const cli = resolve(process.argv[2]);
const dir = mkdtempSync(join(tmpdir(), 'droidlink matrix '));
Object.assign(process.env, { PATH: '', ANDROID_HOME: dir, ANDROID_SDK_ROOT: dir });
const link = droidlink(cli);
const privateData = /private|step-02|2026-01-02|droidlink matrix /i;
const files = new Map();

function report(n) {
  return {
    name: 'Private flow', app: 'org.example.private', started: new Date(Date.UTC(2026, 0, 2, 0, n)).toISOString(),
    passed: true,
    steps: [
      { number: 1, op: 'open', status: 'passed', attempts: 1, elapsedMs: 200 - n, detail: 'Private data' },
      { number: 2, op: 'screenshot', status: 'passed', attempts: 1, elapsedMs: 90, detail: 'Private data', artifact: 'step-02.png' }
    ]
  };
}

function fixture(letter, data) {
  const path = join(dir, 'private ' + files.size + ' ' + letter + '.json');
  const bytes = typeof data === 'string' ? data : JSON.stringify(data);
  writeFileSync(path, bytes);
  files.set(path, bytes);
  return { fixture: 'fixture-' + letter, path };
}

function compare(status, entries, ...extra) {
  const args = entries.flatMap(({ fixture, path }) => [fixture, path]);
  const result = spawnSync(cli, ['compare-matrix', ...args, ...extra], {
    encoding: 'utf8', windowsHide: true, timeout: 15000
  });
  if (result.error) throw result.error;
  assert.equal(result.status, status);
  assert.doesNotMatch(result.stdout + result.stderr, privateData);
  if (status === 2) {
    assert.equal(result.stdout, '');
    assert.notEqual(result.stderr, '');
  } else {
    assert.equal(result.stderr, '');
    return result.stdout;
  }
}

function sanitized(error) {
  return !privateData.test(error.message) && !('cmd' in error) && !('stdout' in error) && !('stderr' in error);
}

try {
  const a = fixture('a', report(1)), b = fixture('b', report(2)), c = fixture('c', report(3));
  const ok = compare(0, [a, c, b]);
  assert.equal(ok, compare(0, [a, b, c]));
  const good = JSON.parse(ok);
  assert.deepEqual(good, {
    version: 1, baseline: 'fixture-a', accepted: true, rejected: 0,
    candidates: [
      { fixture: 'fixture-b', comparison: await link.compare(a.path, b.path) },
      { fixture: 'fixture-c', comparison: await link.compare(a.path, c.path) }
    ]
  });
  assert.deepEqual(await link.compareMatrix([a, c, b]), good);

  // The stale "passed" flag must not hide a failure, and a skip can lose coverage.
  const failed = report(4);
  failed.steps.length = 1;
  failed.steps[0].status = 'failed';
  const skip = report(5);
  skip.steps[1].status = 'skipped';
  const d = fixture('d', failed), e = fixture('e', skip);
  const mixed = JSON.parse(compare(1, [c, e, b, d]));
  assert.equal(mixed.baseline, 'fixture-c');
  assert.equal(mixed.accepted, false);
  assert.equal(mixed.rejected, 2);
  assert.equal(mixed.candidates[1].comparison.steps[1].candidateStatus, 'notRun');
  assert.equal(mixed.candidates[2].comparison.lostCoverage, 1);
  assert.deepEqual(await link.compareMatrix([c, b, d, e]), mixed);

  const conflict = report(6);
  conflict.steps[1].op = 'assert';
  const mismatch = fixture('f', conflict);
  const copy = fixture('g', report(2));
  for (const entries of [
    [], [a], [a, a], [a, b, copy], [a, { ...b, path: a.path }],
    [d, a, mismatch], [a, b, fixture('h', { ...report(7), app: 'org.other.private' })],
    [a, { ...b, fixture: 'private label' }], [a, { ...b, path: join(dir, 'private missing.json') }],
    [a, b, fixture('i', '{"privateUnknown":true}')], [a, fixture('j', 'x'.repeat(512 * 1024 + 1))]
  ]) {
    compare(2, entries);
    await assert.rejects(link.compareMatrix(entries), sanitized);
  }
  compare(2, [a, b], 'private unpaired label');
  await assert.rejects(link.compareMatrix(new Array(2)), sanitized);
  await assert.rejects(link.compareMatrix([a, null]), sanitized);
  await assert.rejects(link.compareMatrix([a, { ...b, path: 'private\0invalid' }]), sanitized);
  const cancelled = droidlink(cli, AbortSignal.abort());
  const aborted = error => sanitized(error) && error.name === 'AbortError' && error.code === 'ABORT_ERR';
  await assert.rejects(cancelled.compareMatrix([a, b]), aborted);
  await assert.rejects(cancelled.compare(a.path, b.path), aborted);

  const full = Array.from({ length: 16 }, (_, i) => {
    const data = report(i);
    data.steps = Array.from({ length: 100 }, (_, j) => ({ ...data.steps[0], number: j + 1 }));
    return fixture(String.fromCharCode(97 + i), data);
  });
  const matrix = JSON.parse(compare(0, full));
  assert.equal(matrix.candidates.length, 15);
  assert.ok(matrix.candidates.every(entry => entry.comparison.steps.length === 100));
  assert.deepEqual(await link.compareMatrix(full), matrix);
  const tooMany = [...full, fixture('q', report(17))];
  compare(2, tooMany);
  await assert.rejects(link.compareMatrix(tooMany), sanitized);

  assert.deepEqual(readdirSync(dir).sort(), [...files.keys()].map(path => basename(path)).sort());
  for (const [path, bytes] of files) assert.equal(readFileSync(path, 'utf8'), bytes);
  console.log('PASS  offline matrix CLI and SDK: sorted, 0/1/2, mismatches, copies, cancellation, 16 x 100, no writes');
} finally {
  for (const path of files.keys()) rmSync(path, { force: true });
  rmdirSync(dir);
}
