// Starts ODC.Web for the end-to-end tests (`pnpm e2e:server`), isolated from the developer's own instance: a database of
// its own (the user-secrets connection with `_e2e` after the database name, or `ConnectionStrings__Database` when set),
// its own JWT signing key, files, logs and e-mail pickup folder under `e2e/.state`, the demo data with a demo password
// of its own (`E2E_PASSWORD`, else one generated once into `e2e/.state/password.txt`) and https://localhost:7181
// (`E2E_PORT`). The connection string is never printed. Build the client first (`pnpm build`): the server serves `dist`.
//
// `--fresh` drops the tests' databases (the master `…_e2e` and its organizations' databases and roles, through psql:
// `PSQL`, else PATH, else the newest PostgreSQL under Program Files) and `e2e/.state` first; nothing else is touched.
//
// Environment: E2E_PORT (7181), E2E_CONFIGURATION (Lead: the developer's own instance often locks bin/Debug),
// E2E_PASSWORD, ConnectionStrings__Database (CI), PSQL.
import { execFileSync, spawn } from "node:child_process";
import { generateKeyPairSync, randomBytes } from "node:crypto";
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const client = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const repository = resolve(client, "../..");
const web = join(repository, "src", "ODC.Web");
const state = join(client, "e2e", ".state");
const port = process.env.E2E_PORT ?? "7181";
const configuration = process.env.E2E_CONFIGURATION ?? "Lead";

/**
 * The database a connection string names.
 * @param connection The connection string.
 * @returns The database's name, or undefined.
 */
function databaseOf(connection) {
    const settings = Object.fromEntries(
        connection
            .split(";")
            .filter((part) => part.includes("="))
            .map((part) => {
                const [key, ...value] = part.split("=");
                return [key.trim().toLowerCase().replace(/s+/g, ""), value.join("=").trim()];
            }),
    );
    return settings.database ?? settings.db;
}

/**
 * Reads the master database connection of the developer's user secrets and points it at the database of the tests.
 * A connection given in `ConnectionStrings__Database` must name a database of the tests (`…_e2e`): the server seeds
 * demo accounts with a known password there, which must never land in a real cabinet.
 * @returns The connection string of the tests' database.
 */
function testDatabase() {
    if (process.env.ConnectionStrings__Database) {
        if (!databaseOf(process.env.ConnectionStrings__Database)?.endsWith("_e2e")) {
            throw new Error("ConnectionStrings__Database must name a database of the tests, ending with _e2e.");
        }

        return process.env.ConnectionStrings__Database;
    }

    const output = execFileSync("dotnet", ["user-secrets", "list", "--json", "--project", web], { encoding: "utf8" });
    const json = output.slice(output.indexOf("{"), output.lastIndexOf("}") + 1);
    const connection = JSON.parse(json)["ConnectionStrings:Database"];
    if (!connection) {
        throw new Error("No ConnectionStrings:Database in the user secrets of ODC.Web; set ConnectionStrings__Database.");
    }

    let renamed = false;
    const parts = connection.split(";").map((part) => {
        const [key, ...value] = part.split("=");
        if (key && /^\s*(database|db)\s*$/i.test(key)) {
            renamed = true;
            return `${key}=${value.join("=").trim()}_e2e`;
        }

        return part;
    });
    if (!renamed) {
        throw new Error("The connection string of the user secrets names no database.");
    }

    return parts.join(";");
}

/**
 * The demo password of the tests' database: `E2E_PASSWORD`, else one generated once.
 * @returns The password.
 */
function demoPassword() {
    if (process.env.E2E_PASSWORD) {
        return process.env.E2E_PASSWORD;
    }

    const file = join(state, "password.txt");
    if (!existsSync(file)) {
        writeFileSync(file, `E2e-${randomBytes(12).toString("base64url")}-9a`);
    }

    return readFileSync(file, "utf8").trim();
}

/**
 * A P-256 signing key of the tests' tokens (without it the server would generate and overwrite the developer's key).
 * @returns The path of the PEM file.
 */
function signingKey() {
    const file = join(state, "jwt-signing-key.pem");
    if (!existsSync(file)) {
        const { privateKey } = generateKeyPairSync("ec", { namedCurve: "P-256" });
        writeFileSync(file, privateKey.export({ type: "pkcs8", format: "pem" }));
    }

    return file;
}

