import { spawnSync } from 'node:child_process';
import assert from 'node:assert/strict';
const messages=[
  '{',
  {method:'tools/list'},
  {method:'initialize',params:{protocolVersion:'2025-11-25',capabilities:{},clientInfo:{name:'integration',version:'1'}}},
  {method:'notifications/initialized'},
  {method:'tools/list'},
  {method:'tools/call',params:{name:'act',arguments:{op:'shell'}}},
  {method:'tools/call',params:{name:'act',arguments:{op:'text',value:';id'}}},
  {method:'tools/call',params:{name:'install',arguments:{file:'forbidden.apk'}}},
  {method:'not/a/method'},
  'x'.repeat(75000),
  {method:'tools/call',params:{name:'unregistered',arguments:{}}},
  {method:'ping'}
];
const input=messages.map((x,i)=>typeof x==='string'?x:JSON.stringify({jsonrpc:'2.0',id:i===3?undefined:i,...x})).join('\n')+'\n';
const child=spawnSync(process.argv[2],['mcp'],{encoding:'utf8',input,timeout:15000,windowsHide:true});
assert.equal(child.status,0,child.stderr);
const results=child.stdout.trim().split('\n').map(line=>JSON.parse(line));
assert.equal(results.length,messages.length-1);
const [bad,prior,init,list,op,text,path,unknown,oversized,unknownTool,ping]=results;
assert.equal(bad.error.code,-32700);
assert.equal(prior.error.code,-32002);
assert.equal(init.result.protocolVersion,'2025-11-25');
assert.match(init.result.serverInfo.version, /^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$/);
if (process.argv[3]) assert.equal(init.result.serverInfo.version, process.argv[3]);
assert.deepEqual(list.result.tools.map(tool=>tool.name),['devices','apps','install','act']);
assert.ok([op,text,path].every(x=>x.result.isError));
assert.equal(unknown.error.code,-32601);
assert.equal(oversized.error.code,-32600);
assert.equal(unknownTool.result.isError,true);
assert.deepEqual(ping.result,{});
console.log('PASS stdio protocol, malformed messages, tool schema, rejected commands and recovery');
