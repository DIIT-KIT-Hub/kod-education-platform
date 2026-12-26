// The documents of the three organizations: drafts, routes under way, completed, refused, withdrawn and archived ones,
// with annexes, links, comments, views and moved deadlines. Everything random is decided before the first request, so a
// rerun plans the same documents whatever the order the answers come in.
import { advance, at, authors, awaitedOf, decide, fieldsOf, inTurn, multipart, htmlOf, stagesOf, typesOf } from '../lib/documents-core.mjs';
import { upload } from '../lib/documents-files.mjs';
import * as texts from '../lib/documents-texts.mjs';
import { createDraft, finish, read, submit } from '../lib/documents.mjs';

/** @typedef {import('../lib/world.mjs').World} World */
/** @typedef {import('../lib/world.mjs').Person} Person */

/** How many documents of each fate an organization gets at scale 1. */
const volumes = {
    ORG: { draft: 24, bare: 8, signing: 50, waiting: 28, approved: 92, returned: 14, corrected: 12, withdrawn: 8, archived: 10, restored: 4, annulled: 3, linked: 40, manyApprovals: 18, manySignatures: 18, substituted: 6 },
    FUND: { draft: 6, bare: 2, signing: 14, waiting: 7, approved: 24, returned: 3, corrected: 2, withdrawn: 2, archived: 2, restored: 1, annulled: 1, linked: 8, substituted: 2 },
    NORD: { draft: 5, bare: 2, signing: 12, waiting: 6, approved: 20, returned: 3, corrected: 2, withdrawn: 1, archived: 2, restored: 1, annulled: 1, linked: 7, substituted: 2 },
};

/** Where the heads of the functions sit in each organization. */
const functions = {
    ORG: { FIN: 'FIN', HR: 'HR', LEGAL: 'LEGAL', IT: 'IT', ADMIN: 'ADMIN', COMM: 'COMM', OFFICE: 'OFFICE' },
    FUND: { FIN: 'FUND-FIN', COMM: 'FUND-PROJ', ADMIN: 'FUND-VOL' },
    NORD: { FIN: 'NORD-ACC', LEGAL: 'NORD-LEGAL', ADMIN: 'NORD-WH', COMM: 'NORD-SALES' },
};

/** Plans the documents of one organization. */
class Planner {
    /**
     * @param {World} world The cabinet.
     * @param {string} organization The organization's code.
     * @param {any[]} types The types of documents.
     * @param {any[]} groups The groups a stage may be addressed to.
     */
    constructor(world, organization, types, groups) {
        this.world = world;
        this.organization = organization;
        this.types = types;
        this.ownTypes = types.filter(t => !t.isBuiltIn);
        this.groups = groups;
        this.staff = world.who(organization);
        this.guests = world.people.filter(p => p.canSignIn && p.email.endsWith('@odc.local') && !p.worksIn(organization) && !p.worksIn(p.organization, 'external', 'system-admin'));
        this.written = new Map();
        this.titles = new Set();
        this.parents = new Map();
        const path = [];
        for (const unit of world.units[organization]) {
            path.length = unit.depth;
            this.parents.set(unit.id, path.at(-1) ?? null);
            path.push(unit.id);
        }
    }

    /**
     * The head of a unit.
     * @param {string} unitId The unit.
     * @returns {Person | undefined} The person, if there is one.
     */
    headOf(unitId) {
        const holding = role => this.staff.find(p => p.positions.some(x => x.unitId === unitId && x.role === role));
        return holding('head') ?? holding('head-of-unit') ?? holding('deputy-head-of-unit');
    }

    /** The head of the organization. */
    get chief() {
        return this.world.who(this.organization, 'head')[0];
    }

    /**
     * The nearest head above a person.
     * @param {Person} person The person.
     * @returns {Person} The head; the organization's for whoever has none.
     */
    bossOf(person) {
        const place = person.positions.find(p => p.organization === this.organization);
        for (let unit = place.unitId; unit; unit = this.parents.get(unit)) {
            const head = this.headOf(unit);
            if (head && head !== person) {
                return head;
            }
        }

        return this.chief;
    }

