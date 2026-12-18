// SPDX-License-Identifier: AGPL-3.0-or-later
// One account per site. Set both values through Workers Secrets.
async function matches(value, expected) {
  const enc = new TextEncoder();
  const [a,b] = await Promise.all([value,expected].map(s=>crypto.subtle.digest("SHA-256",enc.encode(s))));
  if (crypto.subtle.timingSafeEqual) return crypto.subtle.timingSafeEqual(a,b);
  const x = new Uint8Array(a), y = new Uint8Array(b);
  let diff = 0;
  for(let i=0;i<x.length;i++)diff |= x[i]^y[i];
  return diff===0;
}
function stop(status, extra={}) {
  return new Response(null,{status,headers:{"Cache-Control":"private, no-store", ...extra}});
}
export default {
  async fetch(req, env) {
    if (!env.PAPERDESK_USER || !env.PAPERDESK_PASSWORD) return stop(503);
    if (new URL(req.url).protocol!=="https:") return stop(403);
    const auth = req.headers.get("Authorization") || "";
    let supplied="";
    if (/^Basic [A-Za-z0-9+/]+=*$/i.test(auth)) {
      try { supplied = new TextDecoder("utf-8",{fatal:true}).decode(Uint8Array.from(atob(auth.slice(6)), ch=>ch.charCodeAt(0))) } catch {}
    }
    if (!(await matches(supplied,env.PAPERDESK_USER+":"+env.PAPERDESK_PASSWORD)))
      return stop(401,{"WWW-Authenticate":'Basic realm="PaperDesk", charset="UTF-8"'});
    if (!["GET","HEAD"].includes(req.method)) return stop(405,{Allow:"GET, HEAD"});
    const headers=new Headers();
    for (const k of ["Accept","Accept-Encoding","Range"]) if (req.headers.has(k)) headers.set(k,req.headers.get(k));
    const file=await env.ASSETS.fetch(new Request(req.url,{method:req.method,headers}));
    const response=new Response(file.body,file);
    response.headers.set("Cache-Control","private, no-store");
    response.headers.set("X-Content-Type-Options","nosniff");
    response.headers.set("Referrer-Policy","no-referrer");
    return response;
  }
};
