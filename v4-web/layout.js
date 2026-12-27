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
// The editor uses the rotated view; history, rendering and export share source coordinates.
export function rotateBox({x,y,w,h},angle){
  switch((angle%360+360)%360){
    case 90:return {x:1-y-h,y:x,w:h,h:w};
    case 180:return {x:1-x-w,y:1-y-h,w,h};
    case 270:return {x:y,y:1-x-w,w:h,h:w};
    case 0:return {x,y,w,h};
    default:throw Error('旋转角度应为 90° 的倍数。');
  }
}
export function cropEditor(canvas,img,page,select){
  const angle=page.rotation||0, swap=angle%180!==0;
  const original=rotateBox(page.crop||full,angle);
  let box=original,drag=null;
  const ctx=canvas.getContext('2d'), W=swap?img.height:img.width,H=swap?img.width:img.height;
  let zoom,frame=0;
  function fit(){
    zoom=Math.min(1,(innerWidth-70)/W,Math.max(150,innerHeight*.54)/H,720/W);
    canvas.style.width=W*zoom+'px';
    zoom=canvas.clientWidth/W||zoom;
    paint()
  }
  canvas.width=W;canvas.height=H;
  const aspect=swap?page.width/page.height:page.height/page.width;
  function ratio(){return Number(select.value)*aspect}
  function paint(){
    ctx.save();
    ctx.translate(W/2,H/2);
    ctx.rotate(angle*Math.PI/180);
    ctx.drawImage(img,-img.width/2,-img.height/2);
    ctx.restore();
    const {x,y,w,h}=box,l=x*W,t=y*H,a=w*W,b=h*H;
    ctx.fillStyle='rgba(9,22,49,.53)';
    ctx.beginPath();ctx.rect(0,0,W,H);ctx.rect(l,t,a,b);ctx.fill('evenodd');
    ctx.strokeStyle='#fff';ctx.lineWidth=1.8/zoom;ctx.strokeRect(l,t,a,b);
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
    if(!e.isPrimary)return;
    const [a,b]=loc(e),{x,y,w,h}=box,dx=a>x+w/2,dy=b>y+h/2;
    const hit=Math.abs(a-x-(dx?w:0))*W*zoom<24&&Math.abs(b-y-(dy?h:0))*H*zoom<24;
    drag={a,b,start:box,move:!hit&&a>=x&&a<=x+w&&b>=y&&b<=y+h,ox:hit?x+(dx?0:w):a,oy:hit?y+(dy?0:h):b};
    canvas.setPointerCapture(e.pointerId)
  };
  canvas.onpointermove=e=>{
    if(!drag||!e.isPrimary)return;
    const [a,b]=loc(e),{ox,oy,start}=drag;
    if(drag.move)box={...start,x:clamp(start.x+a-drag.a,0,1-start.w),y:clamp(start.y+b-drag.b,0,1-start.h)};
    else{
      const signX=a>=ox?1:-1,signY=b>=oy?1:-1;
      let w=Math.abs(a-ox),h=Math.abs(b-oy),r=ratio();
      if(r){w=Math.min(Math.max(w,h*r),signX>0?1-ox:ox,(signY>0?1-oy:oy)*r);h=w/r}
      if(w*W*zoom>12&&h*H*zoom>12)box={x:ox+(signX<0?-w:0),y:oy+(signY<0?-h:0),w,h}
    }
    if(!frame)frame=requestAnimationFrame(()=>{frame=0;paint()})
  };
  canvas.onlostpointercapture=canvas.onpointercancel=()=>drag=null;
  select.onchange=()=>{
    const r=ratio();if(!r)return;
    const w=Math.min(box.w,box.h*r),h=w/r;
    box={x:box.x+(box.w-w)/2,y:box.y+(box.h-h)/2,w,h};paint()
  };
  fit();
  window.addEventListener('resize',fit);
  return {
    value(){
      if(box===original)return page.crop||full;
      const c=rotateBox(box,-angle);
      // Quarter turns can introduce tiny negative values at the far edge.
      return {...c,x:clamp(c.x,0,1-c.w),y:clamp(c.y,0,1-c.h)}
    },
    reset(){box={...full};select.value='0';paint()},
    dispose(){
      window.removeEventListener('resize',fit);
      cancelAnimationFrame(frame);
      canvas.width=canvas.height=1;
      img.close()
    }
  };
}
