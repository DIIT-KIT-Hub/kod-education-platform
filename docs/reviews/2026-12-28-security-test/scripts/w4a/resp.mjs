// Minimal RESP-over-TLS client. Reads a StackExchange.Redis connstr from a file, runs probe commands, prints replies.
// Never prints the password. usage: resp.mjs CONNSTR_FILE
import tls from 'node:tls'; import fs from 'node:fs';
const cs = fs.readFileSync(process.argv[2],'utf8').trim();
// parse: host:port,user=..,password=..,ssl=True,...
const parts = cs.split(',');
const [host,port] = parts[0].split(':');
const kv = Object.fromEntries(parts.slice(1).map(p=>{const i=p.indexOf('=');return [p.slice(0,i).trim().toLowerCase(),p.slice(i+1)];}));
const user = kv.user||kv.username||'default'; const pass = kv.password||'';
const ca = fs.readFileSync('/ca/ca.crt');
const cmds = [
  ['AUTH', user, pass],
  ['ACL','WHOAMI'],
  ['PUBLISH','odc:probe','hello'],
  ['PUBLISH','evil:probe','hello'],
  ['GET','somekey'],
  ['SET','somekey','x'],
  ['CONFIG','GET','maxmemory'],
  ['KEYS','*'],
  ['FLUSHALL'],
  ['CONFIG','SET','maxmemory','0'],
  ['SCRIPT','LOAD','return 1'],
];
let i=0, pending='';
const enc = a => '*'+a.length+'\r\n'+a.map(x=>'$'+Buffer.byteLength(x)+'\r\n'+x+'\r\n').join('');
const sock = tls.connect({host,port:Number(port||6379),ca,servername:host},()=>{ next(); });
sock.setTimeout(8000,()=>{console.log('TIMEOUT');process.exit(0);});
function label(c){ if(c[0]==='AUTH')return 'AUTH '+user; return c.join(' '); }
function next(){ if(i>=cmds.length){sock.end();return;} sock.write(enc(cmds[i])); }
sock.on('data',d=>{ pending+=d.toString('latin1');
  // read one reply (line-based; good enough for these simple replies)
  let nl;
  while((nl=pending.indexOf('\r\n'))>=0){
    const line=pending.slice(0,nl); pending=pending.slice(nl+2);
    const c=cmds[i];
    if(line[0]==='$'){ const n=Number(line.slice(1)); if(n>=0){ /* value follows */ const v=pending.slice(0,n); pending=pending.slice(n+2); console.log(label(c)+' => '+(JSON.stringify(v))); } else console.log(label(c)+' => (nil)'); }
    else console.log(label(c)+' => '+line);
    if(c[0]==='SUBSCRIBE'){ /* subscribe returns a 3-elem array; skip extra lines */ }
    i++; next(); break;
  }
});
sock.on('error',e=>{console.log('ERR',e.message.slice(0,60));process.exit(0);});
