// Minimal AMQP 0-9-1 over TLS client (no deps). Tests ACLs and publishes forged pointer bodies.
// usage: amqp.mjs USER PWFILE ACTION [arg]
//   ACTION: publish EXCHANGE ROUTINGKEY  (body from env BODY)  | get QUEUE
// Prints only: outcomes, reply codes, counts. Never the password.
import tls from 'node:tls'; import fs from 'node:fs';
const [,, user, pwFile, action, a1, a2] = process.argv;
const pass = fs.readFileSync(pwFile,'utf8').replace(/\n$/,'');
const body = process.env.BIG ? Buffer.alloc(Number(process.env.BIG)*1024*1024, 0x41) : Buffer.from(process.env.BODY ?? '{}');
const ca = fs.readFileSync('/ca/ca.crt');
const sock = tls.connect({host:'rabbitmq',port:5671,ca,servername:'rabbitmq'},()=>{ sock.write(Buffer.from([65,77,81,80,0,0,9,1])); });
sock.setTimeout(8000,()=>{console.log('TIMEOUT');process.exit(3);});
let buf=Buffer.alloc(0);
const outcome=(s)=>{console.log(s); try{sock.end();}catch{} setTimeout(()=>process.exit(0),100);};
function send(type,chan,payload){const h=Buffer.alloc(7);h[0]=type;h.writeUInt16BE(chan,1);h.writeUInt32BE(payload.length,3);sock.write(Buffer.concat([h,payload,Buffer.from([0xCE])]));}
function mArgs(cls,meth,...parts){const b=Buffer.alloc(4);b.writeUInt16BE(cls,0);b.writeUInt16BE(meth,2);return Buffer.concat([b,...parts]);}
const shortstr=s=>{const x=Buffer.from(s);return Buffer.concat([Buffer.from([x.length]),x]);};
const longstr=s=>{const x=Buffer.from(s);const l=Buffer.alloc(4);l.writeUInt32BE(x.length);return Buffer.concat([l,x]);};
function startOk(){const props=Buffer.from([0,0,0,0]);const mech=shortstr('PLAIN');const resp=longstr(Buffer.concat([Buffer.from([0]),Buffer.from(user),Buffer.from([0]),Buffer.from(pass)]));const loc=shortstr('en_US');
  send(1,0,mArgs(10,11,props,mech,resp,loc));}
function tuneOk(){const p=Buffer.alloc(8);p.writeUInt16BE(256,0);p.writeUInt32BE(131072,2);p.writeUInt16BE(0,6);send(1,0,mArgs(10,31,p));
  send(1,0,mArgs(10,40,shortstr('odc'),shortstr(''),Buffer.from([0])));}
function chanOpen(){send(1,1,mArgs(20,10,shortstr('')));}
function doAction(){
  if(action==='publish'){ const ex=a1,rk=a2||'';
    send(1,1,mArgs(60,40,Buffer.from([0,0]),shortstr(ex),shortstr(rk),Buffer.from([0]))); // basic.publish mandatory=0
    const ch=Buffer.alloc(14);ch.writeUInt16BE(60,0);ch.writeUInt16BE(0,2);ch.writeBigUInt64BE(BigInt(body.length),4);ch.writeUInt16BE(0,12); // header, no props
    send(2,1,ch); for(let o=0;o<body.length||o===0&&body.length===0;o+=100000){send(3,1,body.slice(o,o+100000)); if(body.length===0)break;}
    console.log(`published to ${ex}/${rk} len=${body.length} as ${user}`);
    setTimeout(()=>outcome('PUBLISH_OK (no channel error within 2s)'),2000);
  } else if(action==='get'){ send(1,1,mArgs(60,70,Buffer.from([0,0]),shortstr(a1),Buffer.from([1]))); } // basic.get no-ack
}
let stage=0;
sock.on('data',d=>{ buf=Buffer.concat([buf,d]);
  while(buf.length>=7){const type=buf[0],chan=buf.readUInt16BE(1),len=buf.readUInt32BE(3); if(buf.length<7+len+1)break;
    const pl=buf.slice(7,7+len); buf=buf.slice(7+len+1);
    if(type===1){const cls=pl.readUInt16BE(0),meth=pl.readUInt16BE(2);
      if(cls===10&&meth===10){console.error("<-start");startOk();}
      else if(cls===10&&meth===30){console.error("<-tune");tuneOk();}
      else if(cls===10&&meth===41){console.error("<-openok");chanOpen();}
      else if(cls===20&&meth===11)doAction();
      else if(cls===60&&meth===71){console.log('GET_OK: a message was delivered');outcome('READ_ALLOWED');}
      else if(cls===60&&meth===72)outcome('GET_EMPTY: read allowed, queue empty');
      else if(cls===20&&meth===40){const code=pl.readUInt16BE(4);outcome(`CHANNEL_CLOSE code=${code} (403=access-refused => DENIED)`);}
      else if(cls===10&&meth===50){const code=pl.readUInt16BE(4);const tl=pl[6];const txt=pl.slice(7,7+tl).toString();outcome('CONNECTION_CLOSE code='+code+' text='+txt);}
    }
  }
});
sock.on('error',e=>{console.log('SOCK_ERR',e.message.slice(0,60));process.exit(2);});
