/** The most domains of a provider (matches IdentityProvider.MaxDomains). */
export const maxDomains = 20;

/**
 * The domains typed into the form: one per line, or with commas, semicolons or spaces between them; a repeated one counts
 * once. The server judges each.
 * @param text The typed text.
 * @returns The domains in their order.
 */
export function splitDomains(text: string): string[] {
    return [...new Set(text.toLowerCase().split(/[\s,;]+/u))].filter((domain) => domain !== "");
}

/**
 * Whether a text looks like the address of a provider: https and a host name with a dot, without parameters. The server
 * asks the provider itself.
 * @param value The typed address.
 * @returns Whether to send it.
 */
export function isIssuer(value: string): boolean {
    const url = URL.parse(value.trim());
    return url?.protocol === "https:" && url.hostname.includes(".") && url.search === "" && url.hash === "" && url.username === "";
}
