// Collects a corpus of public Ukrainian office documents (PDF and page images) for the trials of the text recognition.
//
//   node corpus-fetch.mjs [folder]            fetch until the limits below are reached; run again to go on
//   node corpus-fetch.mjs [folder] --stats    print what the folder holds and stop
//   node corpus-fetch.mjs [folder] --classify tell scans from texts again and rewrite the manifest
//   node corpus-fetch.mjs [folder] --probe a.gov.ua b.edu.ua    say which hosts answer and how many documents they link
//
// It walks the listing pages of the hosts in SOURCES with plain GET requests, obeys robots.txt, pauses between the
// requests of a host and gives a host up when it refuses. `manifest.jsonl` names every kept file, `state.json` holds
// the pages visited and the queues, so a stopped run goes on where it was. Nothing downloaded is ever executed.

import { createHash } from 'node:crypto';
import { createReadStream, existsSync, readFileSync } from 'node:fs';
import { appendFile, copyFile, mkdir, open, readdir, rename, rm, stat, statfs, writeFile } from 'node:fs/promises';
import { homedir } from 'node:os';
import path from 'node:path';
import { inflateSync } from 'node:zlib';

const USER_AGENT = 'Mozilla/5.0 (compatible; document-corpus-fetch)';
const ROBOTS_NAME = 'document-corpus-fetch';
const ALLOWED_HOST = /(^|\.)(gov|edu)\.ua$/;

const MAX_FILES = 11_000;
const MAX_TOTAL_BYTES = 9e9;
const MIN_FREE_BYTES = 15e9;
const MIN_FILE_BYTES = 10 * 1024;
/** No more than 8 MB by the rules of the corpus; less, so that 11 000 files fit into the 9 GB. */
const MAX_FILE_BYTES = 2.5 * 1024 * 1024;
const MAX_PAGE_BYTES = 4 * 1024 * 1024;

const GLOBAL_CONCURRENCY = 8;
/** How many of the workers look for files first; the others read listing pages. */
const FILE_WORKERS = 5;
const HOST_CONCURRENCY = 2;
/** A host whose answers take longer on average gets one place, and all such hosts together two. */
const SLOW_SECONDS = 7;
const HOST_PAUSE_MS = 400;
const REQUEST_TIMEOUT_MS = 60_000;
const MAX_REFUSALS = 6;
const MAX_FAILURES = 12;

/** The most files with a text layer in the whole corpus: the rest of the places is kept for scans. */
const MAX_BORN_DIGITAL = 6_000;
const DEFAULT_HOST_CAP = 700;
const DEFAULT_DIGITAL_CAP = 260;
const MAX_PAGES_PER_HOST = 4_000;
const MAX_QUEUE_PER_LEVEL = 4_000;

/** Cards of the bills spread over several convocations: the site lists them only through a form. */
function billCards() {
    const old = Array.from({ length: 45 }, (_, index) => 500 + index * 80);
    const recent = Array.from({ length: 600 }, (_, index) => 38_000 + index * 56);
    return [...old, ...recent].map((number) => `/billinfo/Bills/Card/${number}`);
}

/**
 * The hosts walked: a host alone, or one with listing pages to begin at and limits of its own.
 * @type {(string | {host: string, seeds?: string[], cap?: number, digitalCap?: number})[]}
 */
