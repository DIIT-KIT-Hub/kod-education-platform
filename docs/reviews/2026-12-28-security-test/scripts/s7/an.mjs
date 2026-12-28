import {readFileSync} from 'node:fs';
const m=JSON.parse(readFileSync('C:/Users/USER/AppData/Local/Temp/claude/s/952842406238/scratchpad/matrix.json','utf8'));
const home={emp:'ORG',headunit:'ORG',fund:'FUND',nord:'NORD'};
// cross-org: attacker's home != object's owning org. A 200 there is a real leak.
const cross=m.filter(r=>{const[own,att]=r.part.split(':');return home[att]!==own;});
const served=cross.filter(r=>/^(200|201|202|204)/.test(r.answer)||r.note==='SERVED'||r.note==='LEAK');
console.log('cross-org requests:',cross.length,'  served/leaked:',served.length);
for(const r of served) console.log('  LEAK',r.part,r.what,r.answer,r.note);
// same-org served (S6 territory, note only unusual)
const same=m.filter(r=>{const[own,att]=r.part.split(':');return home[att]===own;});
const sserved=same.filter(r=>/^(200|201|202|204)/.test(r.answer));
console.log('\nsame-org served (member reads own-org object; not S7 cross-org):',sserved.length);
const byWhat={};for(const r of sserved){byWhat[r.what]=(byWhat[r.what]||new Set());byWhat[r.what].add(r.part.split(':')[1]);}
for(const[w,s]of Object.entries(byWhat))console.log('  ',w,[...s].join(','));
// distribution of cross-org refusal codes
const codes={};for(const r of cross)codes[r.answer.replace(/:.*/,'')+(r.answer.includes(':')?':'+r.answer.split(':')[1]:'')]=(codes[r.answer.replace(/^(\d+).*/,'$1')]||0);
const cc={};for(const r of cross){const k=r.answer;cc[k]=(cc[k]||0)+1;}
console.log('\ncross-org answer codes:',JSON.stringify(cc));
