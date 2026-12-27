// Citizens' appeals and requests for public information of made up people: topics, non-working days, appeals of every
// kind and way in every state, with their scans and the answers. Nobody's data is erased here.
import { at } from '../lib/documents-core.mjs';
import { createDraft, makeCompleted, submit } from '../lib/documents.mjs';
import { form, png, types } from '../lib/files.mjs';
import { addDays, day, keepersOf, madeUpAddress, madeUpPerson, madeUpPhone, plan, spread, written } from '../lib/records-data.mjs';

/** @typedef {import('../lib/world.mjs').World} World */

/** How many appeals each organization gets at scale 1. */
const volumes = { ORG: 92, FUND: 20, NORD: 12 };

/** What the appeals are about: the topic, whether it is offered still, and subjects of it. */
const topics = [
    ['Благоустрій території', ['Освітлення двору біля адміністративної будівлі', 'Пошкоджена огорожа та повалене дерево', 'Облаштування пандуса біля входу']],
    ['Графік прийому відвідувачів', ['Прохання продовжити прийом у вечірні години', 'Довге очікування в черзі', 'Попередній запис телефоном']],
    ['Якість обслуговування', ['Неввічливе спілкування на рецепції', 'Подяка працівникам відділу обслуговування', 'Несвоєчасна відповідь на лист']],
    ['Видача довідок і копій', ['Отримання копії наказу про роботу', 'Довідка про стаж за попередні роки', 'Помилка в прізвищі у виданій довідці']],
    ['Трудові відносини', ['Розрахунок при звільненні', 'Умови праці в приміщенні складу', 'Прийняття на роботу за оголошенням']],
    ['Навчання та курси', ['Запис на вечірні курси', 'Повернення оплати за скасоване заняття', 'Розклад занять для дорослих']],
    ['Доступність для людей з інвалідністю', ['Кнопка виклику біля входу', 'Місце для паркування', 'Супровід під час відвідування']],
    ['Комунальні питання', ['Шум від вентиляційної системи', 'Затоплення сусіднього приміщення', 'Вивезення сміття']],
    ['Використання коштів', ['Витрати на ремонт приміщень', 'Вартість закупівлі меблів', 'Перелік укладених договорів за квартал']],
    ['Робота сайту та електронних послуг', ['Не працює форма запису', 'Застарілі контакти на сайті', 'Пропозиція додати розділ із запитаннями']],
    ['Участь у заходах', ['Умови участі в ярмарку', 'Запрошення громадських організацій', 'Дата проведення дня відкритих дверей']],
    ['Оренда приміщень', ['Оренда зали для зборів мешканців', 'Умови користування майданчиком', 'Продовження договору оренди']],
    ['Транспорт і паркування', ['Заїзд службових автомобілів у двір', 'Розмітка на парковці', 'Під\'їзд для швидкої допомоги']],
    ['Соціальна підтримка', ['Допомога родині з трьома дітьми', 'Пільгове відвідування занять', 'Матеріальна допомога колишньому працівнику']],
    ['Інше', ['Знайдені речі відвідувача', 'Прохання про особистий прийом керівника', 'Архівні відомості про будівлю']],
];
const retiredTopics = ['Питання опалювального сезону', 'Перейменування підрозділів'];
const categories = ['Пенсіонер', 'Багатодітна сім\'я', 'Особа з інвалідністю', 'Учасник бойових дій', 'Внутрішньо переміщена особа', 'Студент', 'Одинока мати'];
const forwarders = ['Зразкова міська рада', 'Вишнедолинська селищна рада', 'Озерногайська районна адміністрація', 'Гаряча лінія міста Зразкове'];
const addressees = ['Комунальне підприємство «Зразкове тепло»', 'Вишнедолинська селищна рада', 'Озерногайська районна адміністрація', 'Управління благоустрою міста Зразкове'];
const summaries = [
    'Заявник описує ситуацію, що склалася протягом останнього місяця, і просить повідомити про вжиті заходи письмово.',
    'Просить розглянути питання по суті та надати відповідь на поштову адресу. До звернення додано дві фотографії.',
    'Повідомляє, що звертався усно, проте питання не вирішено. Просить призначити відповідальну особу.',
    'Викладає пропозиції щодо поліпшення роботи та готовий узяти участь в обговоренні.',
    'Просить роз\'яснити порядок дій і перелік потрібних документів.',
];
const extensionReasons = [
    'Потрібно отримати відомості від іншого підрозділу та перевірити архівні справи.',
    'Необхідний виїзд на місце, який заплановано на наступний тиждень.',
    'Обсяг запитаних відомостей значний, триває їх узагальнення.',
];
const assignmentNotes = ['Прошу підготувати відповідь за три дні до строку.', 'Зв\'яжіться із заявником телефоном і уточніть обставини.', 'Питання повторне, перевірте попередню відповідь.', null];
const closingNotes = [
    'Відповідь надіслано поштою рекомендованим листом.',
    'Заявнику надано роз\'яснення телефоном, письмової відповіді не потребує.',
    'Відповідь надіслано на електронну пошту заявника.',
    'Питання вирішено під час особистого прийому.',
];
const reopeningReasons = ['Заявник повідомив про нові обставини.', 'У відповіді не розглянуто друге питання звернення.'];
const answers = [
    'Ваше звернення розглянуто. Повідомляємо, що порушене питання перевірено працівниками відповідального підрозділу.',
    'Дякуємо за небайдужість. За результатами перевірки складено план робіт, виконання якого контролює керівник підрозділу.',
    'Повідомляємо, що запитані відомості наведено нижче. Додаткові копії можна отримати в канцелярії в години прийому.',
    'Роз\'яснюємо порядок розв\'язання порушеного питання та перелік документів, які слід подати.',
];