const SOURCES = [
    // The Verkhovna Rada and the Government
    'www.rada.gov.ua',
    { host: 'www.kmu.gov.ua', seeds: ['/npasearch'], cap: 1500, digitalCap: 400 },
    { host: 'itd.rada.gov.ua', seeds: billCards(), cap: 1200, digitalCap: 300 },
    // Ministries and other central bodies
    'mod.gov.ua',
    'me.gov.ua',
    'moz.gov.ua',
    'mincult.gov.ua',
    'mininfra.gov.ua',
    'mepr.gov.ua',
    'mva.gov.ua',
    'mms.gov.ua',
    'nads.gov.ua',
    'nazk.gov.ua',
    'www.nerc.gov.ua',
    'drs.gov.ua',
    'dsp.gov.ua',
    'naqa.gov.ua',
    'ccu.gov.ua',
    'court.gov.ua',
    'dsa.court.gov.ua',
    'supreme.court.gov.ua',
    'www.cvk.gov.ua',
    'arma.gov.ua',
    'avia.gov.ua',
    'comin.gov.ua',
    'darg.gov.ua',
    'davr.gov.ua',
    'dbr.gov.ua',
    'dec.gov.ua',
    'dei.gov.ua',
    'diam.gov.ua',
    'www.dls.gov.ua',
    'dmsu.gov.ua',
    'dpss.gov.ua',
    'dsbt.gov.ua',
    'e-construction.gov.ua',
    'esbu.gov.ua',
    'forest.gov.ua',
    'www.geo.gov.ua',
    'gp.gov.ua',
    'imzo.gov.ua',
    'kvs.gov.ua',
    'mova.gov.ua',
    'nbuv.gov.ua',
    'nipo.gov.ua',
    'nkek.gov.ua',
    'npu.gov.ua',
    'nqa.gov.ua',
    'nrada.gov.ua',
    'www.nssmc.gov.ua',
    'nssu.gov.ua',
    'ombudsman.gov.ua',
    'www.pfu.gov.ua',
    'www.rnbo.gov.ua',
    'rp.gov.ua',
    'sies.gov.ua',
    'snriu.gov.ua',
    'spfu.gov.ua',
    'stat.gov.ua',
    'testportal.gov.ua',
    'uinp.gov.ua',
    'www.vkksu.gov.ua',
    // Regional administrations, regional and city councils
    'dniprorada.gov.ua',
    'www.zoda.gov.ua',
    'bc-rada.gov.ua',
    'berdychiv-rada.gov.ua',
    'brovary-rada.gov.ua',
    'bucha-rada.gov.ua',
    'bukoda.gov.ua',
    'carpathia.gov.ua',
    'chernigiv-rada.gov.ua',
    'chor.gov.ua',
    'drohobych-rada.gov.ua',
    'kalushcity.gov.ua',
    'kam-pod.gov.ua',
    'kharkivoda.gov.ua',
    'khm.gov.ua',
    'khoda.gov.ua',
    'khust-miskrada.gov.ua',
    'koda.gov.ua',
    'kolrada.gov.ua',
    'kor.gov.ua',
    'korosten-rada.gov.ua',
    'oda.kr-admin.gov.ua',
    'kr-rada.gov.ua',
    'kr.gov.ua',
    'kremen.gov.ua',
    'krmisto.gov.ua',
    'lvivoblrada.gov.ua',
    'mkrada.gov.ua',
    'mukachevo-rada.gov.ua',
    'nikopol-mrada.dp.gov.ua',
    'nizhynrada.gov.ua',
    'oblrada-kharkiv.gov.ua',
    'oda.te.gov.ua',
    'oda.zht.gov.ua',
    'pavlogradmrada.dp.gov.ua',
    'poda.gov.ua',
    'rada-poltava.gov.ua',
    'shostka-rada.gov.ua',
    'smila-rada.gov.ua',
    'smr.gov.ua',
    'sorada.gov.ua',
    'stryi-rada.gov.ua',
    'ternopilcity.gov.ua',
    'uman-rada.gov.ua',
    'vin.gov.ua',
    'www.vmr.gov.ua',
    'www.adm-km.gov.ua',
    'www.if.gov.ua',
    'www.rv.gov.ua',
    'zakarpat-rada.gov.ua',
    'zor.gov.ua',
    'zp.gov.ua',
    'zt-rada.gov.ua',
    // Universities
    'fvp.ust.edu.ua',
    { host: 'ust.edu.ua', seeds: ['/katalog-osvitnih-program', '/osvitni-programy/', '/obgovorennya-normatyvnyh-dokumentiv/'] },
    'diit.ust.edu.ua',
    'ipbt.ust.edu.ua',
    'pdaba.ust.edu.ua',
    'www.bsmu.edu.ua',
    'chmnu.edu.ua',
    'chnpu.edu.ua',
    'www.chnu.edu.ua',
    'cusu.edu.ua',
    'dduvs.edu.ua',
    'www.donnu.edu.ua',
    'duikt.edu.ua',
    'www.ifnmu.edu.ua',
    'khmnu.edu.ua',
    'www.kname.edu.ua',
    'kneu.edu.ua',
    'www.knu.edu.ua',
    'www.knuba.edu.ua',
    'knute.edu.ua',
    'kpnu.edu.ua',
    'ldubgd.edu.ua',
    'lnu.edu.ua',
    'mu.edu.ua',
    'www.mnau.edu.ua',
    'nau.edu.ua',
    'www.navs.edu.ua',
    'nubip.edu.ua',
    'nuczu.edu.ua',
    'nuft.edu.ua',
    'nung.edu.ua',
    'nupp.edu.ua',
    'nuwm.edu.ua',
    'onu.edu.ua',
    'op.edu.ua',
    'www.pdau.edu.ua',
    'pnpu.edu.ua',
    'cnu.edu.ua',
    'polissiauniver.edu.ua',
    'snau.edu.ua',
    'sspu.edu.ua',
    'www.tdmu.edu.ua',
    'tnpu.edu.ua',
    'tntu.edu.ua',
    'udu.edu.ua',
    'uzhnu.edu.ua',
    'vnmu.edu.ua',
    'vspu.edu.ua',
    'znu.edu.ua',
    'ztu.edu.ua',
    'zu.edu.ua',
];

const DOCUMENT_WORDS =
    /nakaz|наказ|rishen|рішен|rozpor|розпор|postanov|постанов|protok|протокол|polozh|полож|dokument|document|докум|normat|нормат|regul|регул|npa|акт[иіу ]|zvit|звіт|publi|публіч|doc|лист|dogov|догов|status|статут|vysnov|виснов|zakon|закон|konkurs|конкурс|akredyt|акредит|archiv|архів|koleg|колег|byudzh|бюджет|dostup|доступ/i;
const IMAGE_WORDS = /nakaz|наказ|rishen|рішен|rozpor|розпор|postanov|постанов|protok|протокол|лист|dogov|догов|скан|scan|витяг|vytyag|dovid|довід|акт|статут/i;
const NOT_DOCUMENTS =
    /\/qualification\/|diplom|диплом|PrepareDownload|prezent|presentation|презент|slides|слайд|mapa?[_-]|карта|karta|poster|постер|plakat|плакат|buklet|booklet|буклет|album|альбом|afish|афіш|flyer|infograf|інфограф|gallery|галере|broshur|брошур|magazine|журнал|calendar|календар|logo|brandbook|avtoref|disert/i;
const NOT_PAGES =
    /pubFilezip|\.(jpe?g|png|gif|svg|webp|ico|css|js|json|docx?|xlsx?|pptx?|zip|rar|7z|mp[34]|avi|mov|rtf|odt|ods|p7s|xml\.gz|exe|apk|txt|csv|woff2?|ttf)$|\/(login|logout|signin|register|cart|calendar|print|feed|rss|wp-json|wp-login|user|auth|search)(\/|\.|$)|[?&](print|replytocom|share|action|sort|order|dir|date|month|PHPSESSID|sid|lang|theme)=/i;

const sleep = (/** @type {number} */ ms) => new Promise((done) => setTimeout(done, ms));

/**
 * The name under which the requests of a host are counted together.
 * @param {string} host
 */
const keyOf = (host) => host.toLowerCase().replace(/^www\./, '');

/** An answer that refuses the file or page without being a failure of the host. */
class Skipped extends Error {}

/** One host: its rules, its queues and what it has given so far. */
class Host {
    /** @param {string} key @param {{cap?: number, digitalCap?: number, walked?: boolean}} settings */
    constructor(key, settings = {}) {
        this.key = key;
        this.cap = settings.cap ?? DEFAULT_HOST_CAP;
        this.digitalCap = settings.digitalCap ?? DEFAULT_DIGITAL_CAP;
        this.walked = settings.walked ?? false;
        /** @type {string[]} */ this.documents = [];
        /** @type {string[][]} */ this.pages = [[], [], [], []];
        this.pagesRead = 0;
        this.active = 0;
        this.nextAt = 0;
        this.pause = HOST_PAUSE_MS;
        this.refusals = 0;
        this.failures = 0;
        /** How long its answers take, a moving average. */ this.seconds = 0;
        this.scans = 0;
        this.digital = 0;
        /** Whether each of the newest files was a scan. @type {boolean[]} */ this.recent = [];
        /** @type {string | null} */ this.gaveUp = null;
        /** Rules of robots.txt by origin. @type {Map<string, Promise<RobotsRules>>} */ this.robots = new Map();
    }

