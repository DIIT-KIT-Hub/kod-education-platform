// Signs every identity in and tells what the cabinet says it may do (also in ORG).
import { enter, who, say, ask } from './lib.mjs';
for (const [name, email] of Object.entries(who)) {
    try { const b = await enter(email); const c = await ask(b.in('ORG'), 'GET', '/api/v1/auth/context');
        say(name, email, c.status, 'permissions', (c.json.user?.permissions ?? c.json.permissions ?? []).join(','), 'org', c.json.organization?.code, (c.json.organizations ?? []).map(o => `${o.code}:${o.access}`).join(' ')); if (name === 'admin') say(Object.keys(c.json), Object.keys(c.json.user)); } catch (e) { say(name, 'FAILED', e.message.slice(0, 300)); }
}
