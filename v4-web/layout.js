export const full = {x:0,y:0,w:1,h:1};
export const clamp = (x,min,max)=> Math.min(max, Math.max(min,x));
export function paper(p,preserve){
  const c=p.crop || full;
  let w=p.width*c.w,h=p.height*c.h;
  if(p.rotation%180)[w,h]=[h,w];
  const orig=preserve&&!p.isImage;
  const landscape=p.orientation==='landscape'||(p.orientation==='auto'&&w>h);
  let [pw,ph]=orig?[w,h]:landscape?[297,210]:[210,297];
  if(!orig){pw*=72/25.4;ph*=72/25.4}
  const margin=Math.min(p.margin*72/25.4,Math.max(0,(Math.min(pw,ph)-1)/2));
  return {pw,ph,w,h,margin,orig,label:(orig?'原尺寸':'A4')+(pw>ph?' 横向':' 纵向')};
}
export function draw(canvas,img,p,preserve,side){
  const {pw,ph,w,h,margin}=paper(p,preserve),c=p.crop||full;
  const s=side/Math.max(pw,ph);
  canvas.width=Math.max(1,Math.round(pw*s));canvas.height=Math.max(1,Math.round(ph*s));
  const ctx=canvas.getContext('2d',{alpha:false});
  ctx.fillStyle='white';ctx.fillRect(0,0,canvas.width,canvas.height);
  ctx.translate(canvas.width/2,canvas.height/2);ctx.rotate(p.rotation*Math.PI/180);
  const f=Math.min((pw-2*margin)/w,(ph-2*margin)/h)*s;
  const a=p.width*c.w*f,b=p.height*c.h*f;
  ctx.imageSmoothingQuality='high';
  ctx.drawImage(img,img.width*c.x,img.height*c.y,img.width*c.w,img.height*c.h,-a/2,-b/2,a,b);
}
export function parseRange(text,n){
  if(!text.trim())return Array.from({length:n},(_,i)=>i);
  const out=new Set();
  for(const seg of text.replaceAll('，',',').split(',')){
    const m=seg.match(/^\s*(\d+)\s*(?:[-–—]\s*(\d+))?\s*$/);
    const a=Number(m?.[1]),b=Number(m?.[2]||a);
    if(!m||a<1||a>b||b>n)throw Error(`请填写 1 至 ${n} 之间的页码，例如 1,3-5。`);
    for(let j=a;j<=b;j++)out.add(j-1);
  }
  return Array.from(out);
}
export function size(bytes){
  if(bytes<1024)return bytes+' B';
  return bytes<1048576?(bytes/1024).toFixed(1)+' KB':(bytes/1048576).toFixed(2)+' MB';
}
export function cropEditor(canvas,img,page,select){
  let box={...(page.crop||full)},drag=null;
  const ctx=canvas.getContext('2d'), W=img.width,H=img.height;
  const zoom=Math.min(1,(innerWidth-70)/W,Math.max(150,innerHeight*.54)/H,720/W);
  canvas.width=W;canvas.height=H;canvas.style.width=W*zoom+'px';
  function ratio(){const r=Number(select.value);return r?(page.rotation%180?1/r:r)*H/W:0}
  function paint(){
    ctx.drawImage(img,0,0);ctx.fillStyle='rgba(9,22,49,.53)';ctx.fillRect(0,0,W,H);
    const {x,y,w,h}=box,l=x*W,t=y*H,a=w*W,b=h*H;
    ctx.drawImage(img,l,t,a,b,l,t,a,b);ctx.strokeStyle='#fff';ctx.lineWidth=1.8/zoom;ctx.strokeRect(l,t,a,b);
    ctx.strokeStyle='#ffffffb8';ctx.lineWidth=.7/zoom;
    for(let k of [1/3,2/3]){
      ctx.beginPath();ctx.moveTo(l+a*k,t);ctx.lineTo(l+a*k,t+b);ctx.moveTo(l,t+b*k);ctx.lineTo(l+a,t+b*k);ctx.stroke()
    }
    for(let dx of [0,1])for(let dy of [0,1]){
      ctx.beginPath();ctx.arc(l+a*dx,t+b*dy,7/zoom,0,Math.PI*2);
      ctx.fillStyle='#217af3';ctx.fill();ctx.lineWidth=2/zoom;ctx.strokeStyle='white';ctx.stroke()
    }
  }
  const loc=e=>{let r=canvas.getBoundingClientRect();return [clamp((e.clientX-r.left)/r.width,0,1),clamp((e.clientY-r.top)/r.height,0,1)]};
  canvas.onpointerdown=e=>{
    const [a,b]=loc(e),{x,y,w,h}=box,dx=a>x+w/2,dy=b>y+h/2;
    const hit=Math.abs(a-x-(dx?w:0))*W*zoom<24&&Math.abs(b-y-(dy?h:0))*H*zoom<24;
    drag={a,b,start:box,move:!hit&&a>=x&&a<=x+w&&b>=y&&b<=y+h,ox:hit?x+(dx?0:w):a,oy:hit?y+(dy?0:h):b};
    canvas.setPointerCapture(e.pointerId)
  };
  canvas.onpointermove=e=>{
    if(!drag)return;
    const [a,b]=loc(e),{ox,oy,start}=drag;
    if(drag.move)box={...start,x:clamp(start.x+a-drag.a,0,1-start.w),y:clamp(start.y+b-drag.b,0,1-start.h)};
    else{
      const signX=a>=ox?1:-1,signY=b>=oy?1:-1;
      let w=Math.abs(a-ox),h=Math.abs(b-oy),r=ratio();
      if(r){w=Math.min(Math.max(w,h*r),signX>0?1-ox:ox,(signY>0?1-oy:oy)*r);h=w/r}
      if(w*W*zoom>12&&h*H*zoom>12)box={x:ox+(signX<0?-w:0),y:oy+(signY<0?-h:0),w,h}
    }
    paint()
  };
  canvas.onlostpointercapture=canvas.onpointercancel=()=>drag=null;
  select.onchange=()=>{
    const r=ratio();if(!r)return;
    const w=Math.min(box.w,box.h*r),h=w/r;
    box={x:box.x+(box.w-w)/2,y:box.y+(box.h-h)/2,w,h};paint()
  };
  paint();
  return {value:()=>box,reset:()=>{box={...full};select.value='0';paint()}};
}
