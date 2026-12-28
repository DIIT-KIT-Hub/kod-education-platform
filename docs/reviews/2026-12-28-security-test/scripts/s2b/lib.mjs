// Shared helpers for stream S2b: pending sign-in, device-bound-session proofs (ES256/P-256 with Node crypto),
// WebAuthn software passkey (CBOR by hand), mail reading, audit reads. No secret is ever printed by these helpers.
import { createHmac, generateKeyPairSync, sign as nodeSign, createHash, randomBytes } from 'node:crypto';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { World } from '/tool/lib/world.mjs';
import { Browser } from '/tool/lib/client.mjs';
import { totp, stepNow } from '/tool/lib/totp.mjs';

export const URL = 'https://cabinet.test';
export const PW = process.env.ODC_DEMO_PASSWORD;
export const MAIL = '/data/mail';
export { Browser, totp, stepNow };

/** A world bound to the s2b state file. */
export function makeWorld() {
    return new World({ url: URL, state: '/state/demo-data.json', password: PW, scale: 1, log: () => {} });
}

export const sleep = ms => new Promise(r => setTimeout(r, ms));
export const b64url = buf => Buffer.from(buf).toString('base64url');

/** Raw request helper that never throws and returns {status, code, json, headers, setRt}. */
export async function raw(browser, method, path, body, headers = {}) {
    const r = await browser.once(method, path, body, headers);
    const t = await r.text();
    let j = null;
    try { j = t && /^[[{"]/.test(t) ? JSON.parse(t) : null; } catch {}
    return {
        status: r.status,
        code: j && typeof j === 'object' ? (j.code ?? '') : '',
        json: j,
        text: t,
        headers: r.headers,
        setRt: r.headers.getSetCookie().some(l => l.startsWith('__Host-Http-odc.rt=') && !/max-age=0|expires=thu, 01 jan 1970/i.test(l)),
    };
}

/** The TOTP code for the current step of an already-enrolled account (from state). Marks the step used in state. */
export async function codeFor(world, email) {
    const acct = world.state.accounts[email];
    if (!acct?.key) throw new Error(`${email} has no stored authenticator key`);
    for (;;) {
        const step = stepNow();
        if (step > (acct.lastStep ?? 0)) { acct.lastStep = step; world.save(); return totp(acct.key, step); }
        await sleep(1000);
    }
}

/** Sign in through the password step only; returns a browser parked at the pending second factor. */
export async function pending(email) {
    const b = new Browser(URL);
    await b.refresh();
    const login = await b.json('POST', '/api/v1/auth/login', { email, password: PW, rememberMe: false });
    if (login.next !== 'TwoFactor' && login.next !== 'Setup') throw new Error(`${email}: expected TwoFactor/Setup, got ${login.next}`);
    b.next = login.next;
    return b;
}

/** A full fresh sign-in of an enrolled account; returns the signed-in browser. */
export async function signIn(world, email) {
    const b = await pending(email);
    for (let i = 0; ; i++) {
        try { await b.json('POST', '/api/v1/auth/login/two-factor', { code: await codeFor(world, email), rememberMe: false }); break; }
        catch (e) { if (i >= 2) throw e; await sleep(31000 - Date.now() % 30000); }
    }
    await b.refresh();
    return b;
}

/** Waits for the next step boundary, then returns a freshly minted code string for `email` (not via state). */
export async function freshCode(world, email, markUsed = true) {
    const acct = world.state.accounts[email];
    await sleep(Math.max(0, 31000 - Date.now() % 30000));
    const step = stepNow();
    if (markUsed) { acct.lastStep = step; world.save(); }
    return totp(acct.key, step);
}

// ---------- Device-bound sessions (DBSC) ----------

/** A software device: a P-256 (or RSA) key that can produce dbsc+jwt proofs, like tests' SoftwareDevice. */
export class Device {
    constructor(kind = 'P-256') {
        this.kind = kind;
        if (kind === 'P-256' || kind === 'P-384') {
            const curve = kind === 'P-256' ? 'prime256v1' : 'secp384r1';
            const { privateKey, publicKey } = generateKeyPairSync('ec', { namedCurve: curve });
            this.priv = privateKey; this.pub = publicKey;
            this.alg = 'ES256';
        } else {
            const { privateKey, publicKey } = generateKeyPairSync('rsa', { modulusLength: Number(kind) });
            this.priv = privateKey; this.pub = publicKey;
            this.alg = 'RS256';
        }
    }

    jwk() {
        const j = this.pub.export({ format: 'jwk' });
        delete j.d;
        return j;
    }

    /** A proof JWT. withKey embeds the jwk (registration); change(header,payload) mutates before signing. algOverride forges alg. */
    prove(challenge, withKey, { change, algOverride, sigKey, raw: rawSig } = {}) {
        const header = { typ: 'dbsc+jwt', alg: algOverride ?? this.alg };
        if (withKey) header.jwk = this.jwk();
        const payload = { jti: challenge };
        if (change) change(header, payload);
        const signingInput = `${b64url(JSON.stringify(header))}.${b64url(JSON.stringify(payload))}`;
        if (rawSig !== undefined) return `${signingInput}.${rawSig}`;
        const key = sigKey ?? this.priv;
        let sig;
        if ((algOverride ?? this.alg) === 'ES256' || this.kind.startsWith('P-')) {
            sig = nodeSign('sha256', Buffer.from(signingInput, 'ascii'), { key, dsaEncoding: 'ieee-p1363' });
        } else {
            sig = nodeSign('sha256', Buffer.from(signingInput, 'ascii'), key);
        }
        return `${signingInput}.${b64url(sig)}`;
    }

    /** HS256 forgery using the public key as the HMAC secret (alg confusion). */
    proveHs256(challenge) {
        const header = { typ: 'dbsc+jwt', alg: 'HS256' };
        const payload = { jti: challenge };
        const si = `${b64url(JSON.stringify(header))}.${b64url(JSON.stringify(payload))}`;
        const pub = this.pub.export({ type: 'spki', format: 'pem' });
        const mac = createHmac('sha256', pub).update(si).digest();
        return `${si}.${b64url(mac)}`;
    }
}

/** Parse the challenge out of a Secure-Session-Registration header value. */
export function registrationChallenge(header) {
    if (!header) return null;
    const m = /challenge="((?:[^"\\]|\\.)*)"/.exec(header);
    return m ? m[1].replace(/\\(.)/g, '$1') : null;
}

/** Parse the challenge out of a Secure-Session-Challenge header value. */
export function refreshChallenge(header) {
    if (!header) return null;
    const m = /^"((?:[^"\\]|\\.)*)"/.exec(header);
    return m ? m[1].replace(/\\(.)/g, '$1') : null;
}

