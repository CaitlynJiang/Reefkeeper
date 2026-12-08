const css = `
*{box-sizing:border-box;margin:0}
body{width:1280px;height:1760px;background:#ECF0E8;font-family:Inter,sans-serif;color:#1F4A45;position:relative;overflow:hidden}
.k{font-size:34px;font-weight:700;letter-spacing:6px;color:#D9663A;text-transform:uppercase}
h1{font-family:'Inter Display',Inter;font-weight:900;font-size:150px;line-height:1;margin-top:14px;color:#1F4A45}
.wrap{position:absolute;inset:80px 90px}
.draft{position:absolute;right:90px;bottom:60px;font-size:30px;color:#8FA9A2;font-weight:600}
.row{display:flex;align-items:center;gap:44px;margin-top:62px}
.ic{flex:none;width:190px;height:190px;border-radius:50%;background:#FBF6E6;border:6px solid #1F4A45;display:flex;align-items:center;justify-content:center;font-size:36px;font-weight:800;color:#2E8F75;text-align:center;line-height:1.1}
.t b{display:block;font-size:64px;font-weight:900}
.t span{display:block;font-size:44px;font-weight:500;line-height:1.25;margin-top:6px;color:#2F5F58}
.grid{display:grid;grid-template-columns:1fr 1fr;gap:32px;margin-top:44px}
.p{height:420px;border:6px dashed #7FB3A3;border-radius:36px;background:#F4F6EF;position:relative;padding:36px}
.n{width:70px;height:70px;border-radius:50%;background:#FBF6E6;border:5px solid #1F4A45;font-size:40px;font-weight:900;display:flex;align-items:center;justify-content:center}
.c{position:absolute;left:30px;right:30px;bottom:28px;font-size:40px;font-weight:900;line-height:1.1}.c i{display:block;font-style:normal;font-weight:500;font-size:30px;line-height:1.2;margin-top:8px;color:#2F5F58}
.s{position:absolute;left:36px;right:36px;top:60px;text-align:center;font-size:30px;font-weight:600;color:#8FA9A2}
.bub{position:absolute;border:5px solid #9CC3B7;border-radius:50%}
`;
const bubbles = `<div class="bub" style="width:34px;height:34px;right:120px;top:120px"></div><div class="bub" style="width:22px;height:22px;right:180px;top:180px"></div><div class="bub" style="width:46px;height:46px;right:96px;top:220px"></div>`;
const controls = [
 ['PINCH','Pinch','Pinch to use tools, pick things up, and confirm.'],
 ['GRAB','Grab','Grab to hold onto surfaces and the Reef Cruiser.'],
 ['SWIM','Swim','Push the water with your hands to swim.'],
 ['BOOST','Speed up','Reach both hands forward to speed ahead.'],
];
const tips = [
 ['1',"Corals don't like being touched.","Look with your eyes, not your hands!"],
 ['2','Toss it!','Things you throw drift a short way, then float in place.'],
 ['3','Steady yourself.','Grab onto a surface to stay still while you work.'],
 ['4','Some sea friends are shy.','Move slowly and they might come say hi.'],
 ['5','Even big corals fit!','Drop any coral into the basket and it packs into a capsule.'],
];
module.exports = {
 Guide_Controls: `<style>${css}</style>${bubbles}<div class="wrap"><div class="k">Lucky Dive Co.</div><h1>Controls</h1>
  ${controls.map(([i,b,s])=>`<div class="row"><div class="ic">${i}</div><div class="t"><b>${b}</b><span>${s}</span></div></div>`).join('')}
  </div><div class="draft">draft · hand art coming</div>`,
 Guide_DivingTips: `<style>${css}</style>${bubbles}<div class="wrap"><div class="k">Lucky Dive Co.</div><h1>Diving tips</h1>
  <div class="grid">${tips.map(([n,c,d])=>`<div class="p"><div class="n">${n}</div><div class="s">comic</div><div class="c">${c}<i>${d}</i></div></div>`).join('')}</div>
  </div><div class="draft">draft · comics coming</div>`,
};
