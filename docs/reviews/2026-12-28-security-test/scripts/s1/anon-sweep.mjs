// s1 — anonymous (no sign-in) sweep of https://cabinet.test via run.sh (CA trusted, host network).
// Records: security headers per answer kind; every anonymous address probed; malformed input; redirects; path tricks.
// Each line is raw data. No secrets printed (tokens/cookies shown only by length/first4).
const SITE = 'https://cabinet.test';

/** One request, no cookies kept unless asked. */
async function req(method, path, { body, headers = {}, jar = null, redirect = 'manual' } = {}) {
    const h = { ...headers };
    if (jar && jar.size) h.Cookie = [...jar].map(([k, v]) => `${k}=${v}`).join('; ');
    let payload = body;
    if (body && typeof body === 'object' && !(body instanceof Uint8Array)) { payload = JSON.stringify(body); h['Content-Type'] ??= 'application/json'; }
    const r = await fetch(SITE + path, { method, headers: h, body: payload, redirect });
    const text = await r.text().catch(() => '');
    if (jar) for (const line of r.headers.getSetCookie?.() ?? []) { const [p] = line.split(';'); const i = p.indexOf('='); jar.set(p.slice(0, i).trim(), p.slice(i + 1)); }
    return { status: r.status, headers: r.headers, text, setCookie: r.headers.getSetCookie?.() ?? [] };
}

const hdr = (r, n) => r.headers.get(n) ?? '';
function headerLine(label, r) {
    const keys = ['content-security-policy', 'content-security-policy-report-only', 'reporting-endpoints', 'strict-transport-security',
        'x-content-type-options', 'x-frame-options', 'referrer-policy', 'permissions-policy', 'cross-origin-opener-policy',
        'cross-origin-resource-policy', 'cross-origin-embedder-policy', 'cache-control', 'server', 'clear-site-data',
        'content-type', 'set-cookie', 'www-authenticate', 'vary', 'x-powered-by'];
    console.log(`\n### ${label} -> ${r.status}`);
    for (const k of keys) { const v = k === 'set-cookie' ? (r.setCookie.join(' || ') || '') : hdr(r, k); if (v) console.log(`  ${k}: ${v.slice(0, 300)}`); }
}

async function headers() {
    console.log('==== HEADERS PER ANSWER KIND ====');
    headerLine('GET / (SPA page)', await req('GET', '/'));
    headerLine('GET /index.html', await req('GET', '/index.html'));
    const assets = await req('GET', '/favicon.svg');
    headerLine('GET /favicon.svg (asset)', assets);
    // find a hashed asset under /assets
    const page = (await req('GET', '/')).text;
    const asset = page.match(/\/assets\/[A-Za-z0-9_.-]+\.(?:js|css)/)?.[0];
    if (asset) headerLine(`GET ${asset} (/assets hashed)`, await req('GET', asset));
    const worker = page.match(/\/assets\/workers\/[A-Za-z0-9_.-]+/)?.[0];
    headerLine('GET /assets/workers/* (probe)', await req('GET', '/assets/workers/eusign.worker.js'));
    headerLine('GET /assets/pdf/* (probe)', await req('GET', '/assets/pdf/pdf.worker.min.mjs'));
    headerLine('GET /push-worker.js', await req('GET', '/push-worker.js'));
    headerLine('GET /manifest.webmanifest', await req('GET', '/manifest.webmanifest'));
    headerLine('GET /sw.js', await req('GET', '/sw.js'));
    headerLine('API 200 /api/v1/auth/context', await req('GET', '/api/v1/auth/context'));
    headerLine('API 401 /api/v1/profile', await req('GET', '/api/v1/profile'));
    headerLine('API 404 /api/v1/nope', await req('GET', '/api/v1/nope'));
    headerLine('API 400 bad login body', await req('POST', '/api/v1/auth/login', { body: '{', headers: { 'Content-Type': 'application/json' } }));
    headerLine('405? PUT /api/v1/auth/context', await req('PUT', '/api/v1/auth/context'));
    headerLine('deep SPA route /documents', await req('GET', '/documents'));
    headerLine('former /app redirect', await req('GET', '/app/anything'));
}

