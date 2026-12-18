import worker from '../deploy/private-worker.mjs';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
assert.match(readFileSync('deploy/private.toml','utf8'),/run_worker_first\s*=\s*true/);
let calls=0;
const env={PAPERDESK_USER:'tester',PAPERDESK_PASSWORD:'one:临时',ASSETS:{fetch(req){
  calls++; assert.equal(req.headers.has('Authorization'),false);return new Response('asset')
}}};
const attempt=(path,credentials='',method='GET',settings=env,protocol='https')=>worker.fetch(new Request(protocol+'://example.org/'+path,{method,headers:{Authorization:credentials}}),settings);
const ok='Basic '+Buffer.from('tester:one:临时').toString('base64');
for (const p of ['','index.html','sw.js','engine/vendor/mupdf-wasm.wasm','app.js','?mode=test']) {
  assert.equal((await attempt(p,ok,'GET',{})).status,503);
  assert.equal((await attempt(p,ok,'GET',env,'http')).status,403);
  for(const wrong of ['','Basic ...','Basic YTpi','Bearer invalid'])assert.equal((await attempt(p,wrong)).status,401);
  assert.equal((await attempt(p,ok,'POST')).status,405);
  const reply=await attempt(p,ok); assert.equal(reply.status,200);assert.match(reply.headers.get('Cache-Control'),/no-store/);
  assert.equal(await reply.text(),'asset');
}
assert.equal(calls,6);
console.log('Private Worker mock OK: six paths, fail closed, valid auth, no credential forwarding');
