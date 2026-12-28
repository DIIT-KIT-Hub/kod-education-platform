// Posts a chat message with a small PDF attachment (exercises the malware scan + storage path).
// usage: upload-chat.mjs SENDER RECIPIENT ORG
import { World } from '/tool/lib/world.mjs';
import { randomUUID } from 'node:crypto';
const [sender, recipient, org] = process.argv.slice(2);
const w = new World({ url:'https://cabinet.test', state:'/state/demo-data.json', password:process.env.ODC_DEMO_PASSWORD, scale:1, log:()=>{} });
await w.load();
const rid = w.person(recipient).id;
const br = (await w.as(sender)).in(org);
const { id: chatId } = await br.post('/api/v1/chats/direct', { userId: rid });
const pdf = Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n');
const fd = new FormData();
fd.append('ClientId', randomUUID());
fd.append('Body', 'w4a scan test');
fd.append('files', new Blob([pdf], { type:'application/pdf' }), 'w4a.pdf');
const t0 = Date.now();
try {
  const r = await br.json('POST', `/api/v1/chats/${chatId}/messages`, fd);
  console.log(JSON.stringify({ outcome:'ACCEPTED', ms: Date.now()-t0, attachments: r.attachments?.length ?? 0 }));
} catch(e) {
  console.log(JSON.stringify({ outcome:'REFUSED', ms: Date.now()-t0, err: e.message.slice(0,160) }));
}
