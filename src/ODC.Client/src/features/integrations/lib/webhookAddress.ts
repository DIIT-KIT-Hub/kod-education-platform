/** The longest address of a webhook (matches WebhookAddress.MaxLength). */
export const maxAddressLength = 500;

/**
 * Whether the cabinet may tell an address of events: HTTPS, a public name with a dot, no IP address and no sign-in inside.
 * The server decides (the ports and the names of private networks too); this only answers while the person types.
 * @param text What was typed.
 * @returns Whether it looks right.
 */
export function isWebhookAddress(text: string): boolean {
    if (text.length > maxAddressLength || !URL.canParse(text)) {
        return false;
    }

    const url = new URL(text);
    const host = url.hostname.replace(/\.$/u, "");
    return (
        url.protocol === "https:" &&
        url.username === "" &&
        url.password === "" &&
        url.hash === "" &&
        host.includes(".") &&
        !host.startsWith("[") &&
        !/^[\d.]+$/u.test(host)
    );
}
