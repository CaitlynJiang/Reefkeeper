// Diving tips page with comic panels. node tips.js <out.png>  (run from this folder; needs ./img)
const {chromium}=require('playwright');const path=require('path');const fs=require('fs');
const INK='#1F4A45',GLOVE='#BFE6DC',GLOVE2='#9ED3C5';
// Ghost hand: one translucent glowing silhouette, wrist fades out. Drawn pointing up, centred on the palm.
function hand(kind,x,y,rot=0,s=1,flip=false){
  const id='g'+Math.random().toString(36).slice(2,8);
  const f='fill="#fff"';let g='',lines='';
  const wrist=`<rect x="-28" y="20" width="56" height="84" rx="22" ${f}/>`;
  if(kind==='open'){
    g+=wrist;
    [[-27,-58],[-9,-70],[9,-68],[27,-56]].forEach(([fx,fy])=>g+=`<rect x="${fx-8}" y="${fy}" width="16" height="${-fy+10}" rx="8" ${f}/>`);
    g+=`<rect x="-36" y="-22" width="72" height="64" rx="26" ${f}/>`;
    g+=`<rect x="-50" y="-6" width="16" height="46" rx="8" transform="rotate(-35 -42 18)" ${f}/>`;
  } else if(kind==='fist'){
    g+=wrist;
    g+=`<rect x="-38" y="-34" width="76" height="76" rx="26" ${f}/>`;
    lines=[-19,0,19].map(fx=>`<path d="M${fx} -30 L${fx} -12"/>`).join('')+`<path d="M-34 -2 Q -10 8 18 -2"/>`;
  } else if(kind==='toss'){
    g+=wrist;
    [[-34,-52,-18],[-12,-68,-6],[10,-68,6],[30,-54,18]].forEach(([fx,fy,r])=>g+=`<rect x="${fx-8}" y="${fy}" width="16" height="${-fy+10}" rx="8" transform="rotate(${r} ${fx} 0)" ${f}/>`);
    g+=`<rect x="-36" y="-22" width="72" height="64" rx="26" ${f}/>`;
    g+=`<rect x="-52" y="-10" width="16" height="46" rx="8" transform="rotate(-55 -44 18)" ${f}/>`;
  }
  const defs=`<defs>
   <linearGradient id="${id}w" x1="0" y1="0" x2="0" y2="1"><stop offset=".55" stop-color="#fff"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></linearGradient>
   <mask id="${id}m" maskContentUnits="userSpaceOnUse"><rect x="-120" y="-110" width="240" height="220" fill="url(#${id}w)"/></mask>
   <filter id="${id}f" x="-40%" y="-40%" width="180%" height="180%">
    <feMorphology in="SourceAlpha" operator="dilate" radius="${3/s}" result="d"/>
    <feComposite in="d" in2="SourceAlpha" operator="out" result="ring"/>
    <feFlood flood-color="#FFFFFF"/><feComposite in2="ring" operator="in" result="outline"/>
    <feGaussianBlur in="d" stdDeviation="${7/s}" result="gb"/><feFlood flood-color="#6FD3E8" flood-opacity=".75"/><feComposite in2="gb" operator="in" result="glow"/>
    <feFlood flood-color="#CDF3FA" flood-opacity=".62"/><feComposite in2="SourceAlpha" operator="in" result="body"/>
    <feMerge><feMergeNode in="glow"/><feMergeNode in="body"/><feMergeNode in="outline"/></feMerge></filter></defs>`;
  return `${defs}<g transform="translate(${x} ${y}) rotate(${rot}) scale(${flip?-s:s} ${s})"><g mask="url(#${id}m)"><g filter="url(#${id}f)">${g}</g>
   <g stroke="#fff" stroke-opacity=".9" stroke-width="${4/s}" stroke-linecap="round" fill="none">${lines}</g></g></g>`;
}
const img=(f,x,y,w,extra='')=>`<image href="img/${f}" x="${x}" y="${y}" width="${w}" height="${w}" ${extra}/>`;
const bub=(x,y,r)=>`<circle cx="${x}" cy="${y}" r="${r}" fill="none" stroke="#8FC3B5" stroke-width="4"/>`;
const SOFT='#86B5AA';
const ARW='#4F8579';
const arrow=(x1,y1,x2,y2)=>`<path d="M${x1} ${y1} L${x2} ${y2}" stroke="${ARW}" stroke-width="6" stroke-linecap="round"/><path d="M${x2-13} ${y2-12} L${x2} ${y2} L${x2-13} ${y2+12}" stroke="${ARW}" stroke-width="6" fill="none" stroke-linecap="round" stroke-linejoin="round"/>`;
const rock=(x,y,w,h)=>`<path d="M${x} ${y+h} Q ${x-10} ${y+h*0.3} ${x+w*0.25} ${y+8} Q ${x+w*0.55} ${y-12} ${x+w*0.8} ${y+10} Q ${x+w+12} ${y+h*0.4} ${x+w} ${y+h} Z" fill="#9DB8A9" stroke="${INK}" stroke-width="6" stroke-linejoin="round"/><path d="M${x+w*0.3} ${y+h*0.45} q 20 -10 40 0 M${x+w*0.6} ${y+h*0.7} q 16 -8 32 0" stroke="#7E9C8C" stroke-width="5" fill="none" stroke-linecap="round"/>`;
const W=540,H=330;
const himg=(f,x,y,w,rot=0,flip=false)=>`<g transform="translate(${x+w/2} ${y+w/2}) rotate(${rot}) scale(${flip?-1:1} 1)"><image href="img/${f}" x="${-w/2}" y="${-w/2}" width="${w}" height="${w}" filter="url(#handpop)"/><image href="img/${f}" x="${-w/2}" y="${-w/2}" width="${w}" height="${w}" opacity=".55"/></g>`;
// Hands: translucent ghost glove read too faint on the pale page in-game, so give it a dark-teal rim and soft shadow.
const HANDDEFS=`<defs><filter id="handpop" x="-20%" y="-20%" width="140%" height="140%">
 <feMorphology in="SourceAlpha" operator="dilate" radius="3" result="d"/><feFlood flood-color="#2F6E66"/><feComposite in2="d" operator="in" result="rim"/>
 <feGaussianBlur in="SourceAlpha" stdDeviation="8" result="b"/><feOffset dy="6" result="bo"/><feFlood flood-color="#1F4A45" flood-opacity=".35"/><feComposite in2="bo" operator="in" result="sh"/>
 <feComponentTransfer in="SourceGraphic" result="solid"><feFuncA type="linear" slope="2.2"/></feComponentTransfer>
 <feMerge><feMergeNode in="sh"/><feMergeNode in="rim"/><feMergeNode in="solid"/></feMerge></filter></defs>`;
