// A receiver for the webhooks of the cabinet, for the pass that may change the network of the worker (see the report,
// "What a later pass must run"). It checks every request as docs/INTEGRATIONS.md asks a receiver to and answers by its path:
//   /ok 200  /slow 200 after 30 s  /trickle headers at once, then a byte a second  /gone 410  /fail 500  /limit 429
//   /redirect 302 to REDIRECT_TO  /huge 200 with 200 MB  /close the connection cut  /flaky fails twice, then 200
// Run:       SECRET_FILE=… CERT=…/tls.crt KEY=…/tls.key PORT=8443 node 20-webhook-receiver.mjs
// Self-test: node 20-webhook-receiver.mjs --self-test   (plain HTTP on the loopback, no cabinet needed)
// The log is a JSON line a request; the secret and the signature are never written.
import { createHmac, randomBytes, timingSafeEqual } from 'node:crypto';
import { readFileSync } from 'node:fs';
import http from 'node:http';
import https from 'node:https';

const selfTest = process.argv.includes('--self-test');
const secret = selfTest ? `odc_whsec_${randomBytes(32).toString('base64url')}` : readFileSync(process.env.SECRET_FILE, 'utf8').trim();
const window = 5 * 60;
const seen = new Map();
const tries = new Map();
const sign = (at, body) => `v1=${createHmac('sha256', Buffer.from(secret, 'utf8')).update(`${at}.`).update(body).digest('hex')}`;

function judge(headers, body) {
    const at = headers['odc-timestamp'] ?? '';
    const given = Buffer.from(String(headers['odc-signature'] ?? ''));
    const right = Buffer.from(sign(at, body));
    if (given.length !== right.length || !timingSafeEqual(given, right)) {
        return 'bad signature';
    }

    if (!/^\d{1,12}$/.test(at) || Math.abs(Date.now() / 1000 - Number(at)) > window) {
        return 'outside the window';
    }

    // The header ODC-Delivery is not signed; the id inside the body is, and it is the same delivery.
    const { id } = JSON.parse(body);
    if (id !== headers['odc-delivery']) {
        return 'the header names another delivery';
    }

    const again = seen.get(id) ?? 0;
    seen.set(id, again + 1);
    return again ? `repeated ${again}` : 'good';
}

function answer(request, response) {
    const chunks = [];
    request.on('data', c => chunks.push(c));
    request.on('end', () => {
        const body = Buffer.concat(chunks);
        const path = new URL(request.url, 'https://x').pathname;
        let verdict;
        try {
            verdict = judge(request.headers, body);
        } catch {
            verdict = 'unreadable';
        }

        const { 'odc-event': event, 'odc-delivery': delivery, 'user-agent': agent } = request.headers;
        if (!selfTest) {
            console.log(JSON.stringify({ at: new Date().toISOString(), from: request.socket.remoteAddress, method: request.method, path, event, delivery, agent, headers: Object.keys(request.headers), bytes: body.length, verdict, body: body.toString('utf8') }));
        }

        const say = (status, headers = {}) => response.writeHead(status, { 'X-Verdict': verdict, ...headers }).end();
        if (!/^(good|repeated)/.test(verdict)) {
            return say(400);
        }

        const count = (tries.get(delivery) ?? 0) + 1;
        tries.set(delivery, count);
        switch (path) {
            case '/slow': return setTimeout(() => say(200), 30_000);
            case '/trickle': {
                response.writeHead(200);
                const timer = setInterval(() => response.write('x'), 1000);
                return response.on('close', () => clearInterval(timer));
            }
            case '/gone': return say(410);
            case '/fail': return say(500);
            case '/limit': return say(429, { 'Retry-After': '3600' });
            case '/redirect': return say(302, { Location: process.env.REDIRECT_TO ?? 'https://127.0.0.1/' });
            case '/huge': {
                response.writeHead(200);
                const block = Buffer.alloc(1 << 20, 'x');
                let left = 200;
                const more = () => {
                    while (left-- > 0) {
                        if (!response.write(block)) { return response.once('drain', more); }
                    }
                    response.end();
                };
                return more();
            }
            case '/close': return request.socket.destroy();
            case '/flaky': return say(count < 3 ? 503 : 200);
            default: return say(200);
        }
    });
}

if (selfTest) {
    const server = http.createServer(answer).listen(0, '127.0.0.1');
    await new Promise(resolve => server.once('listening', resolve));
    const base = `http://127.0.0.1:${server.address().port}`;
    const now = Math.floor(Date.now() / 1000);
    const send = (path, { id = 'd1', header = id, at = now, body = JSON.stringify({ id, type: 'ping' }), signature = sign(at, body), sent = body } = {}) =>
        fetch(base + path, { method: 'POST', redirect: 'manual', body: sent, headers: { 'ODC-Timestamp': String(at), 'ODC-Delivery': header, 'ODC-Event': 'ping', 'ODC-Signature': signature } });
    let failed = 0;
    const expect = async (what, answered, status, verdict) => {
        const a = await answered;
        const ok = a.status === status && (!verdict || a.headers.get('x-verdict') === verdict);
        failed += ok ? 0 : 1;
        console.log(`${ok ? 'ok ' : '!! '} ${what}: ${a.status} ${a.headers.get('x-verdict')}`);
    };
    await expect('a genuine one', send('/ok'), 200, 'good');
    await expect('the same again', send('/ok'), 200, 'repeated 1');
    await expect('a changed body', send('/ok', { sent: '{"id":"d1","type":"document.signed"}' }), 400, 'bad signature');
    await expect('6 minutes old', send('/ok', { id: 'd2', at: now - 360 }), 400, 'outside the window');
    await expect('6 minutes ahead', send('/ok', { id: 'd3', at: now + 360 }), 400, 'outside the window');
    await expect('no signature', send('/ok', { id: 'd4', signature: '' }), 400, 'bad signature');
    await expect('another delivery named by the header', send('/ok', { id: 'd5', header: 'd6' }), 400, 'the header names another delivery');
    await expect('gone', send('/gone', { id: 'd7' }), 410);
    await expect('fail', send('/fail', { id: 'd8' }), 500);
    await expect('redirect', send('/redirect', { id: 'd9' }), 302);
    await expect('flaky 1', send('/flaky', { id: 'da' }), 503);
    await expect('flaky 2', send('/flaky', { id: 'da' }), 503);
    await expect('flaky 3', send('/flaky', { id: 'da' }), 200);
    server.close();
    server.closeAllConnections();
    console.log(failed ? `${failed} failed` : 'the receiver works');
    process.exitCode = failed ? 1 : 0;
} else {
    const port = Number(process.env.PORT ?? 8443);
    https.createServer({ cert: readFileSync(process.env.CERT), key: readFileSync(process.env.KEY) }, answer).listen(port, () => console.log(`listening on ${port}`));
}
