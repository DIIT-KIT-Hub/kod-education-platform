// The cabinet's announcements with pictures and what people say about them. The API publishes an article at the moment
// it is saved and takes no other date, so all of them are of today; they are published in the order of the list.
import { form, png, types } from '../lib/files.mjs';
import { Dice, grant, staff } from '../lib/talk-common.mjs';
import { additions, answers, articles, exchanges, openers } from '../lib/talk-news.mjs';

/** The reactions with how often each is chosen. */
const reactions = ['Like', 'Like', 'Like', 'Like', 'Like', 'Love', 'Love', 'Clap', 'Clap', 'Celebrate', 'Laugh', 'Wow', 'Thinking', 'Dislike', 'Sad'];

/**
 * Uploads a picture of an article.
 * @param {import('../lib/client.mjs').Browser} browser The author.
 * @param {string} seed What the picture follows.
 * @returns {Promise<{ url: string, thumbnailUrl: string, width: number, height: number }>} The stored picture.
 */
const upload = (browser, seed) => browser.post('/api/v1/media', form('file', png(seed, 1000, 560), 'ilustratsiia.png', types.png));

/**
 * Puts the pictures into a body.
 * @param {import('../lib/client.mjs').Browser} browser The author.
 * @param {import('../lib/talk-news.mjs').Article} article The article.
 * @returns {Promise<string>} The body in the editor's markup.
 */
async function illustrate(browser, article) {
    let body = article.body;
    for (let i = 0; body.includes('[[image]]'); i++) {
        const { url, width, height } = await upload(browser, `${article.title} ${i}`);
        body = body.replace('[[image]]', `<img src="${url}" width="${width}" height="${height}" alt="Ілюстрація до новини">`);
    }

    if (body.includes('[[gallery]]')) {
        const tiles = [];
        for (let i = 0; i < 4; i++) {
            const { url, thumbnailUrl, width, height } = await upload(browser, `${article.title} gallery ${i}`);
            tiles.push(`<img src="${thumbnailUrl}" data-full="${url}" width="${width}" height="${height}" alt="Фото ${i + 1}">`);
        }

        body = body.replace('[[gallery]]', `<div data-type="gallery">${tiles.join('')}</div>`);
    }

    return body;
}

/**
 * Writes the articles.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
async function publish(world) {
    const admin = await world.admin();
    const known = new Set((await admin.all('/api/v1/news?IncludeDrafts=true')).map(a => a.title));
    const editors = [world.person('sysadmin@odc.local')];
    for (const person of staff(world, 'ORG', ['COMM']).filter(p => p.positions.length === 1)) {
        if (await grant(world, person, ['news.manage'])) {
            editors.push(person);
        }
    }

    const dice = new Dice('news');
    const chosen = dice.some(articles.map((_, i) => i), world.count(articles.length)).sort((a, b) => a - b).map(i => articles[i]);
    // One after another: the list shows the newest first, so the order is the order of the publications.
    await world.parallel(chosen.filter(a => !known.has(a.title)), 1, async article => {
        const browser = await world.as(dice.pick(editors).email);
        const body = await illustrate(browser, article);
        const { id } = await browser.post('/api/v1/news', {
            title: article.title,
            summary: article.summary,
            body,
            category: article.category,
            isPinned: article.pinned ?? false,
            publish: !article.draft,
            removeCover: false,
            allowComments: !article.quiet,
        });
        if (article.cover) {
            await browser.json('PUT', `/api/v1/news/${id}/cover`, form('file', png(`${article.title} cover`, 1200, 630), 'obkladynka.png', types.png));
        }
    }, 'articles');
}

/**
 * Writes a discussion: single comments with answers, and exchanges that go deep.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @param {{ id: string, title: string }} article The article.
 * @param {import('../lib/world.mjs').Person[]} people The readers who write.
 * @param {number} size About how many comments.
 * @param {Record<string, number>} made The counts, added to.
 * @returns {Promise<void>}
 */
