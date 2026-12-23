import { allowedMistakes, isStopWord, mistakesBetween, normalize, stemOf, synonymsOf, tokensOf, type Token } from "./searchWords";

/**
 * A subheading of a page.
 */
export interface SearchHeading {
    /** Its anchor. */
    readonly id: string;
    /** Its text. */
    readonly text: string;
    /** Where it ends in the text of the page (its section begins there), when known. */
    readonly end?: number;
}

/**
 * The searchable text of one page of the manual.
 */
export interface SearchDocument {
    /** The topic or the chapter. */
    readonly id: string;
    /** Whether it is the page of a whole chapter (a list of its topics); such a page gives way to the topics. */
    readonly isChapter?: boolean;
    /** The title of the chapter the page belongs to; empty for the page of a chapter. */
    readonly chapter: string;
    /** The title of the page. */
    readonly title: string;
    /** What the reader finds on the page, in one sentence. */
    readonly summary: string;
    /** The subheadings in order. */
    readonly headings: readonly SearchHeading[];
    /** The whole text of the page. */
    readonly text: string;
}

/**
 * A piece of a snippet.
 */
export interface SnippetPart {
    /** The text. */
    readonly text: string;
    /** Whether it is a word that was looked for. */
    readonly match: boolean;
}

/**
 * A page that matches a search, with the place to show.
 */
export interface SearchHit {
    /** The topic or the chapter. */
    readonly id: string;
    /** Whether it is the page of a whole chapter. */
    readonly isChapter: boolean;
    /** The title of the chapter the page belongs to; empty for the page of a chapter. */
    readonly chapter: string;
    /** The title of the page. */
    readonly title: string;
    /** The subheading that says more about the query than the title does, if any (the result leads there). */
    readonly heading?: { readonly id: string; readonly text: string };
    /** The text around the best match, else the summary. */
    readonly snippet: readonly SnippetPart[];
    /** The relevance (higher first). */
    readonly score: number;
}

/**
 * The answer to a query.
 */
export interface SearchResults {
    /** The best pages. */
    readonly hits: readonly SearchHit[];
    /** How many pages match in all. */
    readonly total: number;
    /** The query with its misspelt words corrected, when the pages were found by it; null when it was taken as typed. */
    readonly corrected: string | null;
}

/**
 * The answer to a query without results.
 */
export const noResults: SearchResults = { hits: [], total: 0, corrected: null };

/**
 * A different word of the manual.
 */
interface IndexedWord {
    /** The word as {@link Token.key}. */
    readonly key: string;
    /** Its stem. */
    readonly stem: string;
    /** On how many pages it stands. */
    readonly pages: number;
}

/**
 * A text prepared for the search.
 */
interface Field {
    /** The text as it is shown. */
    readonly text: string;
    /** The normalized text. */
    readonly normalized: string;
    /** The words with their places. */
    readonly tokens: readonly Token[];
    /** The numbers of the words in {@link SearchIndex.words}. */
    readonly words: readonly number[];
}

/**
 * A page prepared for the search.
 */
interface IndexedDocument {
    /** The page. */
    readonly document: SearchDocument;
    /** Its title. */
    readonly title: Field;
    /** The title of its chapter. */
    readonly chapter: Field;
    /** Its summary. */
    readonly summary: Field;
    /** Its subheadings. */
    readonly headings: readonly Field[];
    /** Its text. */
    readonly text: Field;
}

/**
 * The manual prepared for the search: split into words and stems once, so a query only compares.
 */
export interface SearchIndex {
    /** The language. */
    readonly locale: string;
    /** The pages in reading order. */
    readonly documents: readonly IndexedDocument[];
    /** Every different word of them. */
    readonly words: readonly IndexedWord[];
}

/**
 * A word of a query that a page must have.
 */
interface Term {
    /** The word as {@link Token.key}. */
    readonly key: string;
    /** Its stem. */
    readonly stem: string;
    /** Whether the person may still be typing it, so its beginning is enough. */
    readonly unfinished: boolean;
    /** Whether the query denies it («не працює»): the word itself then means less than what the manual says instead. */
    readonly denied: boolean;
    /** What the manual may say instead of it (stems). */
    readonly synonyms: readonly (readonly string[])[];
}

