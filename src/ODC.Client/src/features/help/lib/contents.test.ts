import { describe, expect, it } from "vitest";
import sizes from "@/features/help/images/sizes.json";
import { findChapter, findEntry, helpChapters, helpEntries, neighboursOf, topicPath } from "./contents";

/**
 * The sources of the page modules (`../content/uk/documents-list.tsx`).
 */
const sources = import.meta.glob<string>("../content/*/*.tsx", { query: "?raw", import: "default", eager: true });

/**
 * The screenshots (`../images/uk/login.webp`).
 */
const images = import.meta.glob<string>("../images/*/*.webp", { query: "?url", import: "default", eager: true });

/**
 * The topics that have a page in a language.
 * @param language The language folder.
 * @returns The topic ids.
 */
function pagesOf(language: string): string[] {
    return Object.keys(sources)
        .filter((file) => file.includes(`/content/${language}/`))
        .map((file) => file.slice(file.lastIndexOf("/") + 1, -".tsx".length));
}

/**
 * The screenshots a page shows.
 * @param source The source of the page.
 * @returns Their names in reading order.
 */
function figuresOf(source: string): string[] {
    return [...source.matchAll(/<Figure\s[^>]*?name="([^"]+)"/gu)].map((match) => match[1] ?? "");
}

/**
 * The pages a page links to by the building blocks of the manual.
 * @param source The source of the page.
 * @returns The ids of the topics and chapters.
 */
function linksOf(source: string): string[] {
    const inText = [...source.matchAll(/<Ref\s+to="([^"]+)"/gu)].map((match) => match[1] ?? "");
    const related = [...source.matchAll(/<Related\s+topics=\{\[([^\]]*)\]\}/gu)].flatMap((match) =>
        [...(match[1] ?? "").matchAll(/"([^"]+)"/gu)].map((topic) => topic[1] ?? ""),
    );
    return [...inText, ...related];
}

describe("manual contents", () => {
    it("has unique anchors and topics in every chapter", () => {
        const anchors = helpChapters.flatMap((chapter) => [chapter.id, ...chapter.topics.map((topic) => topic.id)]);
        expect(new Set(anchors).size).toBe(anchors.length);
        for (const chapter of helpChapters) {
            expect(chapter.topics.length).toBeGreaterThan(0);
        }
    });

    it("says in a short sentence what each chapter and topic is about, not its title again", () => {
        const entries = helpChapters.flatMap((chapter) => [chapter, ...chapter.topics]);
        const offenders = entries.filter(({ title, summary }) => {
            const text = (summary.message ?? "").trim();
            return text === "" || text.length > 110 || text.toLowerCase().includes((title.message ?? "").toLowerCase());
        });
        expect(offenders.map((entry) => entry.id)).toEqual([]);
    });

    it.each(["uk", "en"])("has a page for every topic in %s, and no other pages", (language) => {
        const expected = helpEntries.map((entry) => entry.topic.id).sort();
        expect(pagesOf(language).sort()).toEqual(expected);
    });

    it("links only to existing topics and chapters", () => {
        const topics = new Set([...helpEntries.map((entry) => entry.topic.id), ...helpChapters.map((chapter) => chapter.id)]);
        const links = Object.values(sources).flatMap(linksOf);
        expect(links.length).toBeGreaterThan(0);
        expect(links.filter((link) => !topics.has(link))).toEqual([]);
    });

    it("gives every page a subheading structure of h2 only (the page title is the h1)", () => {
        const offenders = Object.entries(sources)
            .filter(([, source]) => /<h[1345][\s>]/u.test(source))
            .map(([file]) => file);
        expect(offenders).toEqual([]);
    });

    it("builds the pages from the blocks of the manual, not from the alerts of the cabinet", () => {
        const offenders = Object.entries(sources)
            .filter(([, source]) => source.includes("shared/ui/Alert"))
            .map(([file]) => file);
        expect(offenders).toEqual([]);
    });

    it.each(["uk", "en"])("shows only existing screenshots in %s, and every one of them", (language) => {
        const shown = new Set(
            Object.entries(sources)
                .filter(([file]) => file.includes(`/content/${language}/`))
                .flatMap(([, source]) => figuresOf(source)),
        );
        const inFolder = Object.keys(images)
            .filter((file) => file.includes(`/images/${language}/`))
            .map((file) => file.slice(file.lastIndexOf("/") + 1, -".webp".length));
        const measured = Object.keys(sizes)
            .filter((key) => key.startsWith(`${language}/`))
            .map((key) => key.slice(language.length + 1));

        expect([...shown].sort()).toEqual(inFolder.sort());
        expect(measured.sort()).toEqual(inFolder);
    });

    it("has the same figures and the same number of subheadings in both languages of a page", () => {
        const shapeOf = (language: string, id: string) => {
            const source = sources[`../content/${language}/${id}.tsx`] ?? "";
            return { id, figures: figuresOf(source), headings: source.match(/<h2[\s>]/gu)?.length ?? 0 };
        };
        const topics = helpEntries.map((entry) => entry.topic.id);
        expect(topics.map((id) => shapeOf("en", id))).toEqual(topics.map((id) => shapeOf("uk", id)));
    });

    it("lists the topics in reading order and finds their neighbours", () => {
        expect(helpEntries[0]?.topic.id).toBe("intro-about");
        expect(findEntry("documents-sign")?.chapter.id).toBe("documents");
        expect(findEntry("missing")).toBeUndefined();

        expect(neighboursOf("intro-about").previous).toBeUndefined();
        expect(neighboursOf("intro-about").next?.topic.id).toBe("intro-interface");
        const last = helpEntries[helpEntries.length - 1]?.topic.id ?? "";
        expect(neighboursOf(last).next).toBeUndefined();
        expect(neighboursOf("missing")).toEqual({ previous: undefined, next: undefined });

        // The last topic of a chapter leads to the first one of the next chapter.
        expect(neighboursOf("intro-glossary").next?.chapter.id).toBe("account");
    });

    it("finds a chapter by its id and gives chapters and topics addresses of one kind", () => {
        expect(findChapter("signing")?.topics[0]?.id).toBe("signing-how");
        expect(findChapter("documents-sign")).toBeUndefined();
        expect(topicPath("documents-sign")).toBe("/help/documents-sign");
        expect(topicPath("signing")).toBe("/help/signing");
    });
});