const CAP='capsule_05_three_quarter_saturated_sticker.png';
const panels=[
 // 1 Don't touch corals
 `${img('PolypPillar_Pink_S3.png',280,60,240)}${img('DoNotTouch.png',310,-4,120)}
  ${himg('mint_open_palm_tilt_raw.png',20,40,260,70)}
  <path d="M262 125 l14 -8 M265 150 l17 0 M262 175 l14 8" stroke="#E2462F" stroke-width="4.5" stroke-linecap="round"/>`,
 // 2 Toss it
 `${himg('mint_open_palm_raw.png',-10,40,250,-20)}
  <path d="M170 120 Q 270 20 390 105" stroke="${SOFT}" stroke-width="3.5" stroke-dasharray="3 12" stroke-linecap="round" fill="none"/>
  ${img('file_sticker.png',225,30,130,'transform="rotate(-25 290 95)"')}
  ${img(CAP,355,85,150)}
  <path d="M378 262 q 14 -9 28 0 t 28 0 t 28 0" stroke="${SOFT}" stroke-width="3.5" fill="none" stroke-linecap="round"/>
  ${bub(470,70,10)}${bub(495,40,6)}${bub(340,60,7)}`,
 // 3 Steady yourself: grip the coral tree branch
 `${img('arch_07_top_crop_sticker.png',40,-60,460)}
  ${himg('mint_fist_grab_raw.png',190,70,230,0)}
  <path d="M175 250 l-22 0 M180 280 l-24 6 M360 250 l22 0 M355 280 l24 6" stroke="${SOFT}" stroke-width="4" stroke-linecap="round"/>
  ${bub(60,250,9)}${bub(40,220,6)}${bub(480,260,8)}`,
 // 4 Some sea friends are shy
 `${img('seal_06_peek_sticker.png',300,40,250)}
  ${img('crab_02_peeking_sticker.png',50,50,180)}
  ${img('rock_01_flat_top_sticker.png',30,140,230)}
  <g transform="translate(215 40)"><rect x="0" y="0" width="86" height="50" rx="24" fill="#FFFFFF" stroke="${SOFT}" stroke-width="3"/><circle cx="27" cy="25" r="5" fill="${SOFT}"/><circle cx="43" cy="25" r="5" fill="${SOFT}"/><circle cx="59" cy="25" r="5" fill="${SOFT}"/></g>
  ${img('Heart.png',462,40,64)}`,
 // 5 Big corals fit
 `${img('BranchCoral_S4_sticker.png',-5,30,230)}
  ${arrow(200,165,240,165)}
  ${img('basket_02_three_quarter_sticker.png',232,80,165)}
  ${arrow(392,165,418,165)}
  ${img(CAP,412,95,128)}`,
];
const tips=[
 ["Corals don't like being touched.","Look with your eyes, not your hands!"],
 ['Toss it!','Things you throw drift a short way, then float in place.'],
 ['Steady yourself.','Grab onto a surface to stay still while you work.'],
 ['Some sea friends are shy.','Move slowly and they might come say hi.'],
 ['Even big corals fit!','Drop any coral into the basket and it packs into a capsule.'],
];
const css=`*{box-sizing:border-box;margin:0}body{width:1280px;height:1760px;background:#ECF0E8;font-family:Inter,sans-serif;color:${INK};position:relative;overflow:hidden}
.k{font-size:34px;font-weight:700;letter-spacing:6px;color:#D9663A}h1{font-family:'Inter Display',Inter;font-weight:900;font-size:130px;line-height:1;margin-top:10px}
.wrap{position:absolute;inset:70px 80px}.grid{display:grid;grid-template-columns:1fr 1fr;gap:30px 30px;margin-top:36px}
.p{height:452px;border:5px solid #9CC3B7;border-radius:34px;background:#F7F8F2;position:relative;overflow:hidden}
.p svg{position:absolute;left:0;top:0}.n{position:absolute;left:18px;top:16px;width:56px;height:56px;border-radius:50%;background:#FBF6E6;border:5px solid ${INK};font-size:30px;font-weight:900;display:flex;align-items:center;justify-content:center;z-index:2}
.c{position:absolute;left:22px;right:18px;bottom:16px;font-size:38px;font-weight:900;line-height:1.05}.c i{display:block;font-style:normal;font-weight:600;font-size:34px;line-height:1.12;margin-top:6px;color:#2A5650}
.side{display:flex;flex-direction:column;justify-content:center;align-items:center;gap:16px;text-align:center;color:#1F4A45;font-weight:800;font-size:40px}
.bubdec{position:absolute;border:5px solid #9CC3B7;border-radius:50%}`;
const html=`<!DOCTYPE html><html><head><style>${css}</style></head><body>
<div class="bubdec" style="width:34px;height:34px;right:110px;top:110px"></div><div class="bubdec" style="width:22px;height:22px;right:170px;top:170px"></div><div class="bubdec" style="width:46px;height:46px;right:86px;top:210px"></div>
<div class="wrap"><div class="k">LUCKY DIVE CO.</div><h1>Diving tips</h1><div class="grid">
${tips.map(([t,d],i)=>`<div class="p"><div class="n">${i+1}</div><svg width="${W}" height="${H}" viewBox="0 0 ${W} ${H}">${HANDDEFS}<g transform="translate(40 4) scale(.84)">${panels[i]}</g></svg><div class="c">${t}<i>${d}</i></div></div>`).join('')}
<div class="p side"><svg width="200" height="120" viewBox="0 0 200 120" style="position:static">${img('Heart.png',55,0,90)}</svg>Stay curious,<br>stay gentle.</div>
</div></div></body></html>`;
fs.writeFileSync('tips.html',html);
(async()=>{const b=await chromium.launch();const p=await b.newPage({viewport:{width:1280,height:1760}});
await p.goto('file://'+path.resolve('tips.html'));await p.waitForTimeout(300);await p.screenshot({path:process.argv[2]});await b.close();})();