    /**
     * Picks an author who has written little so far.
     * @param {Person[]} candidates The people.
     * @returns {Person} One of them.
     */
    author(candidates) {
        const count = person => this.written.get(person.email) ?? 0;
        const chosen = this.world.some(candidates, 4).sort((a, b) => count(a) - count(b))[0];
        this.written.set(chosen.email, count(chosen) + 1);
        return chosen;
    }

    /**
     * Who may write about a subject: people of its units and roles, else of its roles, else anybody.
     * @param {any} subject The subject.
     * @param {Person[]} others Who does not write it.
     * @returns {Person[]} The people.
     */
    writers(subject, others) {
        const units = subject.units?.map(code => this.world.units[this.organization].find(u => u.code === code)?.id);
        const staff = this.staff.filter(p => !others.includes(p) && !p.worksIn(this.organization, 'system-admin'));
        const found = staff.filter(p => p.positions.some(x => x.organization === this.organization
            && (!units || units.includes(x.unitId)) && (!subject.roles || subject.roles.includes(x.role))));
        return found.length > 0 ? found : staff;
    }

    /**
     * Plans what a document says.
     * @param {any} subject The subject.
     * @param {Person} author Who writes it.
     * @param {(text: string) => string} fill Fills in the placeholders.
     * @param {string} [title] The title, when it is not the subject's.
     * @returns {any} The draft without its route.
     */
    content(subject, author, fill, title = fill(subject.title)) {
        const { world, organization } = this;
        if (this.titles.has(title)) {
            title = `${title} (${author.positions.find(p => p.organization === organization).unit})`;
        }

        this.titles.add(title);
        const position = author.positions.find(p => p.organization === organization);
        const type = this.types.find(t => t.code === subject.code) ?? this.types[0];
        return {
            organization,
            author: author.email,
            title,
            typeCode: type.code,
            paragraphs: texts.textOf(world, subject.code, fill(subject.lead), subject.items.map(fill), author, position.title),
            description: world.chance(0.55) ? world.pick(texts.descriptions) : undefined,
            tags: [...new Set([...world.some(subject.tags, world.between(1, 3)), ...world.some(texts.tags, world.between(0, 1))])],
            fields: Object.fromEntries(fieldsOf(type, {}, title, world.chance(0.85)).map(f => [f.key, f.value])),
        };
    }