/**
 * How well the words of the manual answer a term.
 */
interface Matcher {
    /** The strength of each word of the index, 0 for no match. */
    readonly strengths: Float32Array;
    /** The synonyms of several words (stems). */
    readonly phrases: readonly (readonly string[])[];
    /** On how many pages its commonest match stands. */
    readonly pages: number;
}

/**
 * What a term found in a text.
 */
interface FieldMatch {
    /** The strength of its best match, 0 for none. */
    readonly strength: number;
    /** How many times it stands there. */
    readonly count: number;
    /** The place of the first match, from 0 (the beginning) to 1. */
    readonly place: number;
}

/**
 * A matched word in a text.
 */
interface Range {
    /** Where it starts. */
    readonly start: number;
    /** Where it ends. */
    readonly end: number;
    /** The number of the term. */
    readonly term: number;
    /** The strength of the match. */
    readonly strength: number;
}

/**
 * How much each kind of match counts: the word itself, another form of it, a longer word that begins with it, what the
 * manual says instead of it, and a part of a longer word (only when nothing else is found).
 */
const strengthOf = { word: 1, form: 0.9, beginning: 0.7, synonym: 0.6, inside: 0.4 } as const;

/**
 * How much a match counts by its place. A title outweighs all the other places together.
 */
const weightOf = { title: 30, heading: 12, summary: 6, chapter: 3, text: 2 } as const;

/**
 * The words that deny the one after them.
 */
const denials = new Set(["не", "not", "doesnt", "dont", "isnt"]);

/**
 * How much more a page gets when its title has every word of the query.
 */
const wholeTitleBonus = 100;

/**
 * How much more a page gets for the query word for word, by its place.
 */
const phraseBonus = { title: 60, heading: 25, summary: 12, text: 8 } as const;

/**
 * The share of its score the page of a chapter keeps: it only lists the topics, which answer better.
 */
const chapterShare = 0.4;

/**
 * How much stronger than the title a subheading must match before a result leads to it: another form of a word is no
 * reason to skip the beginning of a page, a word the title lacks or says otherwise is.
 */
const headingAdvantage = 0.3;

/**
 * The length of a snippet (about two lines of a result).
 */
const snippetLength = 170;

/**
 * How much text a snippet shows before its first match: short enough to keep the match in sight on a phone.
 */
const snippetLead = 40;

/**
 * Prepares the manual for the search.
 * @param documents The pages in reading order.
 * @param locale The language.
 * @returns The index.
 */
export function indexManual(documents: readonly SearchDocument[], locale: string): SearchIndex {
    const numbers = new Map<string, number>();
    const words: { key: string; stem: string; pages: number }[] = [];
    let page = new Set<number>();

    /**
     * Splits a text into words and numbers them.
     * @param text The text.
     * @returns The prepared text.
     */
    function prepare(text: string): Field {
        const normalized = normalize(text, locale);
        const tokens = tokensOf(normalized);
        const found = tokens.map(({ key }) => {
            let number = numbers.get(key);
            if (number === undefined) {
                number = words.length;
                numbers.set(key, number);
                words.push({ key, stem: stemOf(key), pages: 0 });
            }

            page.add(number);
            return number;
        });
        return { text, normalized, tokens, words: found };
    }

    const indexed = documents.map((document) => {
        page = new Set();
        const entry: IndexedDocument = {
            document,
            title: prepare(document.title),
            chapter: prepare(document.chapter),
            summary: prepare(document.summary),
            headings: document.headings.map((heading) => prepare(heading.text)),
            text: prepare(document.text),
        };
        for (const number of page) {
            const word = words[number];
            if (word) {
                word.pages++;
            }
        }

        return entry;
    });

    return { locale, documents: indexed, words };
}

/**
 * Reads the words every result must have out of a query. Words without a meaning of their own («як», "how") are left out
 * unless there are no others, and so are single characters.
 * @param query The normalized query.
 * @param locale The language.
 * @returns The terms.
 */