// ---------- WebAuthn software passkey ----------

/** CBOR encoder for the tiny subset we need (maps, byte strings, text strings, small ints, negative ints). */
function cbor(value) {
    if (value instanceof Uint8Array || Buffer.isBuffer(value)) {
        return Buffer.concat([cborHead(2, value.length), Buffer.from(value)]);
    }
    if (typeof value === 'string') {
        const b = Buffer.from(value, 'utf8');
        return Buffer.concat([cborHead(3, b.length), b]);
    }
    if (typeof value === 'number' && Number.isInteger(value)) {
        return value >= 0 ? cborHead(0, value) : cborHead(1, -value - 1);
    }
    if (value instanceof Map) {
        const parts = [cborHead(5, value.size)];
        for (const [k, v] of value) parts.push(cbor(k), cbor(v));
        return Buffer.concat(parts);
    }
    throw new Error('unsupported cbor value');
}
function cborHead(major, n) {
    const m = major << 5;
    if (n < 24) return Buffer.from([m | n]);
    if (n < 256) return Buffer.from([m | 24, n]);
    if (n < 65536) return Buffer.from([m | 25, n >> 8, n & 255]);
    const b = Buffer.alloc(5); b[0] = m | 26; b.writeUInt32BE(n >>> 0, 1); return b;
}