    /**
     * Plans a route: who approves, then who signs, then who acknowledges or is told.
     * @param {any} subject The subject.
     * @param {Person} author The author.
     * @param {{ signs?: boolean, bare?: boolean }} [how] Whether somebody signs, and whether to leave out the addressed stages.
     * @returns {{ stages: any[][], stageDays: (number | null)[], people: string[] }} The route and the named people on it.
     */
    route(subject, author, { signs = false, bare = false } = {}) {
        const { world, organization } = this;
        const taken = new Set([author.email]);
        const place = (person, role) => {
            if (!person || taken.has(person.email)) {
                return [];
            }

            taken.add(person.email);
            return [{ email: person.email, role }];
        };
        const colleague = role => place(world.pick(this.staff.filter(p => !taken.has(p.email))), role);
        const reviewer = this.world.units[organization].find(u => u.code === functions[organization][subject.reviewer]);
        const stages = [];
        const first = signs && world.chance(0.25) ? [] : place(this.bossOf(author), 'Approve');
        const second = reviewer && !(signs && world.chance(0.3)) ? place(this.headOf(reviewer.id), 'Approve') : [];
        if (world.chance(0.4)) {
            stages.push([...first, ...second]);
        } else {
            stages.push(first, second);
        }

        if (!bare && world.chance(0.09)) {
            const unit = world.pick(world.units[organization].filter(u => this.headOf(u.id)?.worksIn(organization, 'head-of-unit') && !taken.has(this.headOf(u.id).email)));
            const role = world.roles.find(r => r.code === 'head-of-unit');
            const group = world.pick(this.groups);
            if (group && world.chance(0.5)) {
                stages.push([{ groupId: group.id, role: world.pick(['Approve', 'Acknowledge']) }]);
            } else if (unit) {
                // The holder must not stand on the route by name too.
                taken.add(this.headOf(unit.id).email);
                stages.push([{ unitId: unit.id, roleId: role.id, role: 'Approve' }]);
            }
        }

        if (world.chance(0.1)) {
            stages.push(place(world.pick(this.guests), signs ? world.pick(['Approve', 'Sign']) : 'Approve'));
        }

        const leaders = world.who(organization, 'head', 'deputy-head');
        if (signs) {
            const signer = world.chance(0.45) ? world.pick(leaders) : world.pick(world.chance(0.6) ? world.who(organization, 'head-of-unit', 'deputy-head-of-unit') : this.staff);
            const last = [...place(signer, 'Sign'), ...(world.chance(0.25) ? colleague('Sign') : [])];
            stages.push(last.length > 0 ? last : colleague('Sign'));
        } else if (world.chance(0.6)) {
            stages.push(place(world.pick(leaders), 'Approve'));
        }

        if (!stages.some(s => s.some(p => p.role === 'Approve' || p.role === 'Sign'))) {
            stages.push(colleague('Approve'));
        }

        if (world.chance(0.45)) {
            stages.push([...colleague('Acknowledge'), ...(world.chance(0.5) ? colleague('Acknowledge') : []), ...(world.chance(0.5) ? colleague('Inform') : [])]);
        } else if (world.chance(0.3)) {
            stages.at(-1).push(...colleague('Inform'));
        }

        return this.timed(stages.filter(s => s.length > 0));
    }

    /**
     * Gives the stages of a route their days.
     * @param {any[][]} stages The stages.
     * @returns {{ stages: any[][], stageDays: (number | null)[], people: string[] }} The route.
     */
    timed(stages) {
        const limited = this.world.chance(0.6);
        return {
            stages,
            stageDays: stages.map(() => (limited && this.world.chance(0.85) ? this.world.between(1, 30) : null)),
            people: stages.flat().map(p => p.email).filter(Boolean),
        };
    }

    /**
     * Plans the file, the annexes, the readers and the comments of a document.
     * @param {string} fate What becomes of it.
     * @param {any} draft The draft with its route.
     * @returns {any} The plan.
     */
    plan(fate, draft) {
        const { world } = this;
        const { people, ...document } = draft;
        const kind = world.random();
        const around = [document.author, ...people];
        // Whoever reads every document of the organization writes and looks in too.
        const readers = [...new Set([...around, ...world.some(world.who(this.organization, 'head', 'deputy-head', 'records-clerk'), 2).map(p => p.email)])];
        return {
            fate,
            draft: document,
            upload: kind < 0.72 ? null : kind < 0.82 ? 'docx' : kind < 0.89 ? 'png' : 'pdf',
            annexes: world.chance(0.09) ? Array.from({ length: world.between(1, 5) }, (_, i) => ({ title: texts.annexTitles[(world.between(0, 11) + i) % texts.annexTitles.length], kind: world.pick(['docx', 'docx', 'png', 'txt', 'pdf']) })) : [],
            most: world.between(0, 1),
            approvals: Array.from({ length: 6 }, () => (world.chance(0.4) ? world.pick(texts.approvals) : null)),
            reason: world.pick(texts.refusals),
            delay: world.chance(0.35) ? { days: world.between(1, 25), reason: world.pick(texts.delays) } : null,
            viewers: world.some(readers, world.between(0, 5)),
            comments: world.chance(0.38) ? Array.from({ length: world.between(1, 5) }, () => ({ email: world.pick(around), body: world.pick(texts.comments), change: world.random() })) : [],
        };
    }