function termsOf(query: string, locale: string): Term[] {
    const tokens = tokensOf(query);
    const stems = tokens.map((token) => stemOf(token.key));
    const synonyms = synonymsOf(stems, locale);
    const terms = tokens
        .map((token, position) => ({
            key: token.key,
            stem: stems[position] ?? token.key,
            unfinished: token.end === query.length,
            denied: denials.has(tokens[position - 1]?.key ?? "") && (synonyms[position] ?? []).length > 0,
            synonyms: synonyms[position] ?? [],
        }))
        .filter((term) => term.key.length >= 2);
    const meaningful = terms.filter((term) => !isStopWord(term.key));
    return meaningful.length > 0 ? meaningful : terms;
}

/**
 * Finds the words of the manual that answer a term.
 * @param index The index.
 * @param term The term.
 * @returns The matching words, or null when the manual has none.
 */
function matcherOf(index: SearchIndex, term: Term): Matcher | null {
    const strengths = new Float32Array(index.words.length);
    const single = new Set(term.synonyms.filter((phrase) => phrase.length === 1).map((phrase) => phrase[0]));
    const byBeginning = term.unfinished || term.key.length >= 3;
    let pages = 0;

    index.words.forEach((word, number) => {
        let strength = 0;
        if (word.key === term.key) {
            strength = strengthOf.word;
        } else if (word.stem === term.stem) {
            strength = strengthOf.form;
        } else if (byBeginning && word.key.startsWith(term.key)) {
            strength = strengthOf.beginning;
        } else if (single.has(word.stem)) {
            strength = strengthOf.synonym;
        }

        if (term.denied && strength > strengthOf.synonym) {
            strength = strengthOf.inside;
        }

        if (strength > 0) {
            strengths[number] = strength;
            pages = Math.max(pages, word.pages);
        }
    });

    const phrases = term.synonyms.filter((phrase) => {
        const having = phrase.length > 1 ? index.documents.filter((entry) => hasPhrase(index, entry, phrase)).length : 0;
        pages = Math.max(pages, having);
        return having > 0;
    });
    if (pages > 0) {
        return { strengths, phrases, pages };
    }

    // «роль» must not find «пароль», but a part of a word is better than nothing.
    if (term.key.length >= 3) {
        index.words.forEach((word, number) => {
            if (word.key.includes(term.key)) {
                strengths[number] = strengthOf.inside;
                pages = Math.max(pages, word.pages);
            }
        });
    }

    return pages > 0 ? { strengths, phrases, pages } : null;
}

/**
 * Tells whether a phrase stands at a place of a text.
 * @param index The index.
 * @param field The text.
 * @param position The number of the word it would begin with.
 * @param phrase The stems of the phrase.
 * @returns Whether it stands there.
 */
function standsAt(index: SearchIndex, field: Field, position: number, phrase: readonly string[]): boolean {
    return phrase.every((stem, offset) => index.words[field.words[position + offset] ?? -1]?.stem === stem);
}

/**
 * Tells whether a page has a phrase anywhere.
 * @param index The index.
 * @param entry The page.
 * @param phrase The stems of the phrase.
 * @returns Whether it has.
 */
function hasPhrase(index: SearchIndex, entry: IndexedDocument, phrase: readonly string[]): boolean {
    return [entry.title, entry.chapter, entry.summary, ...entry.headings, entry.text].some((field) =>
        field.words.some((_, position) => standsAt(index, field, position, phrase)),
    );
}

/**
 * Looks for a term in a text.
 * @param index The index.
 * @param field The text.
 * @param matcher The words that answer the term.
 * @returns What was found.
 */
function matchIn(index: SearchIndex, field: Field, matcher: Matcher): FieldMatch {
    let strength = 0;
    let count = 0;
    let first = -1;
    for (let position = 0; position < field.words.length; position++) {
        let current = matcher.strengths[field.words[position] ?? 0] ?? 0;
        if (current === 0 && matcher.phrases.some((phrase) => standsAt(index, field, position, phrase))) {
            current = strengthOf.synonym;
        }

        if (current > 0) {
            strength = Math.max(strength, current);
            count++;
            first = first < 0 ? position : first;
        }
    }

    return { strength, count, place: first <= 0 ? 0 : first / field.words.length };
}