    /** How many files of this host are kept. */
    get kept() {
        return this.scans + this.digital;
    }

    /** Whether the host has given all it may. @param {boolean} digitalFull */
    isDone(digitalFull) {
        if (this.gaveUp || this.kept >= this.cap) {
            return true;
        }
        const digitalOver = digitalFull || this.digital >= this.digitalCap;
        return digitalOver && this.recent.length >= 40 && this.recent.filter(Boolean).length < 3;
    }

    /**
     * The next address to fetch: a document, then the most promising page, or the other way round.
     * @param {boolean} [pageFirst] @returns {{url: string, isPage: boolean} | null}
     */
    take(pageFirst = false) {
        const document = pageFirst ? undefined : this.documents.shift();
        if (document) {
            return { url: document, isPage: false };
        }
        if (this.walked && this.pagesRead < MAX_PAGES_PER_HOST) {
            for (let level = this.pages.length - 1; level >= 0; level--) {
                const url = this.pages[level].shift();
                if (url) {
                    this.pagesRead++;
                    return { url, isPage: true };
                }
            }
        }
        return pageFirst && this.documents.length > 0 ? this.take() : null;
    }

    /** Whether anything waits. */
    hasWork() {
        return this.documents.length > 0 || (this.walked && this.pagesRead < MAX_PAGES_PER_HOST && this.pages.some((level) => level.length > 0));
    }
}

/** @typedef {{rules: {allow: boolean, pattern: RegExp, length: number}[], delay: number}} RobotsRules */

/**
 * Reads robots.txt by RFC 9309: the group of this program, else that of everybody.
 * @param {string} text @returns {RobotsRules}
 */