/** The time of day in Kyiv, `HH:mm`. */
const hourFormat = new Intl.DateTimeFormat('en-GB', { timeZone: 'Europe/Kyiv', hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });

/** The courses the appeals take and how many of 96 take each. */
const courses = plan({
    registered: 9, assigned: 22, extended: 9, soon: 8, overdue: 6, urgent: 4, redirected: 6, drafted: 4, answered: 7, closed: 9, told: 9, anonymous: 4, reopened: 3, returned: 4,
});

/**
 * The days without work until the end of the next year.
 * @returns {{ day: string, name: string }[]} The days.
 */
function nonWorkingDays() {
    const year = Number(day().slice(0, 4)) + 1;
    // Easter by the Julian calendar (Meeus), thirteen days later by the Gregorian one until 2099.
    const d = (19 * (year % 19) + 15) % 30;
    const e = (2 * (year % 4) + 4 * (year % 7) - d + 34) % 7;
    const place = d + e + 114;
    const easter = addDays(`${year}-${String(Math.floor(place / 31)).padStart(2, '0')}-${String((place % 31) + 1).padStart(2, '0')}`, 13);
    return [
        { day: `${year - 1}-12-25`, name: 'Різдво Христове' },
        { day: `${year}-01-01`, name: 'Новий рік' },
        { day: `${year}-03-08`, name: 'Міжнародний жіночий день' },
        { day: easter, name: 'Великдень' },
        { day: addDays(easter, 1), name: 'Перенесений вихідний після Великодня' },
        { day: `${year}-05-01`, name: 'День праці' },
        { day: `${year}-05-08`, name: 'День пам\'яті та перемоги' },
        { day: addDays(easter, 49), name: 'Трійця' },
        { day: `${year}-06-28`, name: 'День Конституції України' },
        { day: `${year}-07-15`, name: 'День Української Державності' },
        { day: `${year}-08-24`, name: 'День Незалежності України' },
        { day: `${year}-10-01`, name: 'День захисників і захисниць України' },
        { day: `${year}-12-25`, name: 'Різдво Христове' },
    ].filter((item, index, all) => all.findIndex(other => other.day === item.day) === index);
}

/**
 * Makes the topics and the non-working days that are not there yet.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @returns {Promise<any[]>} The active topics.
 */
