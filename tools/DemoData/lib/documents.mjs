// Documents as the people of the demo cabinet make them: a draft with its file and route, its sending, the decisions
// of its participants. Nothing here signs: a step of the role `Sign` stays waiting.
//
// const { id, number, status } = await makeCompleted(world, {
//     organization: 'ORG', author: 'clerk@odc.local', title: 'Наказ про …', paragraphs: ['…', '<ol><li>…</li></ol>'],
//     typeCode: 'Order', stages: [[{ email: 'head.it@odc.local', role: 'Approve' }], [{ email: 'director@odc.local', role: 'Approve' }]],
// });
import { advance, at, authors, decide, fieldsOf, htmlOf, multipart, stagesOf, typeOf, unitOf } from './documents-core.mjs';

/** @typedef {import('./world.mjs').World} World */
/** @typedef {{ email: string, role: 'Sign' | 'Approve' | 'Acknowledge' | 'Inform' }} Participant */
/**
 * @typedef {{
 *     organization: string,
 *     author: string,
 *     title: string,
 *     paragraphs?: string[],
 *     file?: { name: string, data: Buffer, type: string },
 *     typeCode?: string,
 *     unitCode?: string,
 *     stages: Participant[][],
 *     stageDays?: (number | null)[],
 *     description?: string,
 *     tags?: string[],
 *     fields?: Record<string, unknown>,
 *     compose?: boolean,
 * }} Draft
 * The defaults: the type `Other`, the unit of the author's main position in the organization, a short text, and a
 * fitting value for every required field of the type that `fields` leaves out. A paragraph that begins with a tag is HTML
 * of the editor (p, h1–h3, strong, em, u, ul, ol, table). A participant may also be `{ groupId, role }` or
 * `{ unitId, roleId, role }`: a group, or the holders of a role in a unit. `compose: false`
 * leaves a draft awaiting the file of its text.
 */

/**
 * Makes a draft with its file.
 * @param {World} world The cabinet.
 * @param {Draft} draft The document.
 * @returns {Promise<{ id: string, number: string | null }>} The document; no number while its type gives it at the registration.
 */
export async function createDraft(world, draft) {
    const browser = await at(world, draft.organization, draft.author);
    const type = await typeOf(world, draft.organization, draft.typeCode ?? 'Other');
    const text = draft.paragraphs?.length ? draft.paragraphs : ['Документ підготовлено для розгляду учасниками маршруту.'];
    const { id } = await browser.json('POST', '/api/v1/documents', multipart({
        title: draft.title,
        description: draft.description,
        typeId: type.id,
        fields: fieldsOf(type, draft.fields ?? {}, draft.title),
        tags: draft.tags,
        organizationUnitId: unitOf(world, draft.organization, draft.author, draft.unitCode),
        stages: stagesOf(world, draft.stages ?? [], draft.stageDays),
        submit: false,
        ...(draft.file ? { file: draft.file } : { bodyHtml: htmlOf(draft.title, text) }),
    }));
    authors.set(id, draft.author);
    if (!draft.file && draft.compose !== false) {
        await browser.post(`/api/v1/documents/${id}/composition`);
    }

    return { id, number: (await browser.get(`/api/v1/documents/${id}`)).registrationNumber };
}

/**
 * Sends a draft or a returned document along its route.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} author The author's address.
 * @param {string} id The document.
 * @returns {Promise<void>}
 */
export async function submit(world, organization, author, id) {
    authors.set(id, author);
    // A sending names what the author was shown: the revision of the document and of its annexes.
    const { revision, annexRevisions } = await read(world, organization, author, id);
    await (await at(world, organization, author)).put(`/api/v1/documents/${id}/status`, { status: 'InSigning', revision, annexRevisions });
}

/**
 * The decision of a participant the document waits for: an approval or an acknowledgement of the sending shown.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} id The document.
 * @param {string} email The participant (or whoever stands in for one who is absent).
 * @returns {Promise<'approved' | 'acknowledged' | 'none'>} What was done; nothing when it waits for no such decision of theirs.
 */
export function act(world, organization, id, email) {
    return decide(world, organization, id, email);
}

/**
 * Has everybody the document waits for approve or acknowledge it, stage after stage.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} id The document.
 * @returns {Promise<string>} The status it ends with: `Approved`, or `InSigning` while it waits for a signer.
 */
export async function finish(world, organization, id) {
    return (await advance(world, organization, id)).status;
}

/**
 * Makes a document whose route is over: a draft, sent and approved by everybody. For routes without signers.
 * @param {World} world The cabinet.
 * @param {Draft} draft The document.
 * @returns {Promise<{ id: string, number: string | null, status: string }>} The document (`Approved`).
 */
export async function makeCompleted(world, draft) {
    const { id, number } = await createDraft(world, draft);
    await submit(world, draft.organization, draft.author, id);
    const status = await finish(world, draft.organization, id);
    // A type numbered at its registration may have got its number as the route ended.
    return { id, number: number ?? (await read(world, draft.organization, draft.author, id)).registrationNumber, status };
}

/**
 * Reads the card of a document.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {string} email Who reads it.
 * @param {string} id The document.
 * @returns {Promise<any>} The card as that person sees it (`DocumentDetailsDto`).
 */
export async function read(world, organization, email, id) {
    return (await at(world, organization, email)).get(`/api/v1/documents/${id}`);
}
