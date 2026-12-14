// Offline integration check: no serial, SDK, model, deployed app or real report needed.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, readdirSync, rmdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { droidlink } from '../sdk/droidlink.mjs';

if (!process.argv[2]) throw new Error('Pass the built droidlink executable.');
const cli = resolve(process.argv[2]);
const dir = mkdtempSync(join(tmpdir(), 'droidlink compare '));
const baseline = join(dir, 'private baseline.json');
const current = join(dir, 'private candidate.json');
try {
  const input = {
    name: 'Private workflow', app: 'org.example.private', started: '2026-01-02T03:04:05Z', passed: true,
    steps: [
      { number: 1, op: 'open', status: 'passed', attempts: 1, elapsedMs: 200, detail: 'Private data' },
      { number: 2, op: 'screenshot', status: 'passed', attempts: 1, elapsedMs: 90, detail: 'Private data', artifact: 'step-02.png' }
    ]
  };
  const doc = JSON.stringify(input);
  writeFileSync(baseline, doc);
  writeFileSync(current, doc);
  const env = Object.fromEntries(Object.entries(process.env).filter(([k]) => k.toUpperCase() !== 'PATH'));
  Object.assign(env, { PATH: '', ANDROID_HOME: dir, ANDROID_SDK_ROOT: dir });
  function compare(code, ...args) {
    const { status, stdout, stderr, error } = spawnSync(cli, ['compare', ...args], {
      env, encoding: 'utf8', windowsHide: true, timeout: 10000
    });
    if (error) throw error;
    assert.equal(status, code, stderr);
    assert.doesNotMatch(stdout + stderr, /private|step-02|2026-01-02|droidlink compare /i);
    if (code === 2) {
      assert.equal(stdout, '');
      assert.notEqual(stderr, '');
      return;
    }
    assert.equal(stderr, '');
    return JSON.parse(stdout);
  }
  const link = droidlink(cli);
  const match = compare(0, baseline, current);
  assert.equal(match.accepted, true);
  assert.equal(match.version, 1);
  assert.equal(match.steps[1].elapsedDeltaMs, 0);
  assert.deepEqual(await link.compare(baseline, current), match);
  // A stale top-level "passed" flag must not hide an actual failure.
  const failed = { ...input, steps: [{ ...input.steps[0], status: 'failed' }] };
  writeFileSync(current, JSON.stringify(failed));
  const result = compare(1, baseline, current);
  assert.equal(result.candidatePassed, false);
  assert.equal(result.newFailures, 1);
  assert.equal(result.lostCoverage, 1);
  assert.equal(result.steps[1].candidateStatus, 'notRun');
  assert.equal('elapsedDeltaMs' in result.steps[1], false);
  assert.deepEqual(await link.compare(baseline, current), result);
  const skipped = { ...input, steps: [input.steps[0], { ...input.steps[1], status: 'skipped' }] };
  writeFileSync(current, JSON.stringify(skipped));
  assert.equal(compare(1, baseline, current).candidatePassed, true);
  for (const bad of [
    '{', '{"privateMalformedKey":1}', 'x'.repeat(512 * 1024 + 1),
    JSON.stringify({ ...input, app: 'org.other.private' }),
    JSON.stringify({ ...input, steps: [input.steps[0]] }),
    JSON.stringify({ ...failed, steps: [{ ...failed.steps[0], artifact: '../private.txt' }] })
  ]) {
    writeFileSync(current, bad);
    compare(2, baseline, current);
    assert.equal(readFileSync(current, 'utf8'), bad);
  }
  await assert.rejects(link.compare(baseline, current), e => !/private|droidlink compare /i.test(e.message));
  compare(2, current, baseline);
  compare(2, join(dir, 'private missing.json'), baseline);
  compare(2, baseline);
  compare(2, baseline, current, baseline);
  assert.equal(readFileSync(baseline, 'utf8'), doc);
  assert.deepEqual(readdirSync(dir).sort(), ['private baseline.json', 'private candidate.json']);
  console.log('PASS  offline CLI and SDK comparison: 0/1/2, privacy, invalid inputs, no artifacts or writes');
} finally {
  rmSync(baseline, { force: true });
  rmSync(current, { force: true });
  rmdirSync(dir);
}