function parseRobots(text) {
    /** @type {Map<string, RobotsRules>} */ const groups = new Map();
    /** @type {string[]} */ let agents = [];
    let inRules = false;
    for (const raw of text.split(/\r?\n/)) {
        const match = /^\s*([\w-]+)\s*:\s*(.*?)\s*(#.*)?$/.exec(raw);
        if (!match) {
            continue;
        }
        const name = match[1].toLowerCase();
        const value = match[2];
        if (name === 'user-agent') {
            if (inRules) {
                agents = [];
                inRules = false;
            }
            agents.push(value.toLowerCase());
            if (!groups.has(value.toLowerCase())) {
                groups.set(value.toLowerCase(), { rules: [], delay: 0 });
            }
        } else if (name === 'allow' || name === 'disallow' || name === 'crawl-delay') {
            inRules = true;
            for (const agent of agents) {
                const group = /** @type {RobotsRules} */ (groups.get(agent));
                if (name === 'crawl-delay') {
                    group.delay = Number(value) || 0;
                } else if (value) {
                    const source = value.replace(/[.+?^{}()|[\]\\]/g, '\\$&').replace(/\*+/g, '.*').replace(/\$(?!$)/g, '\\$');
                    group.rules.push({ allow: name === 'allow', pattern: new RegExp('^' + source), length: value.length });
                }
            }
        }
    }
    return groups.get(ROBOTS_NAME) ?? groups.get('*') ?? { rules: [], delay: 0 };
}

/**
 * Whether the rules let an address be fetched: the longest matching rule decides, an allowing one on a tie.
 * @param {RobotsRules} robots @param {URL} url
 */
function isAllowed(robots, url) {
    const target = url.pathname + url.search;
    let best = { allow: true, length: -1 };
    for (const rule of robots.rules) {
        if ((rule.length > best.length || (rule.length === best.length && rule.allow)) && rule.pattern.test(target)) {
            best = rule;
        }
    }
    return best.allow;
}

/** @param {string} text The value of an attribute or a piece of text with HTML entities. */
function decodeEntities(text) {
    return text
        .replace(/&#x([\da-f]{1,6});/gi, (_, hex) => String.fromCodePoint(Math.min(parseInt(hex, 16), 0x10ffff)))
        .replace(/&#(\d{1,7});/g, (_, digits) => String.fromCodePoint(Math.min(Number(digits), 0x10ffff)))
        .replace(/&quot;/g, '"')
        .replace(/&amp;/g, '&');
}

/**
 * Finds the links of a page or a sitemap with their texts.
 * @param {string} html @param {string} base @returns {{url: URL, text: string}[]}
 */
function findLinks(html, base) {
    /** @type {{url: URL, text: string}[]} */ const links = [];
    const add = (/** @type {string} */ address, /** @type {string} */ text) => {
        try {
            const url = new URL(decodeEntities(address.trim()), base);
            url.hash = '';
            if (/^https?:$/.test(url.protocol) && !url.port && !url.username && ALLOWED_HOST.test(url.hostname) && url.href.length < 500) {
                links.push({ url, text });
            }
        } catch {
            // Not an address.
        }
    };
    const baseTag = /<base[^>]+href\s*=\s*["']([^"']+)/i.exec(html);
    if (baseTag) {
        try {
            base = new URL(baseTag[1], base).href;
        } catch {
            // The page's own address stays the base.
        }
    }
    for (const match of html.matchAll(/<(?:a|iframe|embed|object)\b[^>]{0,2000}?\b(?:href|src|data)\s*=\s*(?:"([^"]*)"|'([^']*)')[^>]{0,2000}>([\s\S]{0,400}?)(?=<\/a>|<a\b|$)/gi)) {
        add(match[1] ?? match[2], decodeEntities(match[3].replace(/<[^>]*>/g, ' ')).replace(/\s+/g, ' ').trim());
    }
    for (const match of html.matchAll(/<loc>\s*(?:<!\[CDATA\[)?\s*([^<\]\s]+)/gi)) {
        add(match[1], '');
    }
    return links;
}

/** @param {URL} url Whether the address itself says that it is a PDF. */
function looksLikePdf(url) {
    return /\.pdf$|\/Bills\/pubFile\/\d+$/i.test(url.pathname) || /\.pdf(&|$)/i.test(url.search);
}

/** @param {string} text The path and text of a link, decoded where it can be. */
function readable(text) {
    try {
        return decodeURIComponent(text);
    } catch {
        return text;
    }
}

/**
 * Tells a scan (pages that are pictures) from a PDF with text, by the operators that show text in its streams, which
 * are unpacked until enough of them are found. An estimate: a scan with an invisible recognized text is `scan-ocr`, a
 * page drawn without text counts as a scan, a text in an encrypted file is not seen.
 * @param {Buffer} bytes @returns {{kind: 'scan' | 'scan-ocr' | 'text' | 'encrypted', ratio: number}}
 */
function classifyPdf(bytes) {
    const text = bytes.toString('latin1');
    const boxPattern = /\/MediaBox\s*\[\s*([-\d.]+)\s+([-\d.]+)\s+([-\d.]+)\s+([-\d.]+)/;
    let box = boxPattern.exec(text);
    let rotated = /\/Rotate\s+(90|270)/.test(text);
    let shown = 0;
    let isInvisible = false;
    for (const match of text.matchAll(/stream\r?\n/g)) {
        if (shown >= 20 && box) {
            break;
        }
        const dictionary = text.slice(Math.max(0, match.index - 600), match.index);
        const own = dictionary.slice(dictionary.lastIndexOf(' obj') + 1);
        if (own.endsWith('end') || /\/Subtype\s*\/(Image|XML)|\/FontFile|\/Length1|\/Type\s*\/XRef/.test(own)) {
            continue;
        }
        const from = match.index + match[0].length;
        const end = text.indexOf('endstream', from);
        let inner = '';
        if (/FlateDecode|\/Fl\b/.test(own)) {
            try {
                inner = inflateSync(bytes.subarray(from, end < 0 ? undefined : end), { maxOutputLength: 8 << 20, finishFlush: 2 }).toString('latin1');
            } catch {
                continue; // Encrypted or damaged: what the other streams hold decides.
            }
        } else if (!/\/Filter/.test(own)) {
            inner = text.slice(from, end < 0 ? undefined : end);
        }
        if (/\/Type\s*\/ObjStm/.test(own)) {
            box ??= boxPattern.exec(inner);
            rotated ||= /\/Rotate\s+(90|270)/.test(inner);
        } else if (/\bBT\b/.test(inner)) {
            shown += (inner.match(/[)\]>]\s*(TJ|Tj|')/g) ?? []).length;
            isInvisible ||= /\b3\s+Tr\b/.test(inner);
        }
    }
    let ratio = 0;
    if (box) {
        const width = Math.abs(Number(box[3]) - Number(box[1]));
        const height = Math.abs(Number(box[4]) - Number(box[2]));
        ratio = rotated ? height / width : width / height;
    }
    /** @type {'scan' | 'scan-ocr' | 'text' | 'encrypted'} */ let kind = 'scan';
    if (/\/Encrypt\s/.test(text)) {
        kind = 'encrypted';
    } else if (shown >= 20) {
        kind = isInvisible ? 'scan-ocr' : 'text';
    }
    return { kind, ratio: Number.isFinite(ratio) ? ratio : 0 };
}

/**
 * Reads the size of a JPEG or PNG picture.
 * @param {Buffer} bytes @returns {{width: number, height: number} | null}
 */
function pictureSize(bytes) {
    if (bytes.readUInt32BE(0) === 0x89504e47) {
        return { width: bytes.readUInt32BE(16), height: bytes.readUInt32BE(20) };
    }
    let at = 2;
    while (at + 9 < bytes.length && bytes[at] === 0xff) {
        const marker = bytes[at + 1];
        if (marker >= 0xc0 && marker <= 0xcf && marker !== 0xc4 && marker !== 0xc8 && marker !== 0xcc) {
            return { height: bytes.readUInt16BE(at + 5), width: bytes.readUInt16BE(at + 7) };
        }
        at += 2 + bytes.readUInt16BE(at + 2);
    }
    return null;
}

/** @param {Buffer} head The first bytes of a file. @returns {'pdf' | 'jpg' | 'png' | 'tif' | null} */
function typeOf(head) {
    if (head.length < 8) {
        return null;
    }
    if (head.toString('latin1', 0, 5) === '%PDF-') {
        return 'pdf';
    }
    if (head[0] === 0xff && head[1] === 0xd8 && head[2] === 0xff) {
        return 'jpg';
    }
    if (head.readUInt32BE(0) === 0x89504e47) {
        return 'png';
    }
    return head.readUInt32BE(0) === 0x49492a00 || head.readUInt32BE(0) === 0x4d4d002a ? 'tif' : null;
}

/** The whole run: the hosts, the queues and the folder. */
class Corpus {
    /** @param {string} root */
    constructor(root) {
        this.root = root;
        this.manifest = path.join(root, 'manifest.jsonl');
        this.stateFile = path.join(root, 'state.json');
        /** @type {Map<string, Host>} */ this.hosts = new Map();
        /** @type {Set<string>} */ this.hashes = new Set();
        /** Every address queued or fetched once. @type {Set<string>} */ this.known = new Set();
        /** Hosts other pages name that nobody walks. @type {Map<string, number>} */ this.others = new Map();
        this.files = 0;
        this.bytes = 0;
        this.digital = 0;
        /** @type {string | null} */ this.stopReason = null;
        this.turn = 0;
        /** Files are classified one after another, so only one is ever in memory. */
        this.classifying = Promise.resolve();
        /** Why answers were not kept. @type {Record<string, number>} */ this.skips = {};
    }

    /** @param {string} name The host of an address. */
    hostOf(name) {
        const key = keyOf(name);
        let host = this.hosts.get(key);
        if (!host) {
            host = new Host(key);
            this.hosts.set(key, host);
        }
        return host;
    }

    /** Reads the manifest and the state of an earlier run and queues the first pages. */
    load() {
        for (const source of SOURCES) {
            const settings = typeof source === 'string' ? { host: source } : source;
            this.hosts.set(keyOf(settings.host), new Host(keyOf(settings.host), { ...settings, walked: true }));
        }
        if (existsSync(this.manifest)) {
            for (const line of readFileSync(this.manifest, 'utf8').split('\n')) {
                if (line) {
                    this.count(JSON.parse(line));
                }
            }
        }
        if (existsSync(this.stateFile)) {
            const state = JSON.parse(readFileSync(this.stateFile, 'utf8'));
            for (const url of state.known) {
                this.known.add(url);
            }
            for (const [key, saved] of Object.entries(state.hosts)) {
                const host = this.hostOf(key);
                host.documents = saved.documents.filter((/** @type {string} */ url) => !NOT_DOCUMENTS.test(readable(url)));
                host.pages = saved.pages;
                host.pagesRead = saved.pagesRead;
                host.recent = saved.recent;
            }
        }
        for (const source of SOURCES) {
            const settings = typeof source === 'string' ? { host: source } : source;
            for (const seed of [...(settings.seeds ?? []), '/', '/sitemap.xml']) {
                const url = new URL(seed, `https://${settings.host}`).href;
                if (!this.known.has(url)) {
                    this.known.add(url);
                    this.hostOf(new URL(url).hostname).pages[3].push(url);
                }
            }
        }
    }

    /** Adds a line of the manifest to the counts. @param {any} entry */
    count(entry) {
        this.hashes.add(entry.sha256);
        this.known.add(entry.url);
        this.files++;
        this.bytes += entry.bytes;
        const isScan = entry.kind !== 'text' && entry.kind !== 'encrypted';
        if (!isScan) {
            this.digital++;
        }
        const host = this.hostOf(entry.host);
        if (isScan) {
            host.scans++;
        } else {
            host.digital++;
        }
        host.recent.push(isScan);
        if (host.recent.length > 40) {
            host.recent.shift();
        }
    }

    /** Writes the visited addresses and the queues beside the old state, then replaces it. */
    async save() {
        /** @type {Record<string, object>} */ const hosts = {};
        for (const host of this.hosts.values()) {
            hosts[host.key] = { documents: host.documents, pages: host.pages, pagesRead: host.pagesRead, recent: host.recent };
        }
        await writeFile(this.stateFile + '.tmp', JSON.stringify({ known: [...this.known], hosts }));
        await rename(this.stateFile + '.tmp', this.stateFile);
    }

    /**
     * Asks for an address as a polite guest: robots.txt first, the host's pauses, redirects followed by the same rules.
     * @param {Host} host @param {string} address @param {number} [redirects] @param {Record<string, string>} [headers]
     * @returns {Promise<{response: Response, url: URL}>}
     */
    async get(host, address, redirects = 0, headers = {}) {
        const url = new URL(address);
        const robots = await this.robotsOf(host, url);
        if (!isAllowed(robots, url)) {
            throw new Skipped('robots');
        }
        const response = await this.request(host, url, headers);
        if (response.status >= 300 && response.status < 400) {
            await response.body?.cancel();
            const location = response.headers.get('location');
            const next = location ? new URL(location, url) : null;
            if (!next || redirects >= 4 || next.port || !/^https?:$/.test(next.protocol) || !ALLOWED_HOST.test(next.hostname)) {
                throw new Skipped('redirect');
            }
            return this.get(this.hostOf(next.hostname), next.href, redirects + 1);
        }
        if (!response.ok) {
            await response.body?.cancel();
            if (response.status === 429 || response.status === 503) {
                const after = Number(response.headers.get('retry-after'));
                host.nextAt = Date.now() + Math.min(after > 0 ? after * 1000 : 30_000 * 2 ** host.refusals, 15 * 60_000);
                host.pause = Math.min(host.pause * 2, 10_000);
            }
            if ([401, 403, 429, 503].includes(response.status) && ++host.refusals >= MAX_REFUSALS) {
                host.gaveUp = `refused with ${response.status}`;
            }
            throw new Skipped(`status ${response.status}`);
        }
        host.refusals = 0;
        host.failures = 0;
        return { response, url };
    }

    /** One GET request in the host's own time. @param {Host} host @param {URL} url @param {Record<string, string>} [headers] */
    async request(host, url, headers = {}) {
        const wait = Math.max(0, host.nextAt - Date.now());
        host.nextAt = Math.max(host.nextAt, Date.now()) + host.pause;
        if (wait > 0) {
            await sleep(wait);
        }
        return fetch(url, {
            redirect: 'manual',
            headers: { 'user-agent': USER_AGENT, accept: '*/*', 'accept-language': 'uk', ...headers },
            signal: AbortSignal.timeout(REQUEST_TIMEOUT_MS),
        });
    }

    /**
     * The rules of robots.txt of an address's site, read once in a run; a site whose file fails is left alone.
     * @param {Host} host @param {URL} url @returns {Promise<RobotsRules>}
     */
    robotsOf(host, url) {
        let rules = host.robots.get(url.origin);
        if (!rules) {
            rules = this.readRobots(host, new URL('/robots.txt', url));
            host.robots.set(url.origin, rules);
            rules.catch(() => host.robots.delete(url.origin));
        }
        return rules;
    }

    /** @param {Host} host @param {URL} url @returns {Promise<RobotsRules>} */
    async readRobots(host, url) {
        let response = await this.request(host, url);
        for (let hops = 0; response.status >= 300 && response.status < 400 && hops < 4; hops++) {
            await response.body?.cancel();
            const next = new URL(response.headers.get('location') ?? '/', url);
            if (!ALLOWED_HOST.test(next.hostname)) {
                return { rules: [], delay: 0 };
            }
            url = next;
            response = await this.request(this.hostOf(next.hostname), next);
        }
        if (response.status >= 500 || response.status === 429) {
            await response.body?.cancel();
            throw new Error(`robots.txt answered ${response.status}`);
        }
        if (!response.ok) {
            await response.body?.cancel();
            return { rules: [], delay: 0 };
        }
        const text = await this.readText(response, 512 * 1024);
        const robots = /^\s*<(!doctype|html)/i.test(text) ? { rules: [], delay: 0 } : parseRobots(text);
        host.pause = Math.max(host.pause, Math.min(robots.delay * 1000, 30_000));
        return robots;
    }

    /** Reads a text answer up to a limit, in its own encoding. @param {Response} response @param {number} limit */
    async readText(response, limit) {
        /** @type {Uint8Array[]} */ const parts = [];
        let size = 0;
        for await (const part of /** @type {any} */ (response.body ?? [])) {
            parts.push(part);
            size += part.length;
            if (size >= limit) {
                break;
            }
        }
        const isCyrillic = /windows-1251/i.test(response.headers.get('content-type') ?? '') || /charset=["']?windows-1251/i.test(Buffer.concat(parts.slice(0, 1)).toString('latin1'));
        return new TextDecoder(isCyrillic ? 'windows-1251' : 'utf-8').decode(Buffer.concat(parts));
    }

    /** Fetches one address: a page gives links, a document is stored. @param {Host} host @param {{url: string, isPage: boolean}} task */
    async run(host, task) {
        const billFile = /\/Bills\/pubFile\/(\d+)$/i.exec(task.url);
        if (billFile) {
            await this.storeBillFile(host, task.url, billFile[1]);
            return;
        }
        const { response, url } = await this.get(host, task.url);
        const type = (response.headers.get('content-type') ?? '').toLowerCase();
        if (/html|xml|text\/plain/.test(type)) {
            if (!task.isPage) {
                await response.body?.cancel();
                throw new Skipped('a page instead of a file');
            }
            this.queueLinks(await this.readText(response, MAX_PAGE_BYTES), url);
            return;
        }
        await this.store(response, task.url, url);
    }

    /**
     * A file of a bill: the site gives it in numbered parts, as the script of its own page asks for them.
     * @param {Host} host @param {string} asked @param {string} id
     */
    async storeBillFile(host, asked, id) {
        const address = new URL('/billinfo/api/file/download/', asked).href;
        const part = (/** @type {number} */ number) => this.get(host, address, 0, { 'x-file-id': id, 'x-current-chunk': String(number) });
        const { response, url } = await part(0);
        const size = Number(response.headers.get('size'));
        const chunk = Number(response.headers.get('chunksize'));
        if (!/pdf/.test(response.headers.get('type') ?? '') || !(size > 0) || !(chunk > 0) || size > MAX_FILE_BYTES) {
            await response.body?.cancel();
            throw new Skipped('not a document');
        }
        const parts = async function* () {
            yield* /** @type {any} */ (response.body);
            for (let number = 1; number * chunk < size; number++) {
                yield* /** @type {any} */ ((await part(number)).response.body);
            }
        };
        const whole = new Response(ReadableStream.from(parts()), { headers: { 'content-length': String(size) } });
        await this.store(whole, asked, url);
    }

    /** Sorts the links of a page into the queues. @param {string} html @param {URL} page */
    queueLinks(html, page) {
        const links = findLinks(html, page.href);
        const pageKey = keyOf(page.hostname);
        const hasDocuments = links.some((link) => looksLikePdf(link.url));
        for (const { url, text } of links) {
            if (this.known.has(url.href)) {
                continue;
            }
            const key = keyOf(url.hostname);
            const words = readable(url.pathname + url.search) + ' ' + text;
            const isImage = /\.(jpe?g|png|tiff?)$/i.test(url.pathname);
            if (looksLikePdf(url) || (isImage && (IMAGE_WORDS.test(text) || IMAGE_WORDS.test(readable(url.pathname.split('/').pop() ?? ''))))) {
                this.known.add(url.href);
                if (!NOT_DOCUMENTS.test(words)) {
                    this.hostOf(key).documents.push(url.href);
                }
                continue;
            }
            if (key !== pageKey) {
                this.others.set(key, (this.others.get(key) ?? 0) + 1);
                continue;
            }
            if (isImage || NOT_PAGES.test(url.pathname + url.search) || /^\/(en|ru)(\/|$)/.test(url.pathname)) {
                continue;
            }
            const isPaging = /[?&/](page|p|start|PAGEN_\d|pagenum|offset)[=/-]?\d+/i.test(url.href);
            const isDownload = /download|getfile|attach|uploads?\//i.test(url.href);
            const level = Math.min(3, (DOCUMENT_WORDS.test(words) ? 1 : 0) + (hasDocuments ? 1 : 0) + (isDownload || (isPaging && hasDocuments) ? 1 : 0));
            const queue = this.hostOf(key).pages[level];
            if (queue.length < MAX_QUEUE_PER_LEVEL) {
                this.known.add(url.href);
                queue.push(url.href);
            }
        }
    }

    /** Streams an answer to the disk and keeps it when it is a new document. @param {Response} response @param {string} asked @param {URL} url */
    async store(response, asked, url) {
        const declared = Number(response.headers.get('content-length') ?? 0);
        if (declared > MAX_FILE_BYTES || (declared > 0 && declared < MIN_FILE_BYTES)) {
            await response.body?.cancel();
            throw new Skipped('size');
        }
        const host = this.hostOf(url.hostname);
        const folder = path.join(this.root, host.key);
        await mkdir(folder, { recursive: true });
        const temporary = path.join(folder, `${Date.now()}-${this.turn++}.part`);
        const hash = createHash('sha256');
        const file = await open(temporary, 'wx');
        /** @type {ReturnType<typeof typeOf>} */ let type = null;
        let size = 0;
        try {
            for await (const part of /** @type {any} */ (response.body ?? [])) {
                if (size === 0) {
                    type = typeOf(Buffer.from(part.buffer, part.byteOffset, Math.min(part.length, 16)));
                    if (!type) {
                        throw new Skipped('not a document');
                    }
                }
                size += part.length;
                if (size > MAX_FILE_BYTES) {
                    throw new Skipped('size');
                }
                hash.update(part);
                await file.write(part);
            }
            await file.close();
            if (size < MIN_FILE_BYTES || !type) {
                throw new Skipped('size');
            }
            const sha256 = hash.digest('hex');
            if (this.hashes.has(sha256)) {
                throw new Skipped('duplicate');
            }
            this.hashes.add(sha256);
            const kind = await this.classify(temporary, type);
            if ((kind === 'text' || kind === 'encrypted') && (this.digital >= MAX_BORN_DIGITAL || host.digital >= host.digitalCap)) {
                host.recent.push(false);
                host.recent.splice(0, host.recent.length - 40);
                throw new Skipped('enough with text');
            }
            const name = `${sha256.slice(0, 16)}.${type}`;
            await rename(temporary, path.join(folder, name));
            await this.record({ url: asked, host: host.key, path: `${host.key}/${name}`, bytes: size, sha256, fetchedAt: new Date().toISOString(), kind });
        } catch (error) {
            await file.close().catch(() => {});
            await rm(temporary, { force: true });
            throw error;
        }
    }

    /** Writes a line of the manifest and counts it. @param {object} entry */
    async record(entry) {
        await appendFile(this.manifest, JSON.stringify(entry) + '\n');
        this.count(entry);
    }

    /**
     * Tells a scan from a text and refuses slides and photographs, one file after another.
     * @param {string} file @param {'pdf' | 'jpg' | 'png' | 'tif'} type @returns {Promise<string>}
     */
    classify(file, type) {
        const work = this.classifying.then(() => {
            const bytes = readFileSync(file);
            if (type === 'pdf') {
                const { kind, ratio } = classifyPdf(bytes);
                if ((ratio > 1.3 && ratio < 1.36) || (ratio > 1.55 && ratio < 1.9)) {
                    throw new Skipped('slides');
                }
                return kind;
            }
            const size = type === 'tif' ? null : pictureSize(bytes);
            if (type !== 'tif' && (!size || size.width < 700 || size.height / size.width < 1.25 || size.height / size.width > 1.6)) {
                throw new Skipped('not a page');
            }
            return 'image';
        });
        this.classifying = work.then(() => {}, () => {});
        return work;
    }

    /** Copies local documents into the folder, never their names. @param {string} from @param {string} name @param {number} depth */
    async copyLocal(from, name, depth) {
        const folder = path.join(this.root, 'local', name);
        await mkdir(folder, { recursive: true });
        const result = { found: 0, copied: 0, duplicates: 0, outsideLimits: 0 };
        const walk = async (/** @type {string} */ directory, /** @type {number} */ level) => {
            for (const entry of await readdir(directory, { withFileTypes: true }).catch(() => [])) {
                const full = path.join(directory, entry.name);
                if (entry.isDirectory() && level < depth) {
                    await walk(full, level + 1);
                } else if (entry.isFile() && (/\.pdf$/i.test(entry.name) || (name === 'faculty-site' && /\.(jpe?g|png|tiff?)$/i.test(entry.name)))) {
                    result.found++;
                    const { size } = await stat(full);
                    if (size < MIN_FILE_BYTES || size > MAX_FILE_BYTES) {
                        result.outsideLimits++;
                        continue;
                    }
                    const hash = createHash('sha256');
                    /** @type {Buffer | null} */ let head = null;
                    for await (const part of createReadStream(full)) {
                        head ??= part.subarray(0, 16);
                        hash.update(part);
                    }
                    const sha256 = hash.digest('hex');
                    const type = typeOf(head ?? Buffer.alloc(0));
                    if (!type || this.hashes.has(sha256)) {
                        result.duplicates++;
                        continue;
                    }
                    const file = `${sha256.slice(0, 16)}.${type}`;
                    await copyFile(full, path.join(folder, file));
                    const kind = type === 'pdf' ? classifyPdf(readFileSync(full)).kind : 'image';
                    await this.record({ url: `local:${name}/${file}`, host: `local/${name}`, path: `local/${name}/${file}`, bytes: size, sha256, fetchedAt: new Date().toISOString(), kind });
                }
            }
        };
        await walk(from, 1);
        console.log(`local ${name}: ${JSON.stringify(result)}`);
    }

    /** Judges every kept PDF again after a change of the rule and rewrites the manifest. */
    async classifyAgain() {
        const lines = readFileSync(this.manifest, 'utf8').split('\n').filter(Boolean);
        const entries = lines.map((line) => JSON.parse(line));
        for (const entry of entries) {
            if (entry.path.endsWith('.pdf')) {
                entry.kind = classifyPdf(readFileSync(path.join(this.root, entry.path))).kind;
            }
        }
        await writeFile(this.manifest + '.tmp', entries.map((entry) => JSON.stringify(entry) + '\n').join(''));
        await rename(this.manifest + '.tmp', this.manifest);
    }

    /**
     * The next host that may be asked now: null when all are busy or waiting, undefined when nothing is left. Most
     * workers prefer files, some the most promising pages, one takes the hosts in turn; slow hosts get few places.
     * @param {number} worker
     */
    nextHost(worker) {
        const hosts = [...this.hosts.values()];
        const digitalFull = this.digital >= MAX_BORN_DIGITAL;
        const slowActive = hosts.reduce((sum, host) => sum + (host.seconds > SLOW_SECONDS ? host.active : 0), 0);
        let anything = false;
        /** @type {Host | null} */ let best = null;
        let bestScore = -1;
        let bestStep = 0;
        for (let step = 0; step < hosts.length; step++) {
            const host = hosts[(this.turn + step) % hosts.length];
            anything ||= host.active > 0;
            if (!host.hasWork() || host.isDone(digitalFull)) {
                continue;
            }
            anything = true;
            const isSlow = host.seconds > SLOW_SECONDS;
            if (host.active >= (isSlow ? 1 : HOST_CONCURRENCY) || host.nextAt > Date.now() || (isSlow && slowActive >= 2)) {
                continue;
            }
            let score = 0;
            if (worker < FILE_WORKERS) {
                score = host.documents.length > 0 ? 10 + (host.recent.filter(Boolean).length > 8 ? 1 : 0) : 0;
            } else if (worker < GLOBAL_CONCURRENCY - 1 && host.documents.length < 60) {
                const isPoor = host.pagesRead > 150 && host.kept + host.documents.length < host.pagesRead / 20;
                score = isPoor ? 0 : host.pages.findLastIndex((level) => level.length > 0) >= 1 ? 2 : 1;
            }
            if (score > bestScore) {
                best = host;
                bestScore = score;
                bestStep = step;
            }
        }
        this.turn += best ? bestStep + 1 : 0;
        return best ?? (anything ? null : undefined);
    }

    /** One of the parallel workers. @param {number} worker */
    async work(worker) {
        while (!this.stopReason) {
            const host = this.nextHost(worker);
            if (host === undefined) {
                return;
            }
            const wantsPage = worker >= FILE_WORKERS && worker < GLOBAL_CONCURRENCY - 1;
            const task = host?.take(wantsPage);
            if (!host || !task) {
                await sleep(100);
                continue;
            }
            host.active++;
            const started = Date.now();
            let outcome = 'ok';
            try {
                await this.run(host, task);
            } catch (error) {
                const reason = error instanceof Skipped ? error.message : 'network';
                outcome = reason;
                this.skips[reason] = (this.skips[reason] ?? 0) + 1;
                if (!(error instanceof Skipped) && ++host.failures >= MAX_FAILURES) {
                    const cause = /** @type {any} */ (error);
                    host.gaveUp = `no answer: ${cause?.cause?.code ?? cause?.name ?? cause}`;
                }
            } finally {
                host.active--;
                if (process.env.CORPUS_TRACE) {
                    console.log(`${((Date.now() - started) / 1000).toFixed(1)} s  ${task.isPage ? 'page' : 'file'}  ${outcome}  ${task.url}`);
                }
                host.seconds = host.seconds * 0.7 + ((Date.now() - started) / 1000) * 0.3;
            }
        }
    }

    /** Ends the run at a limit of files, bytes or free space. */
    async checkLimits() {
        const disk = await statfs(this.root);
        if (this.files >= MAX_FILES) {
            this.stopReason = 'enough files';
        } else if (this.bytes >= MAX_TOTAL_BYTES) {
            this.stopReason = 'enough bytes';
        } else if (disk.bavail * disk.bsize < MIN_FREE_BYTES) {
            this.stopReason = 'the disk is nearly full';
        }
    }

    /** Prints the files by host and the hosts given up. */
    report() {
        const rows = [...this.hosts.values()].filter((host) => host.kept > 0 || host.gaveUp || host.walked).sort((a, b) => b.kept - a.kept);
        for (const host of rows) {
            const waiting = host.documents.length + '/' + host.pages.reduce((sum, level) => sum + level.length, 0);
            console.log(`${String(host.kept).padStart(6)}  scans ${String(host.scans).padStart(5)}  text ${String(host.digital).padStart(5)}  read ${host.pagesRead} waiting ${waiting}  ${host.key}${host.gaveUp ? '  GAVE UP: ' + host.gaveUp : ''}`);
        }
        const scans = this.files - this.digital;
        console.log(`${this.files} files, ${(this.bytes / 1e9).toFixed(2)} GB, ${scans} scans or page images (${((100 * scans) / Math.max(1, this.files)).toFixed(1)} %)`);
        console.log(`not kept: ${JSON.stringify(this.skips)}`);
        console.log(`other hosts seen: ${[...this.others].sort((a, b) => b[1] - a[1]).filter(([key]) => !this.hosts.get(key)?.walked).slice(0, 150).map(([key]) => key).join(' ')}`);
    }

    /** Fetches until a limit is met or nothing is left. */
    async fetchAll() {
        await mkdir(this.root, { recursive: true });
        this.load();
        if (!existsSync(path.join(this.root, 'local', 'downloads'))) {
            await this.copyLocal(path.join(homedir(), 'Documents', 'military-faculty-site', 'public', 'documents'), 'faculty-site', 20);
            await this.copyLocal(path.join(homedir(), 'Downloads'), 'downloads', 3);
        }
        let ticks = 0;
        const timer = setInterval(() => {
            void this.checkLimits();
            if (++ticks % 6 === 0) {
                void this.save();
                console.log(`${new Date().toISOString()} ${this.files} files ${(this.bytes / 1e9).toFixed(2)} GB, with text ${this.digital}`);
            }
            if (ticks % 60 === 0) {
                this.report();
            }
        }, 10_000);
        process.on('SIGINT', () => (this.stopReason = 'stopped'));
        await Promise.all(Array.from({ length: GLOBAL_CONCURRENCY }, (_, worker) => this.work(worker)));
        clearInterval(timer);
        await this.save();
        this.report();
        console.log(`finished: ${this.stopReason ?? 'nothing left to read'}`);
    }
}

/** Tells of each host whether it answers and how many documents its first page links. @param {string} root @param {string[]} names */
async function probe(root, names) {
    const corpus = new Corpus(root);
    const queue = [...names];
    const ask = async () => {
        for (let name = queue.shift(); name; name = queue.shift()) {
            try {
                const { response, url } = await corpus.get(corpus.hostOf(name), `https://${name}/`);
                const links = findLinks(await corpus.readText(response, MAX_PAGE_BYTES), url.href);
                const pages = links.filter((link) => keyOf(link.url.hostname) === keyOf(url.hostname));
                console.log(`OK   ${name} -> ${url.hostname} pdf ${links.filter((link) => looksLikePdf(link.url)).length} pages ${pages.length}`);
            } catch (error) {
                const cause = /** @type {any} */ (error);
                console.log(`FAIL ${name}: ${cause?.cause?.code ?? cause?.message}`);
            }
        }
    };
    await Promise.all(Array.from({ length: GLOBAL_CONCURRENCY }, ask));
}

const values = process.argv.slice(2);
const folder = values[0] && !values[0].startsWith('--') ? /** @type {string} */ (values.shift()) : path.join(homedir(), 'Desktop', 'test-scan-docs');
if (values[0] === '--probe') {
    await probe(folder, values.slice(1));
    process.exit(0);
}
const corpus = new Corpus(folder);
if (values[0] === '--classify') {
    await corpus.classifyAgain();
} else if (values[0] === '--stats') {
    corpus.load();
    corpus.report();
} else {
    await corpus.fetchAll();
}
process.exit(0);