    /**
     * Plans several documents of one fate.
     * @param {string} fate The fate.
     * @param {number} count How many.
     * @param {Person[]} [others] Who writes none of them.
     * @returns {any[]} The plans.
     */
    several(fate, count, others = []) {
        const { world, organization } = this;
        const subjects = texts.subjectsOf(organization);
        return Array.from({ length: count }, () => {
            let subject = world.pick(subjects);
            let fill = texts.filler(world);
            for (let i = 0; i < 6 && this.titles.has(fill(subject.title)); i++) {
                subject = world.pick(subjects);
                fill = texts.filler(world);
            }

            let title = fill(subject.title);
            if (this.ownTypes.length > 0 && world.chance(0.2)) {
                const type = world.pick(this.ownTypes);
                subject = { ...subject, code: type.code };
                title = `${type.name} ${fill(world.pick(texts.generalSubjects))}`;
            }

            const author = this.author(this.writers(subject, others));
            const signs = fate === 'signing' || (['draft', 'waiting', 'withdrawn'].includes(fate) && world.chance(0.4));
            const route = fate === 'draft' && world.chance(0.35)
                ? { stages: [], stageDays: [], people: [] }
                : this.route(subject, author, { signs, bare: ['returned', 'corrected', 'substituted', 'annulled'].includes(fate) });
            return this.plan(fate, { ...this.content(subject, author, fill, title), ...route });
        });
    }

    /**
     * Plans documents that all wait for the same person.
     * @param {number} count How many.
     * @param {Person} person Who they wait for.
     * @param {'Approve' | 'Sign'} role What they wait for.
     * @returns {any[]} The plans.
     */
    waitingFor(count, person, role) {
        return this.several(role === 'Sign' ? 'signing' : 'waiting', count, [person]).map(plan => {
            const after = this.world.pick(this.staff.filter(p => p !== person && p.email !== plan.draft.author));
            const route = this.timed([[{ email: person.email, role }], [{ email: after.email, role: 'Acknowledge' }]]);
            return { ...plan, most: 0, comments: [], viewers: [], draft: { ...plan.draft, stages: route.stages, stageDays: route.stageDays } };
        });
    }

    /**
     * Plans documents an absent colleague is asked to approve and their substitute decides on.
     * @param {number} count How many.
     * @param {{ absent: Person, substitute: Person }[]} absences Who is away today.
     * @returns {any[]} The plans.
     */
    substituted(count, absences) {
        return Array.from({ length: absences.length === 0 ? 0 : count }, (_, index) => {
            const { absent, substitute } = absences[index % absences.length];
            const [plan] = this.several('substituted', 1, [absent, substitute]);
            return { ...plan, substitute: substitute.email, comments: [], viewers: [], draft: { ...plan.draft, stages: [[{ email: absent.email, role: 'Approve' }]], stageDays: [this.world.between(2, 10)] } };
        });
    }

    /**
     * Plans documents linked to ones made before, by the same authors, who see both.
     * @param {number} count How many.
     * @param {any[]} made The documents made before: `{ id, number, code, title, author, status }`.
     * @returns {any[]} The plans.
     */
    linked(count, made) {
        const { world } = this;
        const plans = [];
        const staff = new Set(this.staff.map(p => p.email));
        for (let i = 0; i < count; i++) {
            const kind = texts.linkKinds[i % texts.linkKinds.length];
            const targets = made.filter(d => d.code === kind.target && staff.has(d.author) && ['Approved', 'InSigning'].includes(d.status));
            if (targets.length === 0) {
                continue;
            }

            const target = world.pick(targets);
            const author = world.person(target.author);
            const fill = texts.filler(world);
            const subject = { code: kind.code, lead: kind.lead, items: kind.items, tags: ['договори', 'на контролі', 'партнери'], reviewer: kind.target === 'Contract' ? 'LEGAL' : undefined };
            const title = `${kind.title} до документа${target.number ? ` № ${target.number}` : ''} «${target.title}»`.slice(0, 290);
            const fate = world.pick(['approved', 'approved', 'approved', 'waiting', 'signing']);
            const plan = this.plan(fate, { ...this.content(subject, author, fill, title), ...this.route(subject, author, { signs: fate === 'signing' }) });
            plans.push({ ...plan, link: { documentId: target.id, kind: kind.kind } });
        }

        return plans;
    }
}

