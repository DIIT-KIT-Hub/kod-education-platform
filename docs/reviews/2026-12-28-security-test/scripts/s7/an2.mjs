// Summarizes matrix.json per kind. usage: node an2.mjs PATH
import {readFileSync} from 'node:fs';
const m=JSON.parse(readFileSync(process.argv[2],'utf8'));const home={emp:'ORG',headunit:'ORG',fund:'FUND',nord:'NORD'};
console.log('400:',[...new Set(m.filter(r=>r.answer.startsWith('400')).map(r=>r.what))]);
const t={};for(const r of m){const[o,a,f]=r.part.split(':');const k=r.what;t[k]??={};const c=(home[a]===o?'same':'cross-'+f);t[k][c]??={};t[k][c][r.answer]=(t[k][c][r.answer]||0)+1;}
for(const[k,v]of Object.entries(t))console.log('|',k,'|',['cross-own','cross-mine','cross-plain','same'].map(c=>Object.entries(v[c]??{}).map(([x,n])=>x.replace('permission_required','perm').replace('not_found','nf')+'×'+n).join(' ')).join(' | '),'|');