/**
 * Finds psql: `PSQL`, else the one on PATH, else the newest PostgreSQL installed under Program Files (Windows).
 * @returns The command.
 */
function psqlCommand() {
    if (process.env.PSQL) {
        return process.env.PSQL;
    }

    const installed = join(process.env.ProgramFiles ?? "C:\\Program Files", "PostgreSQL");
    if (process.platform === "win32" && existsSync(installed)) {
        const newest = readdirSync(installed)
            .filter((name) => /^\d+$/.test(name))
            .sort((a, b) => Number(b) - Number(a))
            .map((name) => join(installed, name, "bin", "psql.exe"))
            .find((path) => existsSync(path));
        if (newest) {
            return newest;
        }
    }

    return "psql";
}

/**
 * Drops the tests' master database, the databases of its organizations and their roles, so the next start seeds
 * everything again. Refuses a database whose name does not end with `_e2e`.
 * @param connection The connection string of the tests' master database.
 */
function dropTestDatabases(connection) {
    const settings = Object.fromEntries(
        connection
            .split(";")
            .filter((part) => part.includes("="))
            .map((part) => {
                const [key, ...value] = part.split("=");
                return [key.trim().toLowerCase().replace(/\s+/g, ""), value.join("=").trim()];
            }),
    );
    const database = settings.database ?? settings.db;
    if (!database?.endsWith("_e2e")) {
        throw new Error("--fresh drops only a database whose name ends with _e2e.");
    }

    // DROP DATABASE cannot run in a function or a transaction: psql runs the statements it generates (\gexec).
    const pattern = `${database.replace(/_/g, "\\_")}\\_org\\_%`;
    const sql = [
        "SELECT format('DROP DATABASE IF EXISTS %I WITH (FORCE)', datname) FROM pg_database",
        `WHERE datname = '${database}' OR datname LIKE '${pattern}' \\gexec`,
        `SELECT format('DROP ROLE IF EXISTS %I', rolname) FROM pg_roles WHERE rolname LIKE '${pattern}' \\gexec`,
        "",
    ].join("\n");
    execFileSync(psqlCommand(), ["-X", "-q", "-v", "ON_ERROR_STOP=1", "-d", "postgres"], {
        input: sql,
        stdio: ["pipe", "ignore", "inherit"],
        env: {
            ...process.env,
            PGHOST: settings.host ?? settings.server ?? "localhost",
            PGPORT: settings.port ?? "5432",
            PGUSER: settings.username ?? settings.userid ?? settings.user ?? "",
            PGPASSWORD: settings.password ?? "",
        },
    });
}

mkdirSync(join(state, "mail"), { recursive: true });
if (!existsSync(join(client, "dist", "index.html"))) {
    throw new Error("Build the client first: pnpm build");
}

const database = testDatabase();
if (process.argv.includes("--fresh")) {
    dropTestDatabases(database);
    rmSync(state, { recursive: true, force: true });
    mkdirSync(join(state, "mail"), { recursive: true });
}

const environment = {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: "Development",
    ASPNETCORE_URLS: `https://localhost:${port}`,
    ConnectionStrings__Database: database,
    // A logs database of the user secrets would mix the tests' logs into the developer's.
    ConnectionStrings__Logs: database,
    Seed__DemoData: "true",
    Seed__DemoPassword: demoPassword(),
    // The tests activate this administrator; the user secrets may name a real address.
    Seed__AdminEmail: "admin@odc.local",
    // Mail goes to files only, from an address of the tests (the user secrets may name a real server and sender).
    Email__PickupDirectory: join(state, "mail"),
    Email__FromAddress: "odc@odc.local",
    Email__SiteUrl: `https://localhost:${port}`,
    Storage__PrivateRoot: join(state, "storage"),
    Organizations__BackupRoot: join(state, "backups"),
    Logs__FilePath: join(state, "logs", "odc-e2e-.log"),
    Authentication__Jwt__SigningKeyPath: signingKey(),
    // The breached-password check asks an online service: the tests do not depend on it.
    Authentication__Passwords__CheckBreachedPasswords: "false",
};

const server = spawn("dotnet", ["run", "--project", web, "-c", configuration, "--no-launch-profile", "-p:SkipClientBuild=true"], {
    cwd: repository,
    env: environment,
    stdio: "inherit",
});
for (const signal of ["SIGINT", "SIGTERM"]) {
    process.on(signal, () => server.kill(signal));
}

server.on("exit", (code) => process.exit(code ?? 0));