/**
 * Finds the places of the matched words of a text.
 * @param index The index.
 * @param field The text.
 * @param matchers The words that answer each term.
 * @returns The places in order, each word once.
 */
function rangesIn(index: SearchIndex, field: Field, matchers: readonly Matcher[]): Range[] {
    const best = new Map<number, { readonly term: number; readonly strength: number }>();

    /**
     * Keeps the strongest match of a word.
     * @param position The number of the word in the text.
     * @param term The number of the term.
     * @param strength The strength.
     */
    function mark(position: number, term: number, strength: number): void {
        if (strength > (best.get(position)?.strength ?? 0)) {
            best.set(position, { term, strength });
        }
    }

    matchers.forEach((matcher, term) => {
        field.words.forEach((word, position) => {
            mark(position, term, matcher.strengths[word] ?? 0);
            const phrase = matcher.phrases.find((stems) => standsAt(index, field, position, stems));
            phrase?.forEach((_, offset) => mark(position + offset, term, strengthOf.synonym));
        });
    });

    return [...best]
        .sort(([a], [b]) => a - b)
        .flatMap(([position, match]) => {
            const token = field.tokens[position];
            return token ? [{ start: token.start, end: token.end, ...match }] : [];
        });
}

/**
 * Tells whether a text has the query word for word, from the beginning of a word on.
 * @param field The text.
 * @param phrase The normalized query without the punctuation around it.
 * @returns Whether it has.
 */
function hasExactly(field: Field, phrase: string): boolean {
    for (let at = field.normalized.indexOf(phrase); at >= 0; at = field.normalized.indexOf(phrase, at + 1)) {
        if (at === 0 || !/[\p{L}\p{N}]/u.test(field.normalized[at - 1] ?? "")) {
            return true;
        }
    }

    return false;
}

/**
 * Weighs the terms of a query against each other: the rarer one says more («заблокувати» of «заблокувати користувача»).
 * @param index The index.
 * @param matchers The words that answer each term.
 * @returns The weight of each term, 1 for the rarest.
 */
function rarityOf(index: SearchIndex, matchers: readonly Matcher[]): number[] {
    const rarity = matchers.map((matcher) => Math.log(1 + index.documents.length / matcher.pages));
    const most = Math.max(...rarity);
    return rarity.map((value) => value / most);
}

/**
 * Weighs a page.
 * @param index The index.
 * @param entry The page.
 * @param matchers The words that answer each term.
 * @param weights The weight of each term.
 * @param phrase The query to find word for word; null for a query of one word.
 * @returns The relevance; 0 when the page lacks a term.
 */
function scoreOf(
    index: SearchIndex,
    entry: IndexedDocument,
    matchers: readonly Matcher[],
    weights: readonly number[],
    phrase: string | null,
): number {
    let score = 0;
    let inTitle = 0;
    let weakest = 1;
    for (const [term, matcher] of matchers.entries()) {
        const title = matchIn(index, entry.title, matcher);
        const chapter = matchIn(index, entry.chapter, matcher);
        const summary = matchIn(index, entry.summary, matcher);
        const text = matchIn(index, entry.text, matcher);
        const heading = Math.max(0, ...entry.headings.map((field) => matchIn(index, field, matcher).strength));
        if (title.strength + chapter.strength + summary.strength + text.strength + heading === 0) {
            return 0;
        }

        score +=
            (weights[term] ?? 1) *
            (title.strength * weightOf.title +
                heading * weightOf.heading +
                summary.strength * weightOf.summary +
                chapter.strength * weightOf.chapter +
                text.strength * weightOf.text);
        // More matches and earlier ones only tell equal pages apart.
        if (text.count > 0) {
            score += Math.min(text.count, 10) / 10 + (1 - text.place) / 2;
        }

        inTitle += title.strength > 0 ? 1 : 0;
        weakest = Math.min(weakest, title.strength);
    }

    if (inTitle === matchers.length) {
        // «Чати» is more about chats than a long title that mentions them.
        score += wholeTitleBonus * weakest + (10 * matchers.length) / Math.max(matchers.length, entry.title.words.length);
    }

    if (phrase !== null) {
        score +=
            (hasExactly(entry.title, phrase) ? phraseBonus.title : 0) +
            (entry.headings.some((heading) => hasExactly(heading, phrase)) ? phraseBonus.heading : 0) +
            (hasExactly(entry.summary, phrase) ? phraseBonus.summary : 0) +
            (hasExactly(entry.text, phrase) ? phraseBonus.text : 0);
    }

    return entry.document.isChapter ? score * chapterShare : score;
}