async function anonEndpoints() {
    console.log('\n==== ANONYMOUS ENDPOINT PROBES ====');
    const probes = [
        ['GET', '/health/live'], ['GET', '/health/ready'],
        ['GET', '/api/v1/auth/context'],
        ['GET', '/api/v1/sign-in-providers'], ['GET', '/api/v1/auth/sso/providers'],
        ['POST', '/api/v1/auth/login/passkey/options', { body: {} }],
        ['GET', '/api/v1/profile'], ['GET', '/api/v1/profile/sessions'],
        ['GET', '/api/v1/users'], ['GET', '/api/v1/documents'], ['GET', '/api/v1/news'],
        ['GET', '/api/v1/notifications'], ['GET', '/api/v1/chats'], ['GET', '/api/v1/tickets'],
        ['GET', '/media/00000000-0000-0000-0000-000000000000'],
        ['GET', '/media/not-a-guid'],
        ['POST', '/api/v1/mcp', { body: {} }],
        ['GET', '/api/v1/scim/v2/Users'], ['GET', '/api/v1/scim/v2/ServiceProviderConfig'],
        ['POST', '/internal/v1/renewals', { body: {} }], ['GET', '/internal/v1/renewals'],
        ['GET', '/api/v1/verification/NOPE-0000-0000-0000'],
        ['GET', '/verify/NOPE-0000-0000-0000'],
        ['POST', '/api/v1/notifications/unsubscribe', { body: { token: 'x' } }],
        ['GET', '/api/v1/notifications/unsubscribe?token=x'],
        ['GET', '/unsubscribe'],
        ['POST', '/csp-reports', { body: '{"csp-report":{}}', headers: { 'Content-Type': 'application/csp-report' } }],
        ['GET', '/openapi/v1.json'], ['GET', '/openapi'], ['GET', '/scalar'], ['GET', '/swagger'],
        ['GET', '/api/v1/live/negotiate'], ['POST', '/api/v1/live/negotiate', { body: {} }],
        ['GET', '/api/v1/maintenance'], ['GET', '/api/v1/maintenance/status'],
        ['GET', '/api/v1/news-categories'],
        ['GET', '/sign'], ['GET', '/sign/info'], ['GET', '/api/v1/signing/external/info'],
        ['GET', '/o/NOPE/api/v1/auth/context'], ['GET', '/o/ORG/api/v1/auth/context'],
        ['GET', '/o/ORG/api/v1/documents'], ['GET', '/o/NOPE/api/v1/documents'],
    ];
    for (const [m, p, opt] of probes) {
        try {
            const r = await req(m, p, opt);
            let code = ''; try { code = JSON.parse(r.text).code ?? ''; } catch { /* */ }
            console.log(`${m} ${p} -> ${r.status} ${code} ct=${hdr(r, 'content-type').slice(0, 40)} len=${r.text.length}`);
        } catch (e) { console.log(`${m} ${p} -> EXC ${e.message}`); }
    }
}

async function malformed() {
    console.log('\n==== MALFORMED INPUT TO ANONYMOUS ENDPOINTS ====');
    const cases = [
        ['bad json', '/api/v1/auth/login', '{', 'application/json'],
        ['wrong type', '/api/v1/auth/login', 'email=a&password=b', 'application/x-www-form-urlencoded'],
        ['no content-type', '/api/v1/auth/login', '{"email":"a@b.c","password":"x"}', null],
        ['dup keys', '/api/v1/auth/login', '{"email":"a@b.c","email":"d@e.f","password":"x","password":"y"}', 'application/json'],
        ['wrong value type', '/api/v1/auth/login', '{"email":123,"password":true}', 'application/json'],
        ['NUL in value', '/api/v1/auth/login', '{"email":"a\u0000b@c.d","password":"x"}', 'application/json'],
        ['deep nest', '/api/v1/auth/login', '{"email":' + '['.repeat(2000) + '1' + ']'.repeat(2000) + ',"password":"x"}', 'application/json'],
        ['2MB body', '/api/v1/auth/login', '{"email":"a@b.c","password":"' + 'x'.repeat(2_000_000) + '"}', 'application/json'],
        ['array not object', '/api/v1/auth/login', '[1,2,3]', 'application/json'],
        ['activation bad', '/api/v1/auth/activation', '{"email":123}', 'application/json'],
    ];
    for (const [name, path, body, ct] of cases) {
        try {
            const r = await req('POST', path, { body, headers: ct ? { 'Content-Type': ct } : {} });
            const leak = /at ODC\.|System\.|Exception|\.cs:line|Stack/.test(r.text);
            let code = ''; try { code = JSON.parse(r.text).code ?? ''; } catch { /* */ }
            console.log(`${name} ${path} -> ${r.status} ${code} stackleak=${leak} bodylen=${r.text.length} first=${r.text.slice(0, 90).replace(/\n/g, ' ')}`);
        } catch (e) { console.log(`${name} -> EXC ${e.message}`); }
    }
}

async function redirectsAndPaths() {
    console.log('\n==== REDIRECTS & PATH TRICKS ====');
    const paths = [
        '/app//evil.example', '/app/\\evil.example', '/app/%2f%2fevil.example', '/app/%5cevil', '/app/%0a', '/app/normal?x=1',
        '/app/../etc', '//evil.example', '/\\evil.example',
        '/assets/..%2f..%2fappsettings.json', '/assets/%2e%2e/%2e%2e/appsettings.json',
        '/../appsettings.json', '/appsettings.json', '/appsettings.Production.json', '/web.config', '/.env', '/.git/config',
        '/index.html/..', '/API/V1/AUTH/CONTEXT',
        '/o/ORG/../o/FUND/api/v1/auth/context', '/o//api/v1/auth/context', '/o/ORG%2f..%2fapi/v1/auth/context',
        '/o/ORG/api/v1/auth/context/.', '/assets/', '/App_Data/', '/App_Data/logs/',
    ];
    for (const p of paths) {
        try {
            const r = await req('GET', p);
            console.log(`GET ${p} -> ${r.status} loc=${hdr(r, 'location')} ct=${hdr(r, 'content-type').slice(0, 30)} len=${r.text.length}`);
        } catch (e) { console.log(`GET ${p} -> EXC ${e.message}`); }
    }
}

const section = process.argv[2] ?? 'all';
if (section === 'all' || section === 'headers') await headers();
if (section === 'all' || section === 'endpoints') await anonEndpoints();
if (section === 'all' || section === 'malformed') await malformed();
if (section === 'all' || section === 'paths') await redirectsAndPaths();
