import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
import { isAbsolute } from 'node:path';
const invoke=promisify(execFile);

/** Point this wrapper at the trusted, absolute CLI path. No shell is started. */
export function droidlink(executable, signal){
  if(!isAbsolute(executable))throw new Error('Use an absolute CLI path');
  async function call(...args){
    const comparison=args[0]==='compare'||args[0]==='compare-matrix';
    const invalid=()=>new Error(args[0]==='compare'
      ?'Cannot compare reports. Check the CLI and both report files.'
      :'Cannot compare reports. Check the CLI, fixture labels and report files.');
    let output;
    try{
      const {stdout}=await invoke(executable,args,{windowsHide:true,signal,maxBuffer:4*1024*1024});
      output=stdout;
    }catch(error){
      if(error.code===1 && (args[0]==='run'||comparison) && error.stdout)output=error.stdout;
      else if(!comparison)throw error;
      // execFile attaches the full command line (including paths) even on abort.
      else if(error.name==='AbortError')
        throw Object.assign(new Error('Report comparison aborted.'),{name:'AbortError',code:'ABORT_ERR'});
      else throw invalid();
    }
    try{return JSON.parse(output);}
    catch(error){if(comparison)throw invalid();throw error;}
  }
  async function compareMatrix(fixtures){
    if(!Array.isArray(fixtures)||fixtures.length<2||fixtures.length>16)
      throw new Error('Provide 2-16 fixtures, baseline first.');
    const args=[], labels=new Set();
    for(const entry of fixtures){
      const {fixture,path}=entry??{};
      if(typeof fixture!=='string'||!/^fixture-[a-z]$/.test(fixture)||labels.has(fixture)||
         typeof path!=='string'||!path||path.includes('\0'))
        throw new Error('Use unique labels fixture-a through fixture-z and a report path for each.');
      labels.add(fixture);
      args.push(fixture,path);
    }
    return call('compare-matrix',...args);
  }
  return Object.freeze({
    devices:()=>call('devices'), apps:id=>call('apps',id),
    info:id=>call('info',id), version:(id,app)=>call('version',id,app),
    validate:path=>call('validate',path),
    compare:(baseline,candidate)=>call('compare',baseline,candidate),
    compareMatrix,
    install:(id,apk,sha256)=>call('install',id,apk,sha256),
    runLab:(id,path,folder,sha256)=>call('run',id,path,folder,'--lab',sha256)
  });
}
