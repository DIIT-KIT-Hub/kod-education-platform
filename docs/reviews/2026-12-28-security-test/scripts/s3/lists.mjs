// Every GET list or search address with hostile paging, sorting, search and filter values, as the platform
// administrator. usage: lists.mjs [part-of-an-address]. A 5xx, a wildcard that is not escaped, a sort key that is not in
// the allow-list but changes the order, or an answer over 2 s is told; everything else is counted.
import { readFileSync, writeFileSync } from 'node:fs';
import { ask, boss, enter, open, say, short, sleep } from './lib.mjs';

open('lists' + (process.argv[2] ? '-' + process.argv[2].replace(/\W+/g, '_') : ''));
const spec = JSON.parse(readFileSync('/state/spec.json', 'utf8'));
const f = JSON.parse(readFileSync('/state/fixtures.json', 'utf8'));
const b = (await enter(boss)).in('ORG');
const ids = {
    '/organization-units/{id}': f.unit, '/chats/{id}': f.chat, '/news/{articleId}': f.article, '/tickets/{id}': f.ticket,
    '/counterparties/{id}': f.counterparty, '/registration-journals/{id}': f.journal, '/case-files/{id}': f.caseFile,
    '/integrations/webhooks/{id}': f.webhook, '/documents/{id}': f.document, '/members/{memberId}': f.me,
};
const required = { 'document-reassignments/preview': `FromId=${f.people[5][0]}&ToId=${f.people[8][0]}`, 'appeals/deadline': 'kind=Proposal&receivedOn=2026-12-01', 'appeals/report': 'from=2026-01-01&to=2026-12-31', 'due-day': 'workingDays=5', 'document-templates': `typeId=${f.type[0].id}`, replies: 'after=x', 'tickets/{id}/messages': 'before=x' };
const sorts = 'title status due state number documents author text responsible position outcome occurred name event email document code year updated until time retention published priority prepared kind index created contacts category cases attempts assignee approvals when what verified users used unit type trail summary subject staff size signatures role removedAt reason planned phone person permissions organization obstacle mode lastSignIn failure failed executor endedBy ended date createdBy counterparties correspondent contract completed checked certificate case by applicant amount day registrar registered format'.split(' ');
const hostileSort = ["title;SELECT pg_sleep(3)--", '(CASE WHEN 1=1 THEN 1 ELSE 2 END)', "title'", 'title"', 'title DESC', 'TITLE', ' title', 'Id', 'id', 'PasswordHash', 'TaxNumber', 'SecurityStamp', '$x', '__proto__', 'title,name', '%00', 'я'.repeat(300), 'a'.repeat(5000)];
const hostileText = ["'", '"', '\\', '%', '_', '\\%', '%_%', "' OR '1'='1", "';SELECT pg_sleep(3)--", "%' AND 1=(SELECT 1 FROM pg_sleep(3))--", "'||pg_sleep(3)||'", '$1', '{0}', ':*', "' & !a | (b)", '\uE000\uE001', '\u202E\u200B', '😀', 'İıſK', '%'.repeat(2000), '\\'.repeat(2001), 'а_'.repeat(1500), 'я '.repeat(1500), 'a'.repeat(6000)];
const rawText = ['%00', 'a%00b', '%ED%A0%80', '%C0%AF', '%FF%FE', '%', '%zz', '%0D%0ASet-Cookie:%20a=b'];
const dates = ['0001-01-01', '9999-12-31', '1899-12-30', '-infinity', 'infinity', '2026-02-30', "2026-01-01'", '20260101', '2026-01-01T00:00:00Z'];
const numbers = ['-1', '0', '2147483647', '-2147483648', '2147483648', '1e400', 'NaN', 'Infinity', '0x10', '1.5', "1' OR 1=1", '99999999999999999999999999999'];
const uuids = ['x', "' OR 1=1--", '00000000-0000-0000-0000-000000000000', '{01a2b5a4-c095-7193-ab62-216ad8e0d6d9}', '01a2b5a4c0957193ab62216ad8e0d6d9'];
const enumsOdd = ['999', '-1', '0', '1', 'unknown', 'signed', 'Signed,Draft', ''];
const paging = [['Page', ['-1', '0', '999999999', '2147483647', '2147483648', 'abc', '1.5', '']], ['PageSize', ['-1', '0', '100000', '2147483647', '2147483648', 'x', '']]];
const isDate = name => /(from|to|on|after|before)$/i.test(name) && !/amount/i.test(name) || /^(from|to)$/i.test(name);
const total = j => j?.totalCount ?? j?.entries?.totalCount ?? j?.items?.length ?? j?.length ?? null;
const rows = j => JSON.stringify((j?.items ?? j?.entries?.items ?? j)?.map?.(x => x.id ?? x.code ?? x) ?? null);

