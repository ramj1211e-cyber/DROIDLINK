import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
import { isAbsolute } from 'node:path';
const invoke=promisify(execFile);

/** Point this wrapper at the trusted, absolute CLI path. No shell is started. */
export function droidlink(executable, signal){
  if(!isAbsolute(executable))throw new Error('Use an absolute CLI path');
  async function call(...args){
    try{
      const {stdout}=await invoke(executable,args,{windowsHide:true,signal,maxBuffer:4*1024*1024});
      return JSON.parse(stdout);
    }catch(error){
      if(error.code===1 && (args[0]==='run'||args[0]==='compare') && error.stdout)return JSON.parse(error.stdout);
      if(args[0]==='compare' && error.name!=='AbortError')throw new Error('Cannot compare reports. Check the CLI and both report files.');
      throw error;
    }
  }
  return Object.freeze({
    devices:()=>call('devices'), apps:id=>call('apps',id),
    info:id=>call('info',id), version:(id,app)=>call('version',id,app),
    validate:path=>call('validate',path),
    compare:(baseline,candidate)=>call('compare',baseline,candidate),
    install:(id,apk,sha256)=>call('install',id,apk,sha256),
    runLab:(id,path,folder,sha256)=>call('run',id,path,folder,'--lab',sha256)
  });
}
