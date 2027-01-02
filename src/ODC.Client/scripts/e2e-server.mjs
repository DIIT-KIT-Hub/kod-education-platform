// Starts ODC.Web for the end-to-end tests (`pnpm e2e:server`), isolated from the developer's own instance: a database of
// its own (the master's database of the user secrets with `_e2e` after its name, reached as the secrets' administration
// account when they have one, else as the master's; or `ConnectionStrings__Database` when set),
// its own JWT signing key, files, logs and e-mail pickup folder under `e2e/.state`, the demo data with a demo password
// of its own (`E2E_PASSWORD`, else one generated once into `e2e/.state/password.txt`) and https://localhost:7181
// (`E2E_PORT`), and the trust list shipped with the release (no download). The connection string is never printed. Build the client first (`pnpm build`): the server serves `dist`.
//
// `--fresh` drops the tests' databases (the master `…_e2e` with its application role `…_e2e_app` and its organizations'
// databases and roles, through psql: `PSQL`, else PATH, else the newest PostgreSQL under Program Files) and `e2e/.state`
// first; nothing else is touched. The same goes when the server stops (Ctrl+C), so the runs leave nothing on the
// developer's PostgreSQL; `--keep` leaves it all for the next start, and so does CI, whose server is thrown away.
//
// `E2E_INSTANCE` (lower-case letters and digits) names a second server beside the usual one: its database is
// `…_<instance>_e2e` and its state `e2e/.state-<instance>`, so a run that must not mix with the other specs' data (one
// that signs with a person's real key) neither reads nor drops theirs. Playwright is pointed at the same folder with
// `E2E_STATE_DIR`.
//
// Environment: E2E_PORT (7181), E2E_CONFIGURATION (Lead: the developer's own instance often locks bin/Debug),
// E2E_PASSWORD, E2E_INSTANCE, ConnectionStrings__Database (CI), PSQL.
import { execFileSync, spawn } from "node:child_process";
import { generateKeyPairSync, randomBytes } from "node:crypto";
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { databaseOf, parseConnection, testConnection } from "./connection-string.mjs";

const client = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const repository = resolve(client, "../..");
const web = join(repository, "src", "ODC.Web");
const instance = process.env.E2E_INSTANCE ?? "";
if (!/^[a-z0-9]{0,12}$/.test(instance)) {
    throw new Error("E2E_INSTANCE is at most twelve lower-case letters and digits.");
}

const state = join(client, "e2e", instance ? `.state-${instance}` : ".state");
const suffix = instance ? `_${instance}_e2e` : "_e2e";
const port = process.env.E2E_PORT ?? "7181";
const configuration = process.env.E2E_CONFIGURATION ?? "Lead";

/**
 * Reads the connection of the developer's user secrets (the administration account when set) and points it at the
 * master database of the tests.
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
    const secrets = JSON.parse(json);
    if (!secrets["ConnectionStrings:Database"]) {
        throw new Error("No ConnectionStrings:Database in the user secrets of ODC.Web; set ConnectionStrings__Database.");
    }

    // The administration account when the secrets have one (a master's owner set up as in production may create
    // neither the databases nor the roles of the tests).
    const connection = testConnection(secrets, suffix);
    if (!connection) {
        throw new Error("The connection string of the user secrets names no database.");
    }

    return connection;
}

/**
 * Writes a file of the state only when it is not there yet, in one step: the file is created exclusively, so nothing
 * stands between asking whether it exists and writing it. Only this account reads it (the server refuses a signing key
 * the group or others can read).
 * @param {string} file The path.
 * @param {() => string | Buffer} content Makes the content of a new file.
 */
function writeOnce(file, content) {
    try {
        writeFileSync(file, content(), { flag: "wx", mode: 0o600 });
    } catch (error) {
        if (error?.code !== "EEXIST") {
            throw error;
        }
    }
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
    writeOnce(file, () => `E2e-${randomBytes(12).toString("base64url")}-9a`);
    return readFileSync(file, "utf8").trim();
}

/**
 * A P-256 signing key of the tests' tokens (without it the server would generate and overwrite the developer's key).
 * @returns The path of the PEM file.
 */