/**
 * Has readers open a document, as its page tells the cabinet.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} id The document.
 * @param {string[]} emails Who opens it.
 * @returns {Promise<void>}
 */
async function view(world, organization, id, emails) {
    for (const email of emails) {
        const browser = await at(world, organization, email);
        await browser.json('POST', `/api/v1/documents/${id}/views`, {}, [200, 201, 202, 204]);
    }
}

/**
 * Writes the comments of a document; some are changed or deleted after.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} id The document.
 * @param {{ email: string, body: string, change: number }[]} comments The comments.
 * @returns {Promise<number>} How many were written.
 */
async function discuss(world, organization, id, comments) {
    for (const { email, body, change } of comments) {
        const browser = await at(world, organization, email);
        const address = `/api/v1/documents/${id}/comments`;
        const comment = await browser.post(address, { body });
        if (change < 0.12) {
            await browser.put(`${address}/${comment.id}`, { body: `${body} Уточнення: ідеться про останню редакцію.` });
        } else if (change > 0.93) {
            await browser.delete(`${address}/${comment.id}`);
        }
    }

    return comments.length;
}

/**
 * Refuses a document by one of those it waits for.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} id The document.
 * @param {any} card Its card.
 * @param {string} reason Why.
 * @returns {Promise<void>}
 */
async function refuse(world, organization, id, card, reason) {
    const [awaited] = awaitedOf(card, 'Approve');
    if (!awaited) {
        throw new Error(`nobody is asked to approve ${id} (${card.status})`);
    }

    const { email } = world.people.find(p => p.id === awaited.userId);
    await inTurn(email, async () => (await at(world, organization, email)).post(`/api/v1/documents/${id}/approval-refusal`, { submittedAt: card.submittedAt, reason }));
}

/**
 * Corrects a refused document: its description and its text or file.
 * @param {World} world The cabinet.
 * @param {string} id The document.
 * @param {any} plan The plan.
 * @returns {Promise<void>}
 */
async function correct(world, id, { draft, reason }) {
    const browser = await at(world, draft.organization, draft.author);
    const now = await browser.get(`/api/v1/documents/${id}/edit`);
    const paragraphs = [...draft.paragraphs, '<h2>Зміни після розгляду</h2>', `Враховано зауваження: «${reason}»`];
    await browser.json('PUT', `/api/v1/documents/${id}`, multipart({
        revision: now.revision,
        title: now.title,
        description: 'Виправлена редакція: враховано зауваження учасників маршруту.',
        typeId: now.type.id,
        fields: now.fields.map(({ key, value }) => ({ key, value })),
        tags: now.tags,
        organizationUnitId: now.unit.id,
        stages: stagesOf(world, draft.stages, draft.stageDays),
        submit: false,
        bodyHtml: htmlOf(draft.title, paragraphs),
    }));
    await browser.post(`/api/v1/documents/${id}/composition`);
}

/**
 * Moves the deadline of the current stage.
 * @param {World} world The cabinet.
 * @param {string} id The document.
 * @param {any} plan The plan.
 * @returns {Promise<boolean>} Whether it was moved.
 */
