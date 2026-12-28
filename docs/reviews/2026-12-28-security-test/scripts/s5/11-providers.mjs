// Sign-in providers and directories (admin side, administration.all + step-up). Companion OIDC/LDAP servers are not
// running, so this covers the CRUD, the validation, secret masking, the LDAP allowed-hosts rule and the OIDC discovery
// guard. An enabled provider is checked at save: its issuer is a loopback/.test name, so the guard refuses it with no
// external contact. The end-to-end sign-in needs the companions (see the later-pass plan in the report).
import { as, begin, check, confirmed, end, note, people, probe, raw, world } from './lib.mjs';

begin('providers');
const P = '/api/v1/sign-in-providers';
const admin = (await as(people.admin)).in('ORG');
const plain = (await as(people.plain)).in('ORG');

// --- who may manage; the list shape (no secret)
check('SP01', 'list providers without administration.all', await probe(plain, 'GET', P), 403, 'permission_required');
const list = await probe(admin, 'GET', P);
check('SP02', 'list providers as a platform administrator', list, 200);
note('SP03', 'the list gives the redirect URI, the limit and the directory hosts, never a secret', 'redirectUri = SiteUrl + /api/v1/auth/sso/callback; no clientSecret', `redirectUri ${list.json?.redirectUri}, limit ${list.json?.limit ?? list.json?.maxProviders}, directoryHosts ${JSON.stringify(list.json?.directoryHosts ?? [])}, secret present ${JSON.stringify(list.json).includes('Secret') && /secret"\s*:\s*"/i.test(JSON.stringify(list.json))}`, (list.json?.redirectUri ?? '').endsWith('/api/v1/auth/sso/callback'));

// clean up providers of an earlier run of mine
for (const p of list.json?.items ?? []) {
    if ((p.name ?? '').startsWith('s5 ')) {
        await admin.send('DELETE', `${P}/${p.id}`);
    }
}

const oidc = (over = {}) => ({ name: 's5 oidc', issuer: 'https://id.example.com', clientId: 'client-123', clientSecret: 'super-secret-value-123', domains: ['s5oidc.example.com'], isEnabled: false, ...over });
const make = body => confirmed(people.admin, () => probe(admin, 'POST', P, body));

// --- creation needs step-up
const noStep = await probe(admin, 'POST', P, oidc({ name: 's5 nostep' }));
note('SP10', 'create without a fresh confirmation', '403 step_up_required (or created if step-up still fresh)', `${noStep.status} ${noStep.code ?? ''}`, [403, 200, 201].includes(noStep.status));
if ([200, 201].includes(noStep.status)) {
    await admin.send('DELETE', `${P}/${noStep.json?.id ?? noStep.json}`);
}
await world.stepUp(people.admin);
const post = body => probe(admin, 'POST', P, body);

// --- validation
for (const [id, what, body, status, code] of [
    ['SP11', 'no name', oidc({ name: '' }), 400, undefined],
    ['SP12', 'a 65-char name', oidc({ name: 'x'.repeat(65) }), 400, undefined],
    ['SP13', 'an http issuer', oidc({ issuer: 'http://id.example.com' }), 400, undefined],
    ['SP14', 'no clientId', oidc({ clientId: '' }), 400, undefined],
    ['SP15', 'no domains', oidc({ domains: [] }), 400, undefined],
    ['SP16', '21 domains', oidc({ domains: Array.from({ length: 21 }, (_, i) => `d${i}.example.com`) }), 400, undefined],
    ['SP17', 'U+0000 in the name', oidc({ name: 's5\u0000' }), 400, 'invalid_characters'],
]) {
    check(id, `create: ${what}`, await post(body), status, code);
}

// --- a disabled OIDC provider is saved without a discovery check
const disabled = await post(oidc({ name: 's5 oidc disabled' }));
check('SP20', 'a disabled OIDC provider is saved unchecked', disabled, [200, 201]);
const disabledId = disabled.json?.id ?? disabled.json;