/** A software WebAuthn authenticator (resident key, ES256, attestation none), like Clients/SoftwarePasskey. */
export class Passkey {
    constructor() {
        const { privateKey, publicKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
        this.priv = privateKey; this.pub = publicKey;
        this.credentialId = randomBytes(32);
        this.origin = `${URL}`;      // https://cabinet.test
        this.host = 'cabinet.test';  // RP id
        this.userPresent = true;
        this.userVerified = true;
        this.counter = 0;
        this.userHandle = null;
    }

    coords() {
        const j = this.pub.export({ format: 'jwk' });
        return { x: Buffer.from(j.x, 'base64url'), y: Buffer.from(j.y, 'base64url') };
    }

    coseKey() {
        const { x, y } = this.coords();
        const m = new Map();
        m.set(1, 2);      // kty EC2
        m.set(3, -7);     // alg ES256
        m.set(-1, 1);     // crv P-256
        m.set(-2, x);
        m.set(-3, y);
        return cbor(m);
    }

    authData(extraFlags) {
        const rpIdHash = createHash('sha256').update(this.host, 'utf8').digest();
        const flags = (extraFlags | 0x01 | (this.userVerified ? 0x04 : 0)) & 0xff;
        const counter = Buffer.alloc(4); counter.writeUInt32BE(this.counter >>> 0, 0);
        return Buffer.concat([rpIdHash, Buffer.from([this.userPresent ? flags : (flags & ~0x01)]), counter]);
    }

    clientData(type, challenge, originOverride) {
        return Buffer.from(JSON.stringify({ type, challenge, origin: originOverride ?? this.origin, crossOrigin: false }), 'utf8');
    }

    register(optionsJson, { originOverride, rpIdOverride } = {}) {
        const opts = JSON.parse(optionsJson);
        const o = opts.publicKey ?? opts;
        this.userHandle = o.user.id;
        const savedHost = this.host;
        if (rpIdOverride) this.host = rpIdOverride;
        const attestedFlag = 0x40;
        const aaguid = Buffer.alloc(16);
        const idLen = Buffer.from([this.credentialId.length >> 8, this.credentialId.length & 255]);
        const attestedCredData = Buffer.concat([aaguid, idLen, this.credentialId, this.coseKey()]);
        const authData = Buffer.concat([this.authData(attestedFlag), attestedCredData]);
        this.host = savedHost;
        const att = new Map();
        att.set('fmt', 'none');
        att.set('attStmt', new Map());
        att.set('authData', authData);
        const id = b64url(this.credentialId);
        return JSON.stringify({
            id, rawId: id, type: 'public-key', authenticatorAttachment: 'platform', clientExtensionResults: {},
            response: {
                clientDataJSON: b64url(this.clientData('webauthn.create', o.challenge, originOverride)),
                attestationObject: b64url(cbor(att)),
                transports: ['internal'],
            },
        });
    }

    assert(optionsJson, { originOverride, rpIdOverride, challengeOverride, badSig, dropUV, dropUP } = {}) {
        const opts = JSON.parse(optionsJson);
        const o = opts.publicKey ?? opts;
        const savedHost = this.host, savedUV = this.userVerified, savedUP = this.userPresent;
        if (rpIdOverride) this.host = rpIdOverride;
        if (dropUV) this.userVerified = false;
        if (dropUP) this.userPresent = false;
        const data = this.authData(0);
        this.host = savedHost; this.userVerified = savedUV; this.userPresent = savedUP;
        const client = this.clientData('webauthn.get', challengeOverride ?? o.challenge, originOverride);
        const signed = Buffer.concat([data, createHash('sha256').update(client).digest()]);
        let sig = nodeSign('sha256', signed, { key: this.priv, dsaEncoding: 'der' });
        if (badSig) sig = Buffer.from(sig); sig[sig.length - 1] ^= badSig ? 0xff : 0x00;
        const id = b64url(this.credentialId);
        return JSON.stringify({
            id, rawId: id, type: 'public-key', authenticatorAttachment: 'platform', clientExtensionResults: {},
            response: {
                clientDataJSON: b64url(client),
                authenticatorData: b64url(data),
                signature: b64url(sig),
                userHandle: this.userHandle,
            },
        });
    }
}

// ---------- Mail ----------

/** Newest .eml to `email` modified at/after `since` whose body matches `re`; returns raw latin1 text or null. */
/** Decode RFC 2047 words and quoted-printable so a Ukrainian subject/body can be matched. */
export function decodeMail(rawTxt) {
    let t = rawTxt.replace(/=\?\r?\n/g, '').replace(/=([0-9A-Fa-f]{2})/g, (_, h) => String.fromCharCode(parseInt(h, 16)));
    t = t.replace(/=\?[^?]+\?([BbQq])\?([^?]*)\?=/g, (_, enc, data) => {
        try {
            if (enc.toUpperCase() === 'B') return Buffer.from(data, 'base64').toString('utf8');
            return Buffer.from(data.replace(/_/g, ' ').replace(/=([0-9A-Fa-f]{2})/g, (_, h) => String.fromCharCode(parseInt(h, 16))), 'latin1').toString('utf8');
        } catch { return data; }
    });
    return t;
}

export function findMail(email, since, re) {
    const files = readdirSync(MAIL).map(f => ({ f, m: statSync(`${MAIL}/${f}`).mtimeMs }))
        .filter(x => x.m >= since - 3000).sort((a, b) => b.m - a.m);
    const needle = email.replace(/[.+]/g, '\\$&');
    for (const { f } of files) {
        const rawTxt = readFileSync(`${MAIL}/${f}`, 'latin1');
        if (!new RegExp(needle, 'i').test(rawTxt)) continue;
        if (re && !re.test(decodeMail(rawTxt))) continue;
        return rawTxt;
    }
    return null;
}

/** Decode quoted-printable and pull a 6-digit or long activation/confirmation code. Returns the code (never printed). */
export function codeFromMail(rawTxt) {
    const dec = rawTxt.replace(/=\r?\n/g, '').replace(/=([0-9A-F]{2})/g, (_, h) => String.fromCharCode(parseInt(h, 16)));
    const m = dec.match(/\b(\d{6})\b/) || dec.match(/\b([0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4})\b/);
    return m ? m[1] : null;
}