async function moveDeadline(world, id, { draft, delay }) {
    const card = await read(world, draft.organization, draft.author, id);
    const stage = card.stages.find(s => s.isCurrent);
    if (!stage?.dueAt) {
        return false;
    }

    // Another day than the one the stage has already.
    const day = new Date(Date.parse(stage.dueAt) + delay.days * 86_400_000).toISOString().slice(0, 10);
    const browser = await at(world, draft.organization, draft.author);
    await browser.put(`/api/v1/documents/${id}/deadline`, { day, reason: delay.reason, submittedAt: card.submittedAt, stage: stage.number });
    return true;
}

/**
 * Annuls an approved document by an agreement of those who approved it: no signature is needed then.
 * @param {World} world The cabinet.
 * @param {string} id The document.
 * @param {any} plan The plan.
 * @param {number} index The place among the annulled ones: the second one's act is still considered, the third one's is refused.
 * @returns {Promise<void>}
 */
async function annul(world, id, { draft, reason }, index) {
    const browser = await at(world, draft.organization, draft.author);
    const act = await browser.post(`/api/v1/documents/${id}/annulment`, { reason: texts.annulments[index % texts.annulments.length] });
    authors.set(act.id, draft.author);
    if (index % 3 === 0) {
        await finish(world, draft.organization, act.id);
    } else if (index % 3 === 2) {
        await refuse(world, draft.organization, act.id, await read(world, draft.organization, draft.author, act.id), reason);
    }
}

/**
 * Makes one planned document and leads it to its fate.
 * @param {World} world The cabinet.
 * @param {any} plan The plan.
 * @param {number} index Its place among the documents of its fate.
 * @param {(what: string, by?: number) => void} count Counts what was made.
 * @returns {Promise<any>} The document: `{ id, number, code, title, author, status }`.
 */
async function make(world, plan, index, count) {
    const { fate, draft } = plan;
    const { organization, author } = draft;
    const browser = await at(world, organization, author);
    const setStatus = status => browser.put(`/api/v1/documents/${id}/status`, { status });
    const file = plan.upload ? await upload(world, plan.upload, draft) : undefined;
    const { id, number } = await createDraft(world, { ...draft, file, compose: fate !== 'bare' });
    count(file ? `files ${plan.upload}` : fate === 'bare' ? 'awaiting their file' : 'files composed');
    if (fate !== 'bare') {
        for (const annex of plan.annexes) {
            const content = await upload(world, annex.kind, { organization, author, title: annex.title, paragraphs: [`Додаток до документа «${draft.title}».`, ...draft.paragraphs.slice(1, 5)] });
            await browser.json('POST', `/api/v1/documents/${id}/annexes`, multipart({ title: annex.title, file: content }));
            count('annexes');
        }
    }

    if (plan.link) {
        await browser.post(`/api/v1/documents/${id}/links`, plan.link);
        count(`links ${plan.link.kind}`);
    }

    if (fate !== 'draft' && fate !== 'bare') {
        await submit(world, organization, author, id);
        // The decisions go on only after the readers: a participant opens a document before deciding on it.
        await view(world, organization, id, plan.viewers);
        count('views', plan.viewers.length);
        const comments = plan.approvals;
        if (['returned', 'corrected'].includes(fate)) {
            // One approval at most, and never the last one: somebody must be left to refuse.
            const approvers = draft.stages.flat().filter(p => p.role === 'Approve').length;
            const card = await advance(world, organization, id, { most: Math.min(plan.most, approvers - 1), comments });
            await refuse(world, organization, id, card, plan.reason);
        }

        if (fate === 'waiting') {
            const steps = draft.stages.flat().filter(p => p.role === 'Approve' || p.role === 'Acknowledge').length;
            await advance(world, organization, id, { most: Math.min(plan.most, Math.max(0, steps - 1)), comments });
        } else if (['signing', 'approved', 'archived', 'restored', 'annulled'].includes(fate)) {
            await advance(world, organization, id, { comments });
        } else if (fate === 'substituted' && index % 3 !== 2) {
            count(`by a substitute: ${await decide(world, organization, id, plan.substitute)}`);
        } else if (fate === 'corrected') {
            await correct(world, id, plan);
            await submit(world, organization, author, id);
            await advance(world, organization, id, { most: index % 3 === 0 ? 0 : Infinity, comments });
        }

        if (['signing', 'waiting'].includes(fate) && plan.delay && await moveDeadline(world, id, plan)) {
            count('deadlines moved');
        }

        // An archive takes no comments, so they are written before it.
        count('comments', await discuss(world, organization, id, plan.comments));
        if (fate === 'withdrawn') {
            await setStatus('Draft');
        } else if (fate === 'archived' || fate === 'restored') {
            await setStatus('Archived');
            if (fate === 'restored') {
                await browser.post(`/api/v1/documents/${id}/restore`);
            }
        } else if (fate === 'annulled') {
            await annul(world, id, plan, index);
        }
    }

    const { status, registrationNumber } = await read(world, organization, author, id);
    count(`status ${status}`);
    return { id, number: registrationNumber ?? number, code: draft.typeCode, title: draft.title, author, status };
}

