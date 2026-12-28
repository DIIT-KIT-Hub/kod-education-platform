import net from 'node:net';
function cmd(c){ return new Promise(res=>{ const s=net.connect(3310,'clamd'); let buf=''; const t=setTimeout(()=>{s.destroy();res('<timeout>');},5000);
  s.on('connect',()=>s.write(c)); s.on('data',d=>buf+=d); s.on('close',()=>{clearTimeout(t);res(buf.trim()||'<empty>');}); s.on('error',e=>{clearTimeout(t);res('ERR '+e.code);}); }); }
for(const c of ['zVERSION\0','zPING\0','zSTATS\0','zSHUTDOWN\0','zRELOAD\0']){
  console.log(JSON.stringify(c.replace(/\0/g,''))+' => '+ JSON.stringify(await cmd(c)));
}
