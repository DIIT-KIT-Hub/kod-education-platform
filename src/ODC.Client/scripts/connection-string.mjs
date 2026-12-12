// Reading and rewriting an Npgsql connection string for the scripts (the end-to-end server, `--fresh`). Kept apart from
// e2e-server.mjs so that Vitest covers it (scripts/connection-string.test.mjs).

/**
 * Splits a connection string into its settings. Keys are lower-cased with all white space removed (`User ID` becomes
 * `userid`); the value is everything after the first `=`, trimmed.
 * @param connection The connection string.
 * @returns The settings by normalized key.
 */
export function parseConnection(connection) {
    return Object.fromEntries(
        connection
            .split(";")
            .filter((part) => part.includes("="))
            .map((part) => {
                const [key, ...value] = part.split("=");
                return [key.trim().toLowerCase().replace(/\s+/g, ""), value.join("=").trim()];
            }),
    );
}

/**
 * The database a connection string names.
 * @param connection The connection string.
 * @returns The database's name, or undefined.
 */
export function databaseOf(connection) {
    const settings = parseConnection(connection);
    return settings.database ?? settings.db;
}

/**
 * Appends a suffix to the database a connection string names, keeping everything else as it was.
 * @param connection The connection string.
 * @param suffix What follows the database's name (`_e2e`).
 * @returns The new connection string, or undefined when the string names no database.
 */
export function withDatabaseSuffix(connection, suffix) {
    let renamed = false;
    const parts = connection.split(";").map((part) => {
        const [key, ...value] = part.split("=");
        if (key && /^\s*(database|db)\s*$/i.test(key)) {
            renamed = true;
            return `${key}=${value.join("=").trim()}${suffix}`;
        }

        return part;
    });
    return renamed ? parts.join(";") : undefined;
}

/**
 * The connection of the end-to-end server from the developer's user secrets: the account of
 * `ConnectionStrings:Administration` when set (it has `CREATEDB` and `CREATEROLE`, like CI's account, while a master's
 * owner set up as in production has neither), else that of `ConnectionStrings:Database`, always to the master's database
 * with the suffix.
 * @param secrets The user secrets (flat keys such as `ConnectionStrings:Database`).
 * @param suffix What follows the master database's name (`_e2e`).
 * @returns The connection string, or undefined when the master's names no database.
 */
export function testConnection(secrets, suffix) {
    const master = secrets["ConnectionStrings:Database"];
    const database = master && databaseOf(master);
    if (!database) {
        return undefined;
    }

    const account = secrets["ConnectionStrings:Administration"] || master;
    const named = account
        .split(";")
        .filter((part) => part.trim() && !/^\s*(database|db)\s*=/i.test(part))
        .concat(`Database=${database}${suffix}`);
    return named.join(";");
}