async function discuss(world, article, people, size, made) {
    const dice = new Dice(`discussion ${article.title}`);
    const crowd = dice.some(people, Math.min(people.length, Math.max(8, Math.round(size * 0.7))));
    const root = `/api/v1/news/${article.id}/comments`;
    const comments = [];
    const first = dice.some(openers);
    const talks = dice.some(exchanges);
    const write = async (person, text, parent = null) => {
        const body = dice.write(text);
        const done = await world.attempt(`comment on «${article.title}»`, async () =>
            await (await world.as(person.email)).post(root, { body, parentId: parent?.id ?? null }));
        if (!done) {
            return null;
        }

        const comment = { id: done.id, person, body, answered: false };
        if (parent) {
            parent.answered = true;
        }

        comments.push(comment);
        return comment;
    };
    while (comments.length < size) {
        const before = comments.length;
        if (talks.length > 0 && dice.chance(0.2)) {
            const pair = dice.some(crowd, 3);
            let last = null;
            for (const [i, line] of talks.pop().entries()) {
                // Two people talk, and now and then a third one answers in the place of the second.
                last = await write(i % 2 === 0 ? pair[0] : pair[dice.chance(0.25) ? 2 : 1], line, last) ?? last;
            }
        } else if (first.length > 0 && (comments.length === 0 || dice.chance(0.45))) {
            await write(dice.pick(crowd), first.pop());
        } else if (comments.length > 0) {
            const parent = dice.pick(comments.slice(-15));
            await write(dice.pick(crowd.filter(p => p !== parent.person)), dice.pick(answers), parent);
        }

        if (comments.length === before && first.length === 0 && comments.length === 0) {
            break;
        }
    }

    made.comments = (made.comments ?? 0) + comments.length;
    for (const comment of comments) {
        for (const person of dice.chance(0.4) ? dice.some(crowd.filter(p => p !== comment.person), dice.between(1, 6)) : []) {
            await world.attempt('reaction to a comment', async () => {
                await (await world.as(person.email)).post(`${root}/${comment.id}/reactions/${dice.pick(reactions)}`);
                made['comment reactions'] = (made['comment reactions'] ?? 0) + 1;
            });
        }

        const fate = dice.random();
        if (fate < 0.05) {
            await world.attempt('edited comment', async () => {
                await (await world.as(comment.person.email)).put(`${root}/${comment.id}`, { body: comment.body + dice.pick(additions) });
                made.edited = (made.edited ?? 0) + 1;
            });
        } else if (fate < (comment.answered ? 0.09 : 0.06)) {
            await world.attempt('deleted comment', async () => {
                await (await world.as(comment.person.email)).delete(`${root}/${comment.id}`);
                made.deleted = (made.deleted ?? 0) + 1;
            });
        }
    }
}

/**
 * Fills the news.
 * @param {import('../lib/world.mjs').World} world The cabinet.
 * @returns {Promise<void>}
 */
export async function run(world) {
    await publish(world);
    const admin = await world.admin();
    const listed = (await admin.all('/api/v1/news')).filter(a => a.publishedAt);
    const people = world.people.filter(p => p.canSignIn && p.email.endsWith('@odc.local'));
    const made = {};
    const dice = new Dice('readers');
    await world.parallel(people, 5, async (person, index) => {
        const own = new Dice(`reader ${person.email}`);
        const browser = await world.as(person.email);
        for (const article of listed) {
            if (own.chance(index % 9 === 0 ? 0.25 : 0.8)) {
                await browser.post(`/api/v1/news/${article.id}/views`);
                made.views = (made.views ?? 0) + 1;
                // A second click of the same reaction takes it back, so a repeated run asks for the present one first.
                if (own.chance(0.3)) {
                    const { summary } = await browser.get(`/api/v1/news/${article.id}/discussion?page=1&pageSize=1`).then(d => ({ summary: d.reactions }));
                    if (!summary?.mine) {
                        await browser.post(`/api/v1/news/${article.id}/reactions/${own.pick(reactions)}`);
                        made['article reactions'] = (made['article reactions'] ?? 0) + 1;
                    }
                }
            }
        }
    }, 'readers');

    const open = [];
    for (const article of listed) {
        const discussion = await admin.get(`/api/v1/news/${article.id}/discussion?page=1&pageSize=1`);
        if (discussion.canComment && discussion.commentCount === 0) {
            open.push(article);
        }
    }

    // Some articles are talked about much more than the others.
    const weights = open.map(() => dice.pick([0.4, 0.7, 1, 1, 1.3, 2.2]));
    const total = weights.reduce((sum, w) => sum + w, 0);
    const authors = dice.some(people, 85);
    await world.parallel(open, 4, (article, i) => discuss(world, article, authors, Math.max(3, Math.round(world.count(700) * weights[i] / total)), made), 'discussions');
    world.log(`  news: ${Object.entries(made).map(([what, number]) => `${what} ${number}`).join(', ')}`);
}