function signingKey() {
    const file = join(state, "jwt-signing-key.pem");
    writeOnce(file, () => generateKeyPairSync("ec", { namedCurve: "P-256" }).privateKey.export({ type: "pkcs8", format: "pem" }));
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
    const settings = parseConnection(connection);
    const database = databaseOf(connection);
    if (!database?.endsWith("_e2e") || !/^[A-Za-z0-9_]+$/.test(database)) {
        throw new Error("Only a database whose name ends with _e2e (letters, digits and _ only) is dropped.");
    }

    // DROP DATABASE cannot run in a function or a transaction: psql runs the statements it generates (\gexec).
    // LIKE treats _ and % as wildcards and \ as its escape character: each of them stands for itself here.
    const pattern = `${database.replace(/[\\_%]/g, "\\$&")}\\_org\\_%`;
    const sql = [
        "SELECT format('DROP DATABASE IF EXISTS %I WITH (FORCE)', datname) FROM pg_database",
        `WHERE datname = '${database}' OR datname LIKE '${pattern}' \\gexec`,
        // The master's application role (`<master>_app`) goes with it.
        `SELECT format('DROP ROLE IF EXISTS %I', rolname) FROM pg_roles WHERE rolname LIKE '${pattern}' OR rolname = '${database}_app' \\gexec`,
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

/**
 * Drops the tests' databases with everything the server kept on disk: its files are encrypted with keys of that database.
 * @param connection The connection string of the tests' master database.
 */
function removeTestData(connection) {
    dropTestDatabases(connection);
    // The server's last log line may still be on its way to the disk.
    rmSync(state, { recursive: true, force: true, maxRetries: 10, retryDelay: 200 });
}

mkdirSync(join(state, "mail"), { recursive: true });
if (!existsSync(join(client, "dist", "index.html"))) {
    throw new Error("Build the client first: pnpm build");
}

const database = testDatabase();
if (process.argv.includes("--fresh")) {
    removeTestData(database);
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
    // People without an account sign by an invitation: off until an operator turns it on.
    Documents__External__Enabled: "true",
    // The user secrets may name the developer's bot, and one bot answers one poller: a second server asking for its
    // updates takes them from the cabinet the developer runs. A run that checks the bot names the token itself, or the
    // gateway that holds it (Gateway__* of the environment with Notifications__Telegram__BotId: the server has no token then).
    Notifications__Telegram__BotToken: process.env.Gateway__Url ? "" : (process.env.E2E_TELEGRAM_TOKEN ?? ""),
    Notifications__Telegram__BotName: process.env.E2E_TELEGRAM_TOKEN || process.env.Gateway__Url ? (process.env.E2E_TELEGRAM_BOT ?? "") : "",
    // All specs sign in, enrol and activate from one address, one after another, and the limit of the account forms
    // (RateLimits:AnonymousAccount for each step of the sign-in from an address, RateLimits:Account for a signed-in person)
    // counts them together: a fast run went past it and a step met 429 that has nothing to do with it (review R7-A02). 600
    // is far above what the specs can send; the limits themselves are the subject of RateLimitTests
    // (tests/ODC.IntegrationTests), and no spec depends on them.
    RateLimits__Account: "600",
    RateLimits__AnonymousAccount: "600",
    // A walk over every page as one administrator asks some 600 times in half a minute, where a person is let ask 400 times
    // a minute (RateLimits:Api): the live connection met 429 and the console told of it (review R16-06).
    RateLimits__Api: "6000",
    // The trust list shipped with the release, never downloaded (review R7-X03): a list IIT publishes with a CA
    // certificate or a server the shipped copy lacks waits for the operator's approval, and /health/ready answers
    // "Degraded" meanwhile, so the smoke test's "200 Healthy" depended on the publisher's site. RefreshInterval 0 is the
    // production setting of a server that keeps the shipped copy (docs/CONFIGURATION.md); a cache folder of the tests'
    // own keeps a list the developer's instance downloaded or holds for approval out of it.
    Signing__TrustList__RefreshInterval: "00:00:00",
    Signing__TrustList__CacheFolder: join(state, "eusign"),
};

const keep = process.argv.includes("--keep") || process.env.CI === "true";
const server = spawn("dotnet", ["run", "--project", web, "-c", configuration, "--no-launch-profile", "-p:SkipClientBuild=true"], {
    cwd: repository,
    env: environment,
    stdio: "inherit",
});
for (const signal of ["SIGINT", "SIGTERM"]) {
    process.on(signal, () => server.kill(signal));
}

server.on("exit", (code) => {
    if (!keep) {
        try {
            removeTestData(database);
        } catch {
            // The message of psql is above; the error itself could name the connection.
            console.error("The tests' databases or e2e/.state were not removed: the next start with --fresh removes them.");
        }
    }

    process.exit(code ?? 0);
});