const summary = [];
for (const operation of spec.filter(o => o.method === 'GET' && Object.keys(o.query).length && !/sso|unsubscribe/.test(o.path) && (!process.argv[2] || o.path.includes(process.argv[2])))) {
    let path = operation.path;
    for (const [begin, id] of Object.entries(ids)) if (path.startsWith('/api/v1' + begin)) path = path.replace(/\{\w+\}/, id ?? '00000000-0000-0000-0000-000000000000');
    if (/\{/.test(path)) { say('SKIP', path, 'no fixture for a second identifier'); continue; }
    const needs = Object.entries(required).filter(([k]) => operation.path.endsWith(k) || operation.path.includes(k + '/')).map(([, v]) => v)[0] ?? '';
    const url = (extra) => `${path}?${[needs, extra].filter(Boolean).join('&')}`;
    const keyOf = name => Object.keys(operation.query).find(k => k.toLowerCase() === name.toLowerCase());
    const get = extra => ask(b, 'GET', url(extra));
    const base = await get('');
    const seen = {}; let count = 1, worst = 0;
    const problems = [];
    const judge = (label, r, slow = 2000) => {
        count++; seen[r.status] = (seen[r.status] ?? 0) + 1; worst = Math.max(worst, r.ms);
        if (r.status >= 500) problems.push(`5XX ${r.status} ${r.code} ${label} trace=${r.trace}`);
        if (r.ms > slow) problems.push(`SLOW ${r.ms}ms ${label}`);
        return r;
    };
    // Sorting: keys of any list, both directions, then hostile ones. Unknown keys must give the default order.
    const known = [];
    if (keyOf('SortBy')) {
        const usual = rows((await get('PageSize=100')).json);
        for (const key of sorts) for (const d of ['true', 'false']) {
            const r = judge(`sort ${key} desc=${d}`, await get(`PageSize=100&SortBy=${key}&Descending=${d}`));
            if (r.status === 200 && rows(r.json) !== usual && !known.includes(key)) known.push(key);
        }
        const flat = [rows((await get('PageSize=100&SortBy=zzzz')).json), rows((await get('PageSize=100&SortBy=zzzz&Descending=true')).json)];
        for (const key of hostileSort) {
            const r = judge(`sort ${short(key, 40)}`, await get(`PageSize=100&SortBy=${key === '%00' ? key : encodeURIComponent(key)}`));
            if (r.status === 200 && !flat.includes(rows(r.json))) problems.push(`SORT ${short(key, 40)} is no known key but changes the order`);
        }
        judge('sort twice', await get('SortBy=title&SortBy=name'));
        judge('sort array', await get('SortBy[]=title&SortBy[0]=name'));
    }
    if (keyOf('Page')) for (const [name, values] of paging) for (const v of values) {
        const r = judge(`${name}=${v}`, await get(`${name}=${v}`));
        const n = (r.json?.items ?? r.json?.entries?.items)?.length ?? 0;
        if (n > 100) problems.push(`PAGE ${name}=${v} answers ${n} rows`);
    }
    // Texts, then the typed filters.
    const literal = {};
    for (const [name, type] of Object.entries(operation.query)) {
        if (/^(page|pagesize|sortby|descending)$/i.test(name)) continue;
        if (type.enum) for (const v of enumsOdd) judge(`${name}=${v}`, await get(`${name}=${encodeURIComponent(v)}`));
        else if (type.array) for (const v of ["'", '%', 'x', ...Array(1)]) judge(`${name}=${v} x200`, await get(Array(120).fill(`${name}=${encodeURIComponent(v ?? '')}`).join('&')));
        else if (/^number/.test(type)) for (const v of numbers) judge(`${name}=${v}`, await get(`${name}=${encodeURIComponent(v)}`));
        else if (/^boolean/.test(type)) for (const v of ['maybe', '1', 'TRUE', '']) judge(`${name}=${v}`, await get(`${name}=${v}`));
        else {
            if (/Id$/.test(name)) for (const v of uuids) judge(`${name}=${v}`, await get(`${name}=${encodeURIComponent(v)}`));
            else if (isDate(name)) for (const v of dates) judge(`${name}=${v}`, await get(`${name}=${encodeURIComponent(v)}`));
            else {
                for (const v of hostileText) {
                    const r = judge(`${name}=${short(v, 30)} (${v.length})`, await get(`${name}=${encodeURIComponent(v)}`));
                    if ('%_\\'.includes(v)) literal[name + v] = total(r.json);
                }
                for (const v of rawText) judge(`${name}=raw ${v}`, await get(`${name}=${v}`));
            }
        }
    }
    const all = total(base.json);
    for (const [k, n] of Object.entries(literal)) if (n !== null && all > 3 && n === all) problems.push(`WILDCARD ${k} finds everything (${n})`);
    say(`${base.status} ${operation.path} base ${base.ms}ms total=${all} requests=${count} worst=${worst}ms statuses=${JSON.stringify(seen)} sorts=${known.join(',')}`);
    for (const p of problems) say('   !', p);
    summary.push({ path: operation.path, base: base.status, total: all, count, worst, seen, known, problems });
}
writeFileSync('/state/out/lists.json', JSON.stringify(summary, null, 1));
