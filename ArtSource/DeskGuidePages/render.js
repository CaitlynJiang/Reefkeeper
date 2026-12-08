const {chromium}=require('playwright');const pages=require(process.argv[2]);const out=process.argv[3];
(async()=>{const b=await chromium.launch();const p=await b.newPage({viewport:{width:1280,height:1760}});
for(const [k,h] of Object.entries(pages)){await p.setContent('<!DOCTYPE html><html><body>'+h+'</body></html>');await p.screenshot({path:out+'/'+k+'.png'});}
await b.close();})();
