import { readFileSync } from 'node:fs';
const report=JSON.parse(readFileSync(process.argv[2],'utf8'));
const escape=s=>String(s).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('"','&quot;').replaceAll('>','&gt;');
const failed=s=>s.status==='failed'||s.status==='stopped';
const tests=report.steps.map(s=>{
  const result=failed(s)?`<failure message="${escape(s.detail)}"/>`:s.status==='skipped'?'<skipped/>':'';
  return `  <testcase name="${s.number} ${escape(s.op)}" time="${s.elapsedMs/1000}">${result}</testcase>`;
});
console.log(`<testsuite name="${escape(report.name)}" tests="${tests.length}" failures="${report.steps.filter(failed).length}" skipped="${report.steps.filter(s=>s.status==='skipped').length}">\n${tests.join('\n')}\n</testsuite>`);