/**
 * Chooses the subheading a result leads to: the one that says more about the query than the title of the page, and leaves
 * out nothing the title does not have.
 * @param index The index.
 * @param entry The page.
 * @param matchers The words that answer each term.
 * @returns The number of the subheading, or -1.
 */
function headingOf(index: SearchIndex, entry: IndexedDocument, matchers: readonly Matcher[]): number {
    const title = matchers.map((matcher) => matchIn(index, entry.title, matcher).strength);
    let best = -1;
    let most = title.reduce((sum, strength) => sum + strength, headingAdvantage);
    entry.headings.forEach((field, number) => {
        const strengths = matchers.map((matcher) => matchIn(index, field, matcher).strength);
        const sum = strengths.reduce((total, strength) => total + strength, 0);
        if (sum > most && strengths.every((strength, term) => strength > 0 || (title[term] ?? 0) > 0)) {
            best = number;
            most = sum;
        }
    });
    return best;
}

/**
 * Cuts a fragment out of a text and marks the matched words in it.
 * @param text The text.
 * @param ranges The matched words.
 * @param start Where the fragment starts.
 * @param end Where it ends.
 * @param opens Whether the fragment begins where the text or a section does, so nothing is left out before it.
 * @returns The pieces.
 */
function partsOf(text: string, ranges: readonly Range[], start: number, end: number, opens: boolean): SnippetPart[] {
    const parts: SnippetPart[] = [];

    /**
     * Adds a piece, joined to the previous one of its kind.
     * @param piece The text.
     * @param match Whether it is a matched word.
     */
    function add(piece: string, match: boolean): void {
        if (piece !== "") {
            parts.push({ text: piece, match });
        }
    }

    let position = start;
    let before = opens ? "" : "…";
    for (const range of ranges) {
        if (range.start < position || range.end > end) {
            continue;
        }

        add(before + text.slice(position, range.start), false);
        add(text.slice(range.start, range.end), true);
        before = "";
        position = range.end;
    }

    add(before + text.slice(position, end) + (end < text.length ? "…" : ""), false);
    return parts;
}

/**
 * Builds the fragment of a text that has the most of the query.
 * @param field The text.
 * @param ranges The matched words.
 * @param from Where the fragment may start (the beginning of a section).
 * @param to Where it must end (the end of the section).
 * @returns The pieces; the beginning of the section when nothing matches there.
 */
function snippetOf(field: Field, ranges: readonly Range[], from = 0, to = field.text.length): SnippetPart[] {
    const { text } = field;
    const within = ranges.filter((range) => range.start >= from && range.end <= to);
    const reach = snippetLength - snippetLead;
    let anchor = from;
    let most = 0;
    within.forEach((first, number) => {
        const strongest = new Map<number, number>();
        for (let next = number; next < within.length; next++) {
            const range = within[next];
            if (!range || range.end > first.start + reach) {
                break;
            }

            strongest.set(range.term, Math.max(strongest.get(range.term) ?? 0, range.strength));
        }

        const sum = [...strongest.values()].reduce((total, strength) => total + strength, 0);
        if (sum > most) {
            most = sum;
            anchor = first.start;
        }
    });

    let start = Math.max(from, anchor - snippetLead);
    if (start > from) {
        const space = text.indexOf(" ", start);
        start = space >= 0 && space < anchor ? space + 1 : anchor;
    }

    // Neither a space nor the end of the sentence before opens a snippet.
    while (start < to && /[\s.,;:!?)»”·—–]/u.test(text[start] ?? "")) {
        start++;
    }

    let end = Math.min(to, start + snippetLength);
    if (end < to) {
        const space = text.lastIndexOf(" ", end);
        end = space > anchor ? space : end;
    }

    return partsOf(text, within, start, end, text.slice(from, start).trim() === "");
}

