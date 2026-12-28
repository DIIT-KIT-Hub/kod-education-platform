// S4 processing-service probe: mutual-TLS gate + hostile files. Run inside a container on the proc network.
// Node built-ins only (http2, tls, zlib, fs). Certs read from /state (mounted ro). Nothing printed but lengths/status.
import http2 from 'node:http2';
import fs from 'node:fs';
import zlib from 'node:zlib';

const CA = fs.readFileSync('/state/ca/ca.crt');
const AUTH = 'https://processing:8443';
function certOf(n){ return { cert: fs.readFileSync(`/state/tls/${n}.crt`), key: fs.readFileSync(`/state/tls/${n}.key`) }; }

function req(clientCertName, method, path, headers, body){
  return new Promise((resolve)=>{
    const opts = { ca: CA, servername: 'processing', ALPNProtocols:['h2'] };
    if (clientCertName){ const c = certOf(clientCertName); opts.cert=c.cert; opts.key=c.key; }
    let settled=false; const done=(o)=>{ if(!settled){settled=true;resolve(o);} };
    const client = http2.connect(AUTH, opts);
    client.on('error', e=>done({err:`connect:${e.code||e.message}`}));
    const t=setTimeout(()=>{ try{client.destroy();}catch{} done({err:'timeout'}); }, 30000);
    client.on('connect', ()=>{
      const h = { ':method':method, ':path':path, ...(headers||{}) };
      if (body) h['content-length'] = String(body.length);
      let st; let len=0; let outcome=null;
      const s = client.request(h);
      s.on('response', hdrs=>{ st=hdrs[':status']; outcome=hdrs['odc-outcome']||hdrs['ODC-Outcome']; });
      s.on('data', d=>{ len+=d.length; });
      s.on('end', ()=>{ clearTimeout(t); try{client.close();}catch{} done({status:st, outcome, bytes:len}); });
      s.on('error', e=>{ clearTimeout(t); done({err:`stream:${e.code||e.message}`}); });
      if(body) s.end(body); else s.end();
    });
  });
}

function crc32(buf){ let c=~0; for(let i=0;i<buf.length;i++){ c^=buf[i]; for(let k=0;k<8;k++) c = (c>>>1)^(0xEDB88320 & -(c&1)); } return (~c)>>>0; }
function chunk(type, data){ const tb=Buffer.from(type,'ascii'); const len=Buffer.alloc(4); len.writeUInt32BE(data.length); const body=Buffer.concat([tb,data]); const crc=Buffer.alloc(4); crc.writeUInt32BE(crc32(body)); return Buffer.concat([len,body,crc]); }
function bigPng(w,h){ // 8-bit grayscale, all-zero scanlines -> deflates tiny, decodes to w*h px
  const sig=Buffer.from([137,80,78,71,13,10,26,10]);
  const ihdr=Buffer.alloc(13); ihdr.writeUInt32BE(w,0); ihdr.writeUInt32BE(h,4); ihdr[8]=8; ihdr[9]=0; // bitdepth8 grayscale
  const raw=Buffer.alloc(h*(w+1),0); const idat=zlib.deflateSync(raw,{level:9});
  return Buffer.concat([sig, chunk('IHDR',ihdr), chunk('IDAT',idat), chunk('IEND',Buffer.alloc(0))]);
}
function tinyDocxWithExternal(){ // minimal OOXML zip with an external relationship target (should not be fetched)
  // Build a tiny ZIP by hand is heavy; use zlib raw deflate inside a store zip. Keep it minimal & STORED.
  function zip(entries){ const parts=[]; const central=[]; let off=0;
    for(const [name,data] of entries){ const nb=Buffer.from(name); const crc=crc32(data);
      const lh=Buffer.alloc(30); lh.writeUInt32LE(0x04034b50,0); lh.writeUInt16LE(20,4); lh.writeUInt16LE(0,6); lh.writeUInt16LE(0,8);
      lh.writeUInt16LE(0,10); lh.writeUInt16LE(0,12); lh.writeUInt32LE(crc,14); lh.writeUInt32LE(data.length,18); lh.writeUInt32LE(data.length,22); lh.writeUInt16LE(nb.length,26); lh.writeUInt16LE(0,28);
      parts.push(lh,nb,data);
      const ch=Buffer.alloc(46); ch.writeUInt32LE(0x02014b50,0); ch.writeUInt16LE(20,4); ch.writeUInt16LE(20,6); ch.writeUInt16LE(0,8); ch.writeUInt16LE(0,10); ch.writeUInt16LE(0,12); ch.writeUInt16LE(0,14);
      ch.writeUInt32LE(crc,16); ch.writeUInt32LE(data.length,20); ch.writeUInt32LE(data.length,24); ch.writeUInt16LE(nb.length,28); ch.writeUInt32LE(off,42);
      central.push(ch,nb); off+=lh.length+nb.length+data.length; }
    const cstart=off; let csize=0; for(const c of central) csize+=c.length;
    const eocd=Buffer.alloc(22); eocd.writeUInt32LE(0x06054b50,0); eocd.writeUInt16LE(entries.length,8); eocd.writeUInt16LE(entries.length,10); eocd.writeUInt32LE(csize,12); eocd.writeUInt32LE(cstart,16);
    return Buffer.concat([...parts,...central,eocd]); }
  const ct=Buffer.from('<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>');
  const rels=Buffer.from('<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>');
  const doc=Buffer.from('<?xml version="1.0"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>S4 test</w:t></w:r></w:p></w:body></w:document>');
  return zip([['[Content_Types].xml',ct],['_rels/.rels',rels],['word/document.xml',doc]]);
}

const results=[];
async function t(label,p){ const r=await p; results.push([label, JSON.stringify(r)]); }

await t('mTLS: NO client cert, GET /health/live', req(null,'GET','/health/live'));
await t('mTLS: wrong-CN cert (opensearch-admin), GET /health/live', req('opensearch-admin','GET','/health/live'));
await t('mTLS: valid odc-web cert, GET /health/live', req('web','GET','/health/live'));
await t('mTLS: valid odc-worker cert, GET /health/live', req('worker','GET','/health/live'));

// hostile inputs (valid web cert)
await t('oversize image 26MB (expect 413)', req('web','POST','/v1/images',{'odc-image-kind':'avatar'}, Buffer.alloc(26*1024*1024)));
await t('not-an-image small text (expect 422 not-an-image)', req('web','POST','/v1/images',{'odc-image-kind':'avatar'}, Buffer.from('this is not an image')));
await t('pixel-bomb PNG 6000x6000 grayscale (expect 422 too-complex)', req('web','POST','/v1/images',{'odc-image-kind':'news'}, bigPng(6000,6000)));
await t('pixel-bomb PNG 9000x9000 (expect 422 too-complex)', req('web','POST','/v1/images',{'odc-image-kind':'news'}, bigPng(9000,9000)));
await t('docx-with-rels -> pdf (observe outcome)', req('web','POST','/v1/conversions/docx-to-pdf',{}, tinyDocxWithExternal()));
await t('conversions: text disguised as docx (expect 422 failed)', req('web','POST','/v1/conversions/docx-to-pdf',{}, Buffer.from('plain text not a zip')));
await t('recognitions: tiny text body, ODC-Max-Pages 99999 (observe)', req('worker','POST','/v1/recognitions',{'odc-max-pages':'99999'}, Buffer.from('not an image')));
await t('wrong method on health (POST)', req('web','POST','/health/live'));
await t('unknown path /v1/evil', req('web','POST','/v1/evil',{}, Buffer.from('x')));

for(const [l,r] of results) console.log(`${l}  =>  ${r}`);