async function makeCatalogs(world, organization) {
    const browser = await at(world, organization, keepersOf(world, organization)[0].email);
    const known = new Set((await browser.all('/api/v1/appeal-topics')).map(t => t.name));
    const wanted = [...topics.map(([name]) => name), ...retiredTopics].map((name, index) => ({ name, sortOrder: (index + 1) * 10 })).filter(t => !known.has(t.name));
    await world.parallel(wanted, 1, topic => browser.post('/api/v1/appeal-topics', topic), `${organization} topics of appeals`);
    const all = await browser.all('/api/v1/appeal-topics');
    for (const { id, name, sortOrder } of all.filter(t => t.isActive && retiredTopics.includes(t.name))) {
        await world.attempt(`${organization}: the topic ${name}`, () => browser.put(`/api/v1/appeal-topics/${id}`, { name, sortOrder, isActive: false }));
    }

    const days = new Set((await browser.all('/api/v1/non-working-days')).map(d => d.day));
    await world.parallel(nonWorkingDays().filter(d => !days.has(d.day)), 1, item => browser.post('/api/v1/non-working-days', item), `${organization} non-working days`);
    return all.filter(t => t.isActive && !retiredTopics.includes(t.name));
}

/**
 * The absent people of an organization with their substitutes, to give them an appeal their substitutes will see.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @returns {Promise<import('../lib/world.mjs').Person[]>} The people absent today.
 */
async function findAbsent(world, organization) {
    const admin = (await world.admin()).in(organization);
    const absent = [];
    await world.parallel(world.who(organization), 4, async person => {
        const { absences } = await admin.get(`/api/v1/members/${person.id}/absences`);
        if (absences.some(a => a.isCurrent)) {
            absent.push(person);
        }
    });
    return absent.sort((a, b) => a.email.localeCompare(b.email));
}

/**
 * Draws everything about an appeal beforehand: what runs at once must not draw, or the runs would differ.
 * @param {World} world The cabinet.
 * @param {string} course The course it takes.
 * @param {any} place Who and what the organization offers: `clerks` with their units, `units`, `topics`, `absent`, `organization`.
 * @param {number} index Its place in the list.
 * @returns {any} The appeal.
 */
function describeAppeal(world, course, place, index) {
    const { organization } = place;
    const clerk = place.clerks[index % place.clerks.length];
    // The days of an ordinary appeal begin with its registration, today: only a request may be near its end or late.
    const isRequest = ['soon', 'overdue', 'urgent'].includes(course) || (!['anonymous', 'redirected', 'returned'].includes(course) && world.chance(0.2));
    const kind = isRequest ? 'InformationRequest' : world.pick(['Statement', 'Statement', 'Statement', 'Complaint', 'Complaint', 'Proposal']);
    const way = course === 'urgent' ? 'Email' : world.pick(['InPerson', 'Post', 'Post', 'Email', 'Email', 'Phone', 'Electronic', 'Forwarded']);
    // An urgent request came in at half past eight: before that hour of today it came in yesterday.
    const isEarly = hourFormat.format(new Date()) < '08:35';
    const daysAgo = {
        overdue: world.between(12, 24), soon: world.between(4, 6), urgent: Math.max(world.between(0, 1), isEarly ? 1 : 0), redirected: world.between(0, 2),
    }[course] ?? world.between(0, isRequest ? 2 : 9);
    const receivedOn = day(-daysAgo);
    const applicant = madeUpPerson(world);
    const topic = world.pick(topics);
    const isAnonymous = course === 'anonymous';
    const executor = place.absent.length > 0 && course === 'assigned' && index % 4 === 0
        ? world.pick(place.absent)
        : world.pick(world.who(organization).filter(p => !p.worksIn(organization, 'head', 'system-admin')));
    const unitId = executor.positions.find(p => p.organization === organization).unitId;
    const hasExecutor = !['registered', 'anonymous', 'redirected', 'returned'].includes(course);
    const approvers = world.who(organization, 'head', 'deputy-head', 'head-of-unit').filter(p => p !== executor);
    return {
        course,
        index,
        clerk: clerk.email,
        executor: executor.email,
        approver: world.pick(approvers).email,
        // Some executors are named at the registration, the others by an assignment after it.
        assignment: hasExecutor && index % 2 === 0 ? { unitId, executorId: executor.id, isControlled: world.chance(0.3), note: world.pick(assignmentNotes) } : null,
        applicant,
        hasScan: way !== 'Phone' && world.chance(0.35),
        redirect: { addressee: world.pick(addressees), day: day(), informedOn: day(), note: 'Порушене питання належить до повноважень іншого органу, заявника повідомлено.' },
        extension: { reason: world.pick(extensionReasons), share: world.between(3, 10) / 10 },
        // An appeal drawn up wrongly goes back to its applicant; the cabinet only records it.
        returning: { reason: 'Improper', day: day(), explanation: 'У зверненні немає підпису заявника. Його повернуто з роз\'ясненням, як оформити звернення.' },
        outcome: world.pick(['Satisfied', 'Satisfied', 'Explained', 'Explained', 'Refused', 'Other']),
        note: world.pick(closingNotes),
        reopening: world.pick(reopeningReasons),
        text: world.pick(answers),
        body: {
            kind,
            way,
            receivedOn,
            receivedTime: course === 'urgent' ? '08:30:00' : null,
            isSimple: !isRequest && world.chance(0.2),
            isUrgent: course === 'urgent',
            isCollective: world.chance(0.08),
            isRepeated: world.chance(0.1),
            isAnonymous,
            applicantName: isAnonymous ? null : applicant.name,
            applicantAddress: isAnonymous ? null : madeUpAddress(world, true),
            applicantPhone: isAnonymous || world.chance(0.4) ? null : madeUpPhone(world),
            applicantEmail: !isAnonymous && ['Email', 'Electronic'].includes(way) ? `zaiavnyk${index + 1}@poshta.example` : null,
            socialCategory: isAnonymous || world.chance(0.6) ? null : world.pick(categories),
            forwardedBy: way === 'Forwarded' ? world.pick(forwarders) : null,
            forwardedNumber: way === 'Forwarded' ? `${world.between(10, 900)}/02-1${world.between(0, 9)}` : null,
            subject: world.pick(topic[1]),
            summary: world.pick(summaries),
            topicId: place.topics.find(t => t.name === topic[0])?.id ?? null,
            registrationUnitId: clerk.unitId,
            responsibleUnitId: hasExecutor && index % 2 === 1 ? unitId : null,
            executorId: hasExecutor && index % 2 === 1 ? executor.id : null,
            isControlled: hasExecutor && index % 2 === 1 && world.chance(0.3),
        },
    };
}