/**
 * Describes a found page: where the result leads and what it shows.
 * @param index The index.
 * @param entry The page.
 * @param matchers The words that answer each term.
 * @param score Its relevance.
 * @returns The result.
 */
function describe(index: SearchIndex, entry: IndexedDocument, matchers: readonly Matcher[], score: number): SearchHit {
    const { document, summary, text } = entry;
    const number = headingOf(index, entry, matchers);
    const heading = document.headings[number];
    const inText = rangesIn(index, text, matchers);

    let snippet: SnippetPart[];
    if (heading?.end !== undefined) {
        const next = document.headings[number + 1];
        const sectionEnd = next?.end === undefined ? text.text.length : next.end - next.text.length;
        snippet = snippetOf(text, inText, heading.end, Math.max(heading.end, sectionEnd));
    } else {
        // The summary says it best when it has every word; the text shows the place otherwise.
        const complete = matchers.every((matcher) => matchIn(index, summary, matcher).strength > 0);
        const fromSummary = complete || inText.length === 0;
        snippet = fromSummary ? snippetOf(summary, rangesIn(index, summary, matchers)) : snippetOf(text, inText);
    }

    return {
        id: document.id,
        isChapter: document.isChapter ?? false,
        chapter: document.chapter,
        title: document.title,
        heading: heading ? { id: heading.id, text: heading.text } : undefined,
        snippet,
        score,
    };
}

/**
 * Finds the word of the manual a misspelt one stands for: the fewest mistakes, then the same first letter, then the word
 * on the most pages.
 * @param index The index.
 * @param typed The misspelt word.
 * @returns The word, or null when none is close enough.
 */
function correctionOf(index: SearchIndex, typed: string): string | null {
    const limit = allowedMistakes(typed);
    if (limit === 0) {
        return null;
    }

    const candidates = index.words
        .map((word) => ({ ...word, mistakes: isStopWord(word.key) ? limit + 1 : mistakesBetween(typed, word.key, limit) }))
        .filter((word) => word.mistakes <= limit && allowedMistakes(word.key) > 0)
        .sort(
            (a, b) =>
                a.mistakes - b.mistakes ||
                Number(b.key[0] === typed[0]) - Number(a.key[0] === typed[0]) ||
                b.pages - a.pages ||
                (a.key < b.key ? -1 : 1),
        );
    return candidates[0]?.key ?? null;
}

/**
 * Corrects the words of a query the manual has nothing for.
 * @param index The index.
 * @param query The query as it was typed (without spaces around it).
 * @param unknown The words without any match.
 * @returns The corrected query, or null when one of them resembles nothing.
 */
function correct(index: SearchIndex, query: string, unknown: ReadonlySet<string>): string | null {
    let corrected = "";
    let position = 0;
    for (const token of tokensOf(normalize(query, index.locale))) {
        if (!unknown.has(token.key)) {
            continue;
        }

        const word = correctionOf(index, token.key);
        if (word === null) {
            return null;
        }

        corrected += query.slice(position, token.start) + word;
        position = token.end;
    }

    return corrected + query.slice(position);
}

/**
 * Finds the pages that have every word of the query — the word itself, another form of it, a word that begins with it or
 * what the manual says instead —, best first: a match in the title counts most, then in a subheading, in the summary and in
 * the text; equal pages keep the reading order. Words the manual has nothing for are taken for misspelt.
 * @param index The manual.
 * @param query The query.
 * @param limit The most results to return.
 * @returns The results.
 */