/**
 * Who is away today and has a substitute.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @returns {Promise<{ absent: Person, substitute: Person }[]>} The absences.
 */
async function absencesOf(world, organization) {
    const admin = (await world.admin()).in(organization);
    const found = [];
    await world.parallel(world.who(organization), 4, async person => {
        const { absences } = await admin.get(`/api/v1/members/${person.id}/absences`);
        const current = absences.find(a => a.isCurrent);
        const substitute = current && world.people.find(p => p.id === current.substitute.id && p.canSignIn);
        if (substitute) {
            found.push({ absent: person, substitute });
        }
    });
    return found.sort((a, b) => a.absent.email.localeCompare(b.absent.email));
}

/**
 * Makes the documents.
 * @param {World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    for (const [organization, volume] of Object.entries(volumes)) {
        const admin = (await world.admin()).in(organization);
        const types = await typesOf(world, organization, true);
        const groups = await admin.get('/api/v1/signer-groups');
        const absences = await absencesOf(world, organization);
        const planner = new Planner(world, organization, types, groups);
        const counts = new Map();
        const count = (what, by = 1) => by > 0 && counts.set(what, (counts.get(what) ?? 0) + by);
        const made = [];
        const work = (plans, what) => world.parallel(plans, 6, async plan => made.push(await make(world, plan.plan, plan.index, count)), `${organization} ${what}`);
        const numbered = plans => plans.map((plan, index) => ({ plan, index }));

        const plans = ['approved', 'signing', 'waiting', 'draft', 'bare', 'returned', 'corrected', 'withdrawn', 'archived', 'restored', 'annulled']
            .flatMap(fate => numbered(planner.several(fate, world.count(volume[fate]))).map(p => (fate === 'bare' ? { ...p, plan: { ...p.plan, upload: null } } : p)));
        if (volume.manyApprovals) {
            plans.push(...numbered(planner.waitingFor(world.count(volume.manyApprovals), world.person('head.fin@odc.local'), 'Approve')));
            plans.push(...numbered(planner.waitingFor(world.count(volume.manySignatures), planner.chief, 'Sign')));
        }

        plans.push(...numbered(planner.substituted(world.count(volume.substituted), absences)));
        // The kinds of documents come mixed in the register, not in rows of one state.
        await work(world.some(plans, plans.length), 'documents');
        made.sort((a, b) => a.title.localeCompare(b.title) || a.author.localeCompare(b.author));
        await work(numbered(planner.linked(world.count(volume.linked), [...made])), 'linked documents');
        world.log(`  ${organization}: ${made.length} documents by ${new Set(made.map(d => d.author)).size} authors (${absences.length} people away, ${groups.length} groups, ${types.length} types)`);
        world.log(`  ${organization}: ${[...counts].sort(([a], [b]) => a.localeCompare(b)).map(([what, number]) => `${what} ${number}`).join(', ')}`);
    }
}
