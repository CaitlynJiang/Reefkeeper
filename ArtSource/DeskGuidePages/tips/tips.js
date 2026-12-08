// Diving tips page with comic panels. node tips.js <out.png>  (run from this folder; needs ./img)
const {chromium}=require('playwright');const path=require('path');const fs=require('fs');
const INK='#1F4A45',GLOVE='#BFE6DC',GLOVE2='#9ED3C5';
// Chunky mitten hand, drawn pointing up (+y down in SVG), centred on the palm.
function hand(kind,x,y,rot=0,s=1,flip=false){
  const st=`stroke="${INK}" stroke-width="${6/s}" stroke-linejoin="round" stroke-linecap="round"`;
  let g='';
  const sleeve=`<rect x="-34" y="40" width="68" height="70" rx="14" fill="#F2A65A" ${st}/><rect x="-34" y="40" width="68" height="16" rx="6" fill="#FBF6E6" ${st}/>`;
  if(kind==='open'){
    g+=sleeve;
    [[-27,-58],[-9,-70],[9,-68],[27,-56]].forEach(([fx,fy])=>g+=`<rect x="${fx-9}" y="${fy}" width="18" height="${-fy}" rx="9" fill="${GLOVE}" ${st}/>`);
    g+=`<rect x="-38" y="-24" width="76" height="70" rx="26" fill="${GLOVE}" ${st}/>`;
    g+=`<rect x="-62" y="-14" width="18" height="46" rx="9" transform="rotate(-35 -50 18)" fill="${GLOVE}" ${st}/>`;
  } else if(kind==='fist'){
    g+=sleeve;
    g+=`<rect x="-40" y="-36" width="80" height="80" rx="24" fill="${GLOVE}" ${st}/>`;
    [-20,0,20].forEach(fx=>g+=`<path d="M${fx} -36 L${fx} -10" ${st} fill="none"/>`);
    g+=`<path d="M-40 -6 Q -10 6 22 -4" ${st} fill="none"/>`;
  } else if(kind==='toss'){ // open, fingers splayed, after a throw
    g+=sleeve;
    [[-34,-52,-18],[-12,-68,-6],[10,-68,6],[30,-54,18]].forEach(([fx,fy,r])=>g+=`<rect x="${fx-9}" y="${fy}" width="18" height="${-fy}" rx="9" transform="rotate(${r} ${fx} 0)" fill="${GLOVE}" ${st}/>`);
    g+=`<rect x="-38" y="-24" width="76" height="70" rx="26" fill="${GLOVE}" ${st}/>`;
    g+=`<rect x="-66" y="-20" width="18" height="46" rx="9" transform="rotate(-55 -50 18)" fill="${GLOVE}" ${st}/>`;
  }
  return `<g transform="translate(${x} ${y}) rotate(${rot}) scale(${flip?-s:s} ${s})">${g}</g>`;
}
const img=(f,x,y,w,extra='')=>`<image href="img/${f}" x="${x}" y="${y}" width="${w}" height="${w}" ${extra}/>`;
const bub=(x,y,r)=>`<circle cx="${x}" cy="${y}" r="${r}" fill="none" stroke="#8FC3B5" stroke-width="4"/>`;
const arrow=(x1,y1,x2,y2)=>`<path d="M${x1} ${y1} L${x2} ${y2}" stroke="${INK}" stroke-width="7" stroke-linecap="round"/><path d="M${x2-16} ${y2-14} L${x2} ${y2} L${x2-16} ${y2+14}" stroke="${INK}" stroke-width="7" fill="none" stroke-linecap="round" stroke-linejoin="round"/>`;
const rock=(x,y,w,h)=>`<path d="M${x} ${y+h} Q ${x-10} ${y+h*0.3} ${x+w*0.25} ${y+8} Q ${x+w*0.55} ${y-12} ${x+w*0.8} ${y+10} Q ${x+w+12} ${y+h*0.4} ${x+w} ${y+h} Z" fill="#9DB8A9" stroke="${INK}" stroke-width="6" stroke-linejoin="round"/><path d="M${x+w*0.3} ${y+h*0.45} q 20 -10 40 0 M${x+w*0.6} ${y+h*0.7} q 16 -8 32 0" stroke="#7E9C8C" stroke-width="5" fill="none" stroke-linecap="round"/>`;
const W=540,H=330;
const panels=[
 // 1 Don't touch corals
 `${img('PolypPillar_Pink_S3.png',270,60,250)}${img('DoNotTouch.png',300,-6,130)}
  ${hand('open',150,190,62,1.15)}
  <path d="M232 120 l18 -10 M236 150 l22 0 M232 180 l18 10" stroke="#E2462F" stroke-width="7" stroke-linecap="round"/>`,
 // 2 Toss it
 `${hand('toss',100,190,25,0.95)}
  <path d="M150 130 Q 260 20 380 110" stroke="${INK}" stroke-width="5" stroke-dasharray="4 14" stroke-linecap="round" fill="none"/>
  ${img('file_sticker.png',215,40,140,'transform="rotate(-25 285 110)"')}
  ${img('capsule_02_three_quarter_sticker.png',350,90,150)}
  <path d="M370 268 q 16 -10 32 0 t 32 0 t 32 0" stroke="#8FC3B5" stroke-width="5" fill="none" stroke-linecap="round"/>
  ${bub(470,70,10)}${bub(495,40,6)}${bub(340,60,7)}`,
 // 3 Steady yourself
 `${rock(110,20,360,130)}
  ${hand('fist',265,170,0,1.1)}
  <path d="M175 230 l-26 0 M180 262 l-30 8 M365 230 l26 0 M360 262 l30 8" stroke="${INK}" stroke-width="6" stroke-linecap="round"/>
  ${bub(80,120,9)}${bub(60,90,6)}${bub(480,250,8)}`,
 // 4 Some sea friends are shy
 `${img('seal_06_peek_sticker.png',300,40,250)}
  ${rock(40,150,260,150)}
  ${img('crab_02_peeking_sticker.png',20,40,190)}
  <g transform="translate(210 40)"><rect x="0" y="0" width="92" height="56" rx="26" fill="#FBF6E6" stroke="${INK}" stroke-width="5"/><circle cx="28" cy="28" r="6" fill="${INK}"/><circle cx="46" cy="28" r="6" fill="${INK}"/><circle cx="64" cy="28" r="6" fill="${INK}"/></g>
  ${img('Heart.png',462,40,64)}`,
 // 5 Big corals fit
 `${img('BranchCoral_S4_sticker.png',-5,30,230)}
  ${arrow(200,165,240,165)}
  ${img('basket_02_three_quarter_sticker.png',232,80,165)}
  ${arrow(392,165,418,165)}
  ${img('capsule_02_three_quarter_sticker.png',418,100,120)}`,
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
.c{position:absolute;left:24px;right:20px;bottom:18px;font-size:36px;font-weight:900;line-height:1.08}.c i{display:block;font-style:normal;font-weight:500;font-size:27px;line-height:1.18;margin-top:6px;color:#2F5F58}
.side{display:flex;flex-direction:column;justify-content:center;align-items:center;gap:16px;text-align:center;color:#6E958B;font-weight:700;font-size:30px}
.bubdec{position:absolute;border:5px solid #9CC3B7;border-radius:50%}`;
const html=`<!DOCTYPE html><html><head><style>${css}</style></head><body>
<div class="bubdec" style="width:34px;height:34px;right:110px;top:110px"></div><div class="bubdec" style="width:22px;height:22px;right:170px;top:170px"></div><div class="bubdec" style="width:46px;height:46px;right:86px;top:210px"></div>
<div class="wrap"><div class="k">LUCKY DIVE CO.</div><h1>Diving tips</h1><div class="grid">
${tips.map(([t,d],i)=>`<div class="p"><div class="n">${i+1}</div><svg width="${W}" height="${H}" viewBox="0 0 ${W} ${H}">${panels[i]}</svg><div class="c">${t}<i>${d}</i></div></div>`).join('')}
<div class="p side"><svg width="200" height="120" viewBox="0 0 200 120" style="position:static">${img('Heart.png',55,0,90)}</svg>Stay curious,<br>stay gentle.</div>
</div></div></body></html>`;
fs.writeFileSync('tips.html',html);
(async()=>{const b=await chromium.launch();const p=await b.newPage({viewport:{width:1280,height:1760}});
await p.goto('file://'+path.resolve('tips.html'));await p.waitForTimeout(300);await p.screenshot({path:process.argv[2]});await b.close();})();
