// End-to-end cancellation on the isolated registration fixture. No model or desktop grant.
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { createInterface } from 'node:readline';
import { once } from 'node:events';

const [exe, serial, apk] = process.argv.slice(2);
assert.match(serial, /^emulator-[0-9]+$/);
const hash = createHash('sha256').update(readFileSync(apk)).digest('hex');
const child = spawn(exe, ['mcp', '--lab', serial, hash], { windowsHide: true });
const out = createInterface({input: child.stdout})[Symbol.asyncIterator]();
const log = createInterface({input: child.stderr})[Symbol.asyncIterator]();
const timeout = setTimeout(() => child.kill(), 20000);
const send = message => child.stdin.write(JSON.stringify({jsonrpc:'2.0', ...message}) + '\n');
const next = async stream => {
  const entry = await stream.next();
  assert.ok(!entry.done, 'MCP exited or did not respond before the deadline');
  return JSON.parse(entry.value);
};
try {
  send({id:1,method:'initialize',params:{protocolVersion:'2025-11-25',capabilities:{},clientInfo:{name:'cancel-check',version:'1'}}});
  assert.equal((await next(out)).id, 1);
  send({method:'notifications/initialized'});
  send({id:'job',method:'tools/call',params:{name:'act',arguments:{op:'wait',ms:30000}}});
  assert.equal((await next(log)).status,'requested');
  assert.equal((await next(log)).status,'running');
  send({method:'notifications/cancelled',params:{requestId:'other'}});
  send({id:2,method:'tools/call',params:{name:'apps',arguments:{}}});
  assert.equal((await next(out)).error.code, -32001);
  send({id:3,method:'ping'});
  assert.equal((await next(out)).id,3);
  send({method:'notifications/cancelled',params:{requestId:'job',reason:'user stop'}});
  assert.equal((await next(log)).status,'stopped');
  send({id:4,method:'ping'});
  assert.equal((await next(out)).id,4);
  const closed = once(child, 'close');
  child.stdin.end();
  assert.equal((await closed)[0],0);
  console.log('PASS cancellation by request ID, pending action limit and recovery');
} finally {
  clearTimeout(timeout);
  if (child.exitCode == null) child.kill();
}
