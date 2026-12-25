/** How TLS begins with a directory: at once (LDAPS) or after a first plain request (StartTLS). */
export type DirectoryTls = "ldaps" | "starttls";

/**
 * The address of a directory as the server takes and keeps it (matches LdapServer.Address).
 * @param host The host name.
 * @param tls How TLS begins.
 * @returns The address.
 */
export function directoryAddress(host: string, tls: DirectoryTls): string {
    return `${tls === "ldaps" ? "ldaps" : "ldap"}://${host}`;
}

/**
 * The parts of an address the server keeps.
 * @param address The address.
 * @returns The host name and how TLS begins.
 */
export function readDirectoryAddress(address: string): { readonly host: string; readonly tls: DirectoryTls } {
    const at = address.indexOf("://");
    return { host: address.slice(at < 0 ? 0 : at + 3), tls: address.startsWith("ldap://") ? "starttls" : "ldaps" };
}

/**
 * The hosts to choose from: those the operator allows, and the saved one, which may have been taken off the list since.
 * @param allowed The allowed hosts.
 * @param saved The host of the directory being changed.
 * @returns The hosts, each once.
 */
export function hostChoices(allowed: readonly string[], saved: string | undefined): readonly string[] {
    const known = allowed.some((host) => host.toLowerCase() === saved?.toLowerCase());
    return saved === undefined || known ? allowed : [...allowed, saved];
}
