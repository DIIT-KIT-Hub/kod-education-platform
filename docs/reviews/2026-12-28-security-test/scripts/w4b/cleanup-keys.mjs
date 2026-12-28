// End every engineer-owned API key and delete every ORG webhook I created.
import { as, people, probe, line } from './lib.mjs';
const org = (await as(people.admin)).in('ORG');
let k = 0;
for (const key of (await probe(org, 'GET', '/api/v1/integrations/api-keys')).json ?? []) {
    const r = await probe(org, 'DELETE', `/api/v1/integrations/api-keys/${key.id}`); if (r.status < 300) k++;
}
let w = 0;
for (const wh of (await probe(org, 'GET', '/api/v1/integrations/webhooks')).json ?? []) {
    const r = await probe(org, 'DELETE', `/api/v1/integrations/webhooks/${wh.id}`); if (r.status < 300) w++;
}
line('cleanup', { keysEnded: k, webhooksDeleted: w });
