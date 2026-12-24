/** The most tags of a document (matches DocumentTag.MaxPerDocument). */
export const maxTags = 10;

/** The longest tag (matches DocumentTag.MaxLength). */
export const maxTagLength = 40;

/**
 * Writes a tag as the server keeps it: trimmed, one space between words.
 * @param text What was typed.
 * @returns The tag, "" when nothing is left.
 */
export function normalizeTag(text: string): string {
    return text.trim().split(/\s+/u).join(" ").slice(0, maxTagLength).trim();
}

/**
 * Whether two tags are one: the case makes no difference.
 * @param one A tag.
 * @param other Another tag.
 * @returns The answer.
 */
export function sameTag(one: string, other: string): boolean {
    return one.toLocaleLowerCase("uk") === other.toLocaleLowerCase("uk");
}

/**
 * Adds a tag, unless it is empty, there already or beyond the limit.
 * @param tags The tags.
 * @param text What was typed or chosen.
 * @returns The tags (the same list when nothing was added).
 */
export function addTag(tags: readonly string[], text: string): readonly string[] {
    const tag = normalizeTag(text);
    return tag === "" || tags.length >= maxTags || tags.some((item) => sameTag(item, tag)) ? tags : [...tags, tag];
}