export function searchManual(index: SearchIndex, query: string, limit = 20): SearchResults {
    const typed = query.normalize("NFC").trimStart();
    let terms = termsOf(normalize(typed, index.locale), index.locale);
    if (terms.length === 0) {
        return noResults;
    }

    let wanted = typed.trimEnd();
    let corrected: string | null = null;
    let matchers = terms.map((term) => matcherOf(index, term));
    const unknown = new Set(terms.filter((_, number) => matchers[number] === null).map((term) => term.key));
    if (unknown.size > 0) {
        corrected = correct(index, wanted, unknown);
        if (corrected === null) {
            return noResults;
        }

        wanted = corrected;
        terms = termsOf(normalize(wanted, index.locale), index.locale);
        matchers = terms.map((term) => matcherOf(index, term));
    }

    const known = matchers.filter((matcher) => matcher !== null);
    const normalized = normalize(wanted, index.locale);
    const tokens = tokensOf(normalized);
    const phrase = tokens.length > 1 ? normalized.slice(tokens[0]?.start, tokens.at(-1)?.end).replace(/ +/gu, " ") : null;
    const weights = rarityOf(index, known);
    const found = index.documents
        .map((entry, order) => ({ entry, order, score: scoreOf(index, entry, known, weights, phrase) }))
        .filter((page) => page.score > 0)
        .sort((a, b) => b.score - a.score || a.order - b.order);
    if (found.length === 0) {
        return noResults;
    }

    return {
        hits: found.slice(0, limit).map((page) => describe(index, page.entry, known, page.score)),
        total: found.length,
        corrected,
    };
}

/**
 * The anchor of a subheading: its text in lower case with dashes, letters of any alphabet kept.
 * @param text The heading.
 * @returns The anchor.
 */
export function headingId(text: string): string {
    return (
        text
            .toLocaleLowerCase()
            .replace(/[^\p{L}\p{N}]+/gu, "-")
            .replace(/^-+|-+$/gu, "") || "section"
    );
}

/**
 * The anchors of the subheadings of a page: a repeated one gets a number, as on the page itself.
 * @param texts The headings in order.
 * @returns The anchors.
 */
export function headingIds(texts: readonly string[]): string[] {
    const used = new Set<string>();
    return texts.map((text) => {
        const base = headingId(text);
        let id = base;
        for (let number = 2; used.has(id); number++) {
            id = `${base}-${number}`;
        }

        used.add(id);
        return id;
    });
}

/**
 * The elements that start a new line of text.
 */
const blocks = "p, li, h2, h3, h4, td, th, dt, dd, summary, figure, figcaption, div, aside, tr";

/**
 * What the reader does not read as the text of a page: links to other pages, the hidden name of a table, whatever a page
 * leaves out on purpose.
 */
const skipped = "nav, caption, [data-search-skip]";

/**
 * Reads a rendered page: its text with a space between blocks (`textContent` glues the last word of a paragraph to the
 * first word of the next one) and its subheadings with the places where they end.
 * @param element The page.
 * @returns The text and the subheadings.
 */
export function readPage(element: HTMLElement): Pick<SearchDocument, "text" | "headings"> {
    const walker = document.createTreeWalker(element, NodeFilter.SHOW_TEXT);
    const ends = new Map<Element, number>();
    let text = "";
    let block: Element | null = null;
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
        const parent = node.parentElement;
        if (!parent || parent.closest(skipped)) {
            continue;
        }

        const own = parent.closest(blocks);
        const piece = ((own === block ? "" : " ") + (node.nodeValue ?? "")).replace(/\s+/gu, " ");
        text += text === "" || text.endsWith(" ") ? piece.trimStart() : piece;
        block = own;

        const heading = parent.closest("h2");
        if (heading) {
            ends.set(heading, text.length);
        }
    }

    const headings = [...element.querySelectorAll("h2")];
    const ids = headingIds(headings.map((heading) => heading.textContent));
    return {
        text: text.trimEnd(),
        headings: headings.map((heading, number) => ({
            id: ids[number] ?? "",
            text: heading.textContent,
            end: ends.get(heading),
        })),
    };
}
