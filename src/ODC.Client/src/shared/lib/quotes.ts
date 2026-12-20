/**
 * Prepares a name to stand inside quotation marks: its own «…» become „…“, the inner marks of Ukrainian typography
 * («Фонд „Разом“»), so two pairs of the same marks never meet.
 * @param name The name.
 * @returns The name for the inside of «…».
 */
export function insideQuotes(name: string): string {
    return name.replaceAll("«", "„").replaceAll("»", "“");
}
