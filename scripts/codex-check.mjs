/** Exercise the real Codex MCP client without making a model request. Node 22+. */
import { spawn } from 'node:child_process';
import { createInterface } from 'node:readline';
import { mkdtempSync, readFileSync, realpathSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { createHash } from 'node:crypto';
import assert from 'node:assert/strict';

const [exe, serial, apk] = process.argv.slice(2);
assert.match(serial, /^emulator-\d+$/);
const home = mkdtempSync(join(tmpdir(), 'droidlink-codex-'));
const hash = createHash('sha256').update(readFileSync(apk)).digest('hex');
writeFileSync(join(home,'config.toml'), [
  '[mcp_servers.droidlink]',
  'command = '+JSON.stringify(realpathSync(exe)),
  'args = '+JSON.stringify(['mcp','--lab',serial,hash]),
  'required = true',
  'tool_timeout_sec = 45',
  'env_vars = ["ANDROID_HOME"]'
].join('\n'));
const child = spawn(process.env.CODEX_BIN || 'codex',['app-server'],{
  cwd:home,env:{...process.env,CODEX_HOME:home},stdio:['pipe','pipe','inherit'],windowsHide:true
});
const requests = new Map();
let id=0;
function send(body){child.stdin.write(JSON.stringify(body)+'\n');}
function rpc(method,params){
  return new Promise((resolve,reject)=>{
    const key=++id;
    const timer=setTimeout(()=>reject(new Error('Timeout '+method)),60000);
    requests.set(key, reply=>{
      clearTimeout(timer);
      if(reply.error) reject(new Error(JSON.stringify(reply.error)));
      else resolve(reply.result);
    });
    send({id:key,method,params});
  });
}
createInterface({input:child.stdout}).on('line',line=>{
  const reply=JSON.parse(line);
  if(requests.has(reply.id)){
    requests.get(reply.id)(reply);
    requests.delete(reply.id);
  }
});
try{
  const init=await rpc('initialize',{clientInfo:{name:'droidlink_check',title:'DROIDLINK',version:'0.1.0'},capabilities:{experimentalApi:true}});
  console.log(init.userAgent?.split(' ')[0]);
  send({method:'initialized'});
  const {thread}=await rpc('thread/start',{ephemeral:true,cwd:home,approvalPolicy:'never',sandbox:'read-only'});
  const call=(tool,args)=>rpc('mcpServer/tool/call',{threadId:thread.id,server:'droidlink',tool,arguments:args});
  const devices=await call('devices',{});
  assert.match(JSON.stringify(devices),/org.droidlink.demo/);
  const denied=await call('act',{op:'tap',points:[1,1]});
  assert.equal(denied.isError,true);
  console.log('PASS denied coordinate input');
  const flow=JSON.parse(readFileSync(new URL('../community/registration.json',import.meta.url)));
  for(const {op,target,value} of flow.steps){
    const response=await call('act',{op,target,value});
    assert.ok(!response.isError,JSON.stringify(response));
    console.log('PASS',op,target||'');
  }
  const ui=await call('act',{op:'inspect'});
  assert.match(JSON.stringify(ui),/Registration passed/);
  console.log('PASS Codex app-server → MCP → Android registration');
}finally{
  child.stdin.end();
  child.kill();
}