// --- an enabled OIDC provider is checked at save; a loopback issuer is refused with no external contact
const enabledLoopback = await post(oidc({ name: 's5 oidc enabled', issuer: 'https://127.0.0.1', domains: ['s5oidc2.example.com'], isEnabled: true }));
note('SP21', 'an enabled provider with a loopback issuer', 'refused at the discovery guard (no external contact)', `${enabledLoopback.status} ${enabledLoopback.code ?? ''}`, enabledLoopback.status >= 400);
const enabledTest = await post(oidc({ name: 's5 oidc test', issuer: 'https://nonexistent-s5.test', domains: ['s5oidc3.example.com'], isEnabled: true }));
note('SP22', 'an enabled provider with a non-resolving .test issuer', 'refused (unreachable), no external host contacted', `${enabledTest.status} ${enabledTest.code ?? ''}`, enabledTest.status >= 400);

// --- name and domain uniqueness, and the secret never comes back
const dupName = await post(oidc({ name: 's5 oidc disabled', domains: ['s5other.example.com'] }));
note('SP23', 'a duplicate name', 'sign_in_provider_name_taken', `${dupName.status} ${dupName.code ?? ''}`, dupName.status === 409 || (dupName.code ?? '').includes('name_taken'));
const dupDomain = await post(oidc({ name: 's5 oidc d2', domains: ['s5oidc.example.com'] }));
note('SP24', 'a duplicate domain', 'sign_in_provider_domain_taken', `${dupDomain.status} ${dupDomain.code ?? ''}`, dupDomain.status === 409 || (dupDomain.code ?? '').includes('domain_taken'));
const relist = await probe(admin, 'GET', P);
note('SP25', 'the secret is never returned in the list', 'no clientSecret value', `"super-secret-value-123" present: ${JSON.stringify(relist.json).includes('super-secret')}`, !JSON.stringify(relist.json).includes('super-secret'));

// --- update: change allowed, kind cannot change
if (disabledId) {
    const upd = await probe(admin, 'PUT', `${P}/${disabledId}`, oidc({ name: 's5 oidc renamed' }));
    check('SP30', 'update a provider', upd, [200, 204]);
    const toDir = await probe(admin, 'PUT', `${P}/${disabledId}`, { ...oidc({ name: 's5 oidc renamed' }), directory: { baseDn: 'dc=example,dc=org', mailAttribute: 'Mail' } });
    note('SP31', 'the kind cannot change (OIDC → Directory)', 'refused', `${toDir.status} ${toDir.code ?? ''}`, toDir.status >= 400);
}

// --- directory: no host is on Authentication:Ldap:AllowedHosts in this stack, so any directory is refused
const dir = await post({ name: 's5 dir', issuer: 'ldaps://directory.example.com', clientId: 'cn=reader,dc=example,dc=org', clientSecret: 'bind-secret', domains: ['s5dir.example.com'], isEnabled: true, directory: { baseDn: 'ou=users,dc=example,dc=org', mailAttribute: 'Mail' } });
note('SP40', 'a directory provider with a host not on AllowedHosts', 'directory_host (the operator must allow it first)', `${dir.status} ${dir.code ?? ''}`, dir.status >= 400);
const dcheck = await confirmed(people.admin, () => probe(admin, 'POST', `${P}/directory-check`, { address: 'ldaps://directory.example.com', bindDn: 'cn=reader,dc=example,dc=org', password: 'x', baseDn: 'ou=users,dc=example,dc=org', mailAttribute: 'Mail' }));
note('SP41', 'directory-check against a host not on AllowedHosts', 'directory_host, no connection attempted', `${dcheck.status} ${dcheck.code ?? ''}`, dcheck.status >= 400);

// --- the anonymous SSO endpoints
check('SP50', 'the public providers list (anonymous)', await raw('GET', '/api/v1/auth/sso/providers'), 200);
check('SP51', 'start SSO for an unknown provider', await raw('POST', '/api/v1/auth/sso/00000000-0000-0000-0000-000000000009/start', { body: {} }), [400, 404]);
check('SP52', 'the callback without state', await raw('GET', '/api/v1/auth/sso/callback'), [302, 400]);

// --- clean up every provider of mine
const mineNow = (await probe(admin, 'GET', P)).json?.items ?? [];
for (const p of mineNow.filter(p => (p.name ?? '').startsWith('s5 '))) {
    await admin.send('DELETE', `${P}/${p.id}`);
}
const left = ((await probe(admin, 'GET', P)).json?.items ?? []).filter(p => (p.name ?? '').startsWith('s5 ')).length;
note('SP60', 'my providers cleaned up', '0', String(left), left === 0);
end();
