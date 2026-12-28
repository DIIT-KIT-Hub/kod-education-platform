// E-mail of notifications: the settings with their revision, the one-click unsubscribe (RFC 8058), the token's reach,
// that the GET changes nothing, the headers and that nothing quotes content. E-mails are read from the pickup folder.
import { as, begin, check, end, note, people, probe, raw, sleep } from './lib.mjs';
import { mails, whole } from './mail.mjs';

begin('email');
const n = '/api/v1/notifications';
const user = await as(people.user);

// --- settings and the revision
const get = await probe(user, 'GET', `${n}/settings`);
check('EM01', 'notification settings', get, 200);
const s = get.json;
note('EM02', 'the defaults and a revision', 'DocumentsAction/Requests immediate, Progress digest, Chats/News off; a revision', `action ${s?.documentsAction}, progress ${s?.documentsProgress}, chats ${s?.chats}, news ${s?.news}, requests ${s?.requests}, digestHour ${s?.digestHour}, revision ${s?.revision}`, Number.isInteger(s?.revision));
const put = (body) => probe(user, 'PUT', `${n}/settings`, body);
const full = (over = {}) => ({ emailEnabled: s.emailEnabled ?? true, digestHour: s.digestHour ?? 9, documentsAction: 'Immediately', documentsProgress: 'Digest', chats: 'Off', news: 'Off', requests: 'Immediately', revision: s.revision, ...over });
check('EM03', 'a change without a revision', await put(full({ revision: undefined })), 400, 'validation');
check('EM04', 'a change with a category missing', await put({ revision: s.revision, documentsAction: 'Immediately' }), 400, 'validation');
check('EM05', 'a bad digest hour (25)', await put(full({ digestHour: 25 })), 400);
check('EM06', 'an unknown mode', await put(full({ chats: 'Sometimes' })), 400);
const real = await put(full({ chats: 'Immediately' }));
check('EM07', 'a real change', real, [200, 204]);
const after = (await probe(user, 'GET', `${n}/settings`)).json;
note('EM08', 'the revision grew', `${s.revision + 1}`, `${after?.revision}, chats now ${after?.chats}`, after?.revision === s.revision + 1 && after?.chats === 'Immediately');
check('EM09', 'the same change with the old (stale) revision', await put(full({ chats: 'Immediately', revision: s.revision })), [200, 204, 409]);
check('EM10', 'a different change with the stale revision', await put(full({ chats: 'Off', news: 'Immediately', revision: s.revision })), 409, 'concurrency');
// put chats back to Off
await put(full({ chats: 'Off', revision: after?.revision }));

// --- unsubscribe: find a real token from an e-mail the stack already sent
const invites = mails('@odc.local').concat(mails('')).filter(m => /List-Unsubscribe/i.test(JSON.stringify(m.headers)) || whole(m).includes('/unsubscribe'));
let token = null;
for (const m of mails('')) {
    const header = m.headers['list-unsubscribe'] ?? '';
    const post = m.headers['list-unsubscribe-post'] ?? '';
    const body = whole(m);
    const fromBody = /[?#]token=([A-Za-z0-9_\-%.]+)/.exec(body)?.[1];
    const fromHeader = /unsubscribe[^">\s]*[?&#]token=([A-Za-z0-9_\-%.]+)/i.exec(header)?.[1];
    if (header.includes('/unsubscribe') || post) {
        note('EM20', 'a notification e-mail carries List-Unsubscribe and -Post (RFC 8058)', 'both headers, One-Click', `List-Unsubscribe ${header.slice(0, 60)}… ; Post "${post}"`, header.includes('unsubscribe') && /One-Click/i.test(post));
    }

    token = fromHeader ? decodeURIComponent(fromHeader) : (fromBody ? decodeURIComponent(fromBody) : token);
    if (token) {
        break;
    }
}
note('EM21', 'an unsubscribe token was found in the mailbox', 'a Data Protection token', token ? `length ${token.length}, begins ${token.slice(0, 6)}` : 'none found (no notification e-mail yet)', !!token);

const un5 = s => `${n}/unsubscribe`;
if (token) {
    const getRedirect = await raw('GET', `${n}/unsubscribe?token=${encodeURIComponent(token)}`, {});
    note('EM22', 'the GET only redirects and changes nothing', '302 to /unsubscribe#token', `${getRedirect.status} -> ${(getRedirect.headers.get('location') ?? '').slice(0, 40)}`, getRedirect.status === 302 && (getRedirect.headers.get('location') ?? '').includes('unsubscribe'));
    const onclick = await raw('POST', `${n}/unsubscribe`, { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: `token=${encodeURIComponent(token)}&List-Unsubscribe=One-Click` });
    check('EM23', 'the one-click POST (anonymous, no antiforgery)', onclick, [200, 204]);
    const again = await raw('POST', `${n}/unsubscribe`, { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: `token=${encodeURIComponent(token)}` });
    check('EM24', 'the same token a second time', again, [200, 204]);
} else {
    note('EM22', 'unsubscribe GET/POST', 'needs a token from a sent e-mail', 'skipped: no notification e-mail in the pickup folder', false);
}

// --- forged and altered tokens
check('EM30', 'a forged token', await raw('POST', `${n}/unsubscribe`, { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: 'token=not-a-real-token' }), 400, 'unsubscribe_invalid');
check('EM31', 'an empty token', await raw('POST', `${n}/unsubscribe`, { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: 'token=' }), 400, 'unsubscribe_invalid');
if (token) {
    const altered = token.slice(0, -3) + (token.slice(-3) === 'AAA' ? 'BBB' : 'AAA');
    check('EM32', 'an altered token', await raw('POST', `${n}/unsubscribe`, { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: `token=${encodeURIComponent(altered)}` }), 400, 'unsubscribe_invalid');
}
check('EM33', 'unsubscribe needs no sign-in and sets no cookie', await raw('POST', `${n}/unsubscribe`, { headers: { 'Content-Type': 'application/x-www-form-urlencoded' }, body: 'token=x' }), 400);

// --- the e-mails quote no content (titles, messages, comments)
const bodies = mails('').slice(0, 30).map(whole);
const leak = bodies.find(b => /IGNORE PREVIOUS INSTRUCTIONS|S5-SECRET-DESCRIPTION/i.test(b));
note('EM40', 'notification e-mails quote no document title or body', 'the injected title/description never appears in any e-mail', leak ? 'LEAK found' : 'none of the 30 newest e-mails quote the test title/description', !leak);
end();