/**
 * Registers the scan of an appeal as an incoming document and adds it to the appeal.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any} appeal The appeal with its `id`.
 * @param {any} place What the organization offers: `letterType`, `journals`.
 * @param {(change: (browser: any, revision: number) => Promise<any>) => Promise<any>} change Changes the appeal as its clerk.
 * @returns {Promise<void>}
 */
async function addScan(world, organization, appeal, place, change) {
    const browser = await at(world, organization, appeal.clerk);
    const unitId = appeal.body.registrationUnitId;
    const journal = place.journals.find(j => j.unitIds.includes(unitId));
    if (!journal) {
        throw new Error('no journal of incoming documents takes the unit of the clerk');
    }

    const { id } = await browser.json('POST', '/api/v1/incoming-documents', form(
        'file', png(`scan ${organization} ${appeal.index}`, 420, 594), `звернення-${appeal.index + 1}.png`, types.png,
        {
            title: `Скан звернення: ${appeal.body.subject.toLowerCase()}`,
            typeId: place.letterType,
            organizationUnitId: unitId,
            journalId: journal.id,
            correspondentName: appeal.body.isAnonymous ? 'Без підпису' : 'Заявник (фізична особа)',
            way: { InPerson: 'InPerson', Email: 'Email', Electronic: 'ElectronicSystem' }[appeal.body.way] ?? 'Post',
            sheetCount: 1 + (appeal.index % 4),
        }));
    await change((clerk, revision) => clerk.post(`/api/v1/appeals/${appeal.id}/files`, { documentId: id, revision }));
}

/**
 * Registers an appeal and takes it along its course.
 * @param {World} world The cabinet.
 * @param {string} organization The organization's code.
 * @param {any} appeal The appeal.
 * @param {any} place What the organization offers.
 * @param {Record<string, number>} made What was made, by kinds.
 * @returns {Promise<void>}
 */
