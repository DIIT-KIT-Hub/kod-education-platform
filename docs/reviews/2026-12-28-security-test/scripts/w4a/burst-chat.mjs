// Posts N chat messages from a sender to a recipient in a one-to-one chat (each -> ChatMessagesPosted event).
// usage: burst-chat.mjs SENDER RECIPIENT ORG N
import { World } from '/tool/lib/world.mjs';
import { randomUUID } from 'node:crypto';
const [sender, recipient, org, nStr] = process.argv.slice(2);
const N = Number(nStr || 30);
const w = new World({ url:'https://cabinet.test', state:'/state/demo-data.json', password:process.env.ODC_DEMO_PASSWORD, scale:1, log:()=>{} });
await w.load();
const rid = w.person(recipient).id;
const br = (await w.as(sender)).in(org);
let chat = (await br.get('/api/v1/chats')).find?.(c => c.directUserId === rid || (c.title && c.participantId===rid));
let chatId;
try { const d = await br.post('/api/v1/chats/direct', { userId: rid }); chatId = d.id; }
catch(e){ console.log('direct chat open:', e.message.slice(0,120)); throw e; }
let ok=0, fail=0;
for (let i=0;i<N;i++){
  const fd=new FormData(); fd.append('ClientId', randomUUID()); fd.append('Body', `w4a burst ${Date.now()} #${i}`);
  try{ await br.json('POST', `/api/v1/chats/${chatId}/messages`, fd); ok++; }
  catch(e){ fail++; if(fail<=3) console.log('msg fail',e.message.slice(0,100)); }
}
console.log(JSON.stringify({ chatId, recipientId: rid, posted: ok, failed: fail }));