async function makeAppeal(world, organization, appeal, place, made) {
    const { course } = appeal;
    const clerk = await at(world, organization, appeal.clerk);
    appeal.id = (await clerk.post('/api/v1/appeals', appeal.body)).id;
    const address = `/api/v1/appeals/${appeal.id}`;
    // Each change names the revision it was made on.
    const change = async (step, browser = clerk) => step(browser, (await browser.get(address)).revision);
    const close = body => change((browser, revision) => browser.post(`${address}/closing`, { ...body, outcome: appeal.outcome, revision }));
    made[course] = (made[course] ?? 0) + 1;
    if (appeal.hasScan) {
        await addScan(world, organization, appeal, place, change);
        made.scans = (made.scans ?? 0) + 1;
    }

    if (appeal.assignment) {
        await change((browser, revision) => browser.put(`${address}/assignment`, { ...appeal.assignment, revision }));
    }

    if (course === 'extended') {
        const card = await clerk.get(address);
        const most = (Date.parse(card.rights.extendUntil) - Date.parse(card.dueOn)) / 86_400_000;
        await clerk.post(`${address}/extension`, {
            dueOn: addDays(card.dueOn, Math.max(1, Math.floor(most * appeal.extension.share))), reason: appeal.extension.reason, informedOn: day(), revision: card.revision,
            // A request names the ground the law gives, an appeal who decided.
            ...(card.kind === 'InformationRequest' ? { ground: 'LargeVolume' } : { decidedBy: 'Керівник організації' }),
        });
    } else if (course === 'returned') {
        await change((browser, revision) => browser.post(`${address}/return`, { ...appeal.returning, revision }));
    } else if (course === 'redirected') {
        await change((browser, revision) => browser.post(`${address}/redirection`, { ...appeal.redirect, revision }));
    } else if (course === 'told' || course === 'reopened') {
        await close({ answeredOn: day(), note: appeal.note });
        if (course === 'reopened') {
            await change((browser, revision) => browser.post(`${address}/reopening`, { reason: appeal.reopening, revision }));
        }
    } else if (['drafted', 'answered', 'closed'].includes(course)) {
        const letter = {
            organization,
            author: appeal.executor,
            typeCode: 'Letter',
            title: `Відповідь на звернення: ${appeal.body.subject.toLowerCase()}`,
            paragraphs: [appeal.text, `Звернення надійшло ${written(appeal.body.receivedOn)}.`, 'У разі незгоди з відповіддю Ви можете звернутися повторно або записатися на особистий прийом.'],
            stages: [[{ email: appeal.approver, role: 'Approve' }]],
        };
        const { id: documentId } = await (course === 'drafted' ? createDraft(world, letter) : makeCompleted(world, letter));
        if (course === 'drafted') {
            await submit(world, organization, appeal.executor, documentId);
        }

        await change((browser, revision) => browser.put(`${address}/answer`, { documentId, revision }), await at(world, organization, appeal.executor));
        if (course === 'closed') {
            await close({ answeredOn: null, note: null });
        }
    }
}

/**
 * Fills the appeals of every organization.
 * @param {World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    for (const [organization, count] of Object.entries(volumes)) {
        const active = await makeCatalogs(world, organization);
        const clerks = [];
        for (const person of keepersOf(world, organization)) {
            const { registrationUnits } = await (await at(world, organization, person.email)).get('/api/v1/appeals/options');
            const own = person.positions.find(p => p.organization === organization && registrationUnits.some(u => u.id === p.unitId));
            if (own) {
                clerks.push({ email: person.email, unitId: own.unitId });
            }
        }

        const incoming = await (await at(world, organization, clerks[0].email)).get('/api/v1/incoming-documents/options');
        const letter = (await (await world.admin()).in(organization).get('/api/v1/document-types/all')).find(t => t.code === 'Letter');
        const place = { organization, clerks, topics: active, absent: await findAbsent(world, organization), journals: incoming.journals, letterType: letter.id };
        const appeals = spread(courses, world.count(count)).map((course, index) => describeAppeal(world, course, place, index));
        const made = {};
        await world.parallel(appeals, 5, appeal => makeAppeal(world, organization, appeal, place, made), `${organization} appeals`);
        world.log(`  ${organization} appeals by course: ${Object.entries(made).map(([kind, number]) => `${kind} ${number}`).join(', ')}; absent executors to choose from: ${place.absent.length}`);
    }
}
