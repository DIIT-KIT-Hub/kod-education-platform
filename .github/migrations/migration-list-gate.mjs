// The guard of the released migrations on the build server (reviews R5-N02 and R5-V01). MigrationListTests pins the
// migrations against tests/ODC.UnitTests/Architecture/MigrationList.txt, but a developer may rewrite that file on
// purpose (ODC_UPDATE_MIGRATION_LIST=rewrite) and the test then passes, and it never sees the content of a migration.
// This gate judges the transition from the revision a change goes into (the base) to the change (the head):
//
//   node .github/migrations/migration-list-gate.mjs <base revision> [<head revision>, HEAD by default]
//
// 1. For every database (the "<context>|" part of a line) the migrations of the base must be the first migrations of
//    the head, in the same order: a change may only append.
// 2. Every migration both lists name keeps its files byte for byte (src/ODC.Web/Migrations/**/<id>.cs and
//    <id>.Designer.cs, compared by their git blobs; the model snapshot is left out): a released migration that is
//    edited would leave the databases it already ran in different from the ones it runs in next.
//    The folder holds nothing else (review R5-W01): a migration is exactly those two files, and any other file there —
//    a third part of a migration's partial class (`<id>.Extra.cs`), a helper its code would call, a resource — would
//    change a released migration unseen, so the head may have none (the model snapshots aside), whatever the record
//    says. MigrationSourceTests keeps the migrations' namespaces out of every other folder.
// 3. Only a deliberate squash may break either rule, and only when docs/migration-squashes.md of the head records that
//    very transition: the SHA-256 of the base's list and of the head's list written as `<base hash>` → `<head hash>`
//    (the hash of a list's entries, one per line, each ended by "\n", comments left out; the gate prints both). A
//    record names a transition, not a state, so going back to a list recorded earlier (a later migration deleted) is a
//    new transition and fails; a record whose two hashes are equal allows nothing.
//
// The base must be readable: a revision that cannot be resolved fails (a push whose previous head was not fetched must
// not pass unseen). A base that has no list yet passes with a notice. Revisions may be commits or trees (the
// self-test builds trees without commits).
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";

/** The list, relative to the repository's root. */
export const listPath = "tests/ODC.UnitTests/Architecture/MigrationList.txt";

/** The record of the deliberate squashes. */
export const recordPath = "docs/migration-squashes.md";

/** The folder of the migrations of both databases. */
export const migrationsFolder = "src/ODC.Web/Migrations/";

/**
 * The entries of a list: its lines without comments and empty lines.
 * @param {string} text The file.
 * @returns {string[]} The entries.
 */
export function entriesOf(text) {
    return text.split(/\r?\n/u).map((l) => l.trim()).filter((l) => l.length > 0 && !l.startsWith("#"));
}

/**
 * The SHA-256 of a list: its entries, one per line, each ended by "\n".
 * @param {string[]} entries The entries.
 * @returns {string} The hash in lower-case hexadecimal.
 */
export function listHash(entries) {
    return createHash("sha256").update(entries.map((e) => `${e}\n`).join("")).digest("hex");
}

/**
 * The migration identifier of an entry ("Master|20261210140149_InitialCreate" → "20261210140149_InitialCreate").
 * @param {string} entry The entry.
 * @returns {string} The identifier.
 */
export function idOf(entry) {
    return entry.slice(entry.indexOf("|") + 1);
}

/**
 * The databases whose released migrations are not the first ones of the head any more.
 * @param {string[]} was The entries of the base.
 * @param {string[]} is The entries of the head.
 * @returns {string[]} The contexts of those databases.
 */
export function brokenContexts(was, is) {
    const contexts = [...new Set([...was, ...is].map((e) => e.slice(0, e.indexOf("|"))))];
    return contexts.filter((context) => {
        const released = was.filter((e) => e.startsWith(`${context}|`));
        const current = is.filter((e) => e.startsWith(`${context}|`));
        return released.some((migration, i) => current[i] !== migration);
    });
}

/**
 * The transitions a record allows: every "`hash` → `hash`" (or "->") in it, as "from→to" in lower case. A pair of equal
 * hashes allows nothing and is left out.
 * @param {string} text The record.
 * @returns {Set<string>} The transitions.
 */
export function recordedTransitions(text) {
    const transitions = new Set();
    for (const match of text.matchAll(/`?([0-9a-f]{64})`?\s*(?:→|->)\s*`?([0-9a-f]{64})`?/giu)) {
        const from = match[1].toLowerCase();
        const to = match[2].toLowerCase();
        if (from !== to) {
            transitions.add(`${from}→${to}`);
        }
    }

    return transitions;
}

/**
 * The files of every migration in a tree listing (`git ls-tree -r <revision> -- src/ODC.Web/Migrations/`): the
 * migration's identifier → its files (path → blob). The model snapshots are no migration and are left out.
 * @param {string} listing The output of git ls-tree (lines "<mode> blob <id>\t<path>").
 * @returns {Map<string, Map<string, string>>} The files by migration.
 */
export function migrationFiles(listing) {
    const files = new Map();
    for (const line of listing.split(/\r?\n/u)) {
        const tab = line.indexOf("\t");
        if (tab < 0) {
            continue;
        }

        const [, type, blob] = line.slice(0, tab).split(" ");
        const path = line.slice(tab + 1);
        const name = path.slice(path.lastIndexOf("/") + 1);
        const id = /^(\d{14}_\w+?)(?:\.Designer)?\.cs$/u.exec(name)?.[1];
        if (type !== "blob" || !path.startsWith(migrationsFolder) || id === undefined) {
            continue;
        }

        if (!files.has(id)) {
            files.set(id, new Map());
        }

        files.get(id).set(path, blob);
    }

    return files;
}

/**
 * The files of the migrations folder that belong to no migration (review R5-W01): every file but the model snapshots
 * and the `<id>.cs` / `<id>.Designer.cs` of a migration.
 * @param {string} listing The output of git ls-tree (lines "<mode> <type> <id>\t<path>").
 * @returns {string[]} Their paths.
 */
export function strayFiles(listing) {
    const stray = [];
    for (const line of listing.split(/\r?\n/u)) {
        const tab = line.indexOf("\t");
        if (tab < 0) {
            continue;
        }

        const path = line.slice(tab + 1);
        const name = path.slice(path.lastIndexOf("/") + 1);
        if (path.startsWith(migrationsFolder) && !/^\d{14}_\w+?(?:\.Designer)?\.cs$/u.test(name) && !/^\w+ModelSnapshot\.cs$/u.test(name)) {
            stray.push(path);
        }
    }

    return stray;
}

/**
 * The migrations both lists name whose files differ between the base and the head (content, path, a file added or
 * removed).
 * @param {string[]} ids The identifiers both lists name.
 * @param {Map<string, Map<string, string>>} before The files of the base.
 * @param {Map<string, Map<string, string>>} after The files of the head.
 * @returns {string[]} A description of each change.
 */
export function changedMigrations(ids, before, after) {
    const changes = [];
    for (const id of ids) {
        const was = before.get(id) ?? new Map();
        const is = after.get(id) ?? new Map();
        for (const [path, blob] of was) {
            if (!is.has(path)) {
                changes.push(`${path} was removed or moved`);
            } else if (is.get(path) !== blob) {
                changes.push(`${path} was changed`);
            }
        }

        for (const path of is.keys()) {
            if (!was.has(path)) {
                changes.push(`${path} was added to the released migration ${id}`);
            }
        }
    }

    return changes;
}

/**
 * Judges the transition from the base to the head.
 * @param {object} input The two sides.
 * @param {string} input.baseList The base's list.
 * @param {string} input.headList The head's list.
 * @param {string} input.record The head's record of the squashes (empty when it has none).
 * @param {Map<string, Map<string, string>>} input.baseFiles The migration files of the base.
 * @param {Map<string, Map<string, string>>} input.headFiles The migration files of the head.
 * @param {string[]} [input.headStray] The files of the head's migrations folder that belong to no migration.
 * @returns {{ ok: boolean, level: "notice" | "error", message: string, from: string, to: string }} The verdict.
 */
export function judge({ baseList, headList, record, baseFiles, headFiles, headStray = [] }) {
    const was = entriesOf(baseList);
    const is = entriesOf(headList);
    const from = listHash(was);
    const to = listHash(is);
    if (headStray.length > 0) {
        return {
            ok: false,
            level: "error",
            message: `The migrations folder holds files that belong to no migration: ${headStray.join(", ")}. A migration is exactly <id>.cs and <id>.Designer.cs (and each context its model snapshot); any other file could change a released migration unseen, so no record allows it.`,
            from,
            to,
        };
    }

    const broken = brokenContexts(was, is);
    const common = was.filter((e) => is.includes(e)).map(idOf);
    const changed = changedMigrations(common, baseFiles, headFiles);

    if (broken.length === 0 && changed.length === 0) {
        const added = is.filter((e) => !was.includes(e));
        const message = added.length === 0 ? "The migration list and the released migrations are unchanged." : `New migrations appended: ${added.join(", ")}.`;
        return { ok: true, level: "notice", message, from, to };
    }

    const what = [
        ...(broken.length > 0 ? [`the released migrations of ${broken.join(", ")} are not the first ones of this change any more (removed, renamed or reordered)`] : []),
        ...(changed.length > 0 ? [`released migrations were edited: ${changed.join("; ")}`] : []),
    ].join("; and ");

    if (recordedTransitions(record).has(`${from}→${to}`)) {
        return { ok: true, level: "notice", message: `A deliberate squash recorded in ${recordPath} (\`${from}\` → \`${to}\`): ${what}.`, from, to };
    }

    const hint = from === to
        ? "The list itself is unchanged, so no record can allow this: restore the released migrations and put the change into a new migration."
        : `Restore them and only append new migrations; a deliberate squash must be recorded in ${recordPath} with this transition: \`${from}\` → \`${to}\`.`;
    return {
        ok: false,
        level: "error",
        message: `In this change ${what}: databases and backups made with them could not be migrated. ${hint}`,
        from,
        to,
    };
}

/**
 * Runs git and returns its output.
 * @param {string[]} args The arguments.
 * @returns {string} The output.
 */
function git(args) {
    return execFileSync("git", args, { encoding: "utf8", stdio: ["ignore", "pipe", "pipe"], maxBuffer: 64 * 1024 * 1024 });
}

/**
 * Whether a revision (a commit or a tree) can be read.
 * @param {string} revision The revision.
 * @returns {boolean} The result.
 */
function readable(revision) {
    try {
        git(["rev-parse", "--verify", "--quiet", `${revision}^{tree}`]);
        return true;
    } catch {
        return false;
    }
}

/**
 * Reads a file of a revision.
 * @param {string} revision The revision.
 * @param {string} path The path.
 * @returns {string | null} The file, or null when the revision has none.
 */
function fileAt(revision, path) {
    try {
        return git(["show", `${revision}:${path}`]);
    } catch {
        return null;
    }
}

/**
 * Writes a GitHub annotation (or a plain line outside GitHub Actions).
 * @param {"notice" | "error"} level The level.
 * @param {string} message The message.
 */
function annotate(level, message) {
    console.log(process.env.GITHUB_ACTIONS === "true" ? `::${level} title=Migration list::${message}` : `${level}: ${message}`);
}

/**
 * The command line.
 * @param {string[]} args The arguments: the base and, optionally, the head.
 * @returns {number} The exit code.
 */
function main(args) {
    const [base, head = "HEAD"] = args;
    if (!base) {
        console.error("Usage: node .github/migrations/migration-list-gate.mjs <base revision> [<head revision>]");
        return 2;
    }

    for (const revision of [base, head]) {
        if (!readable(revision)) {
            annotate("error", `${revision} cannot be read (not fetched, or no such revision): the transition cannot be judged.`);
            return 1;
        }
    }

    const baseList = fileAt(base, listPath);
    if (baseList === null) {
        annotate("notice", `${base} has no ${listPath}: nothing to compare.`);
        return 0;
    }

    const headList = fileAt(head, listPath);
    if (headList === null) {
        annotate("error", `${head} has no ${listPath} any more: the released migrations are no longer pinned.`);
        return 1;
    }

    const verdict = judge({
        baseList,
        headList,
        record: fileAt(head, recordPath) ?? "",
        baseFiles: migrationFiles(git(["ls-tree", "-r", base, "--", migrationsFolder])),
        headFiles: migrationFiles(git(["ls-tree", "-r", head, "--", migrationsFolder])),
        headStray: strayFiles(git(["ls-tree", "-r", head, "--", migrationsFolder])),
    });
    if (verdict.ok && verdict.level === "notice" && !verdict.message.startsWith("A deliberate")) {
        console.log(verdict.message);
    } else {
        annotate(verdict.level, verdict.message);
    }

    console.log(`List of ${base}: ${verdict.from}; list of ${head}: ${verdict.to}.`);
    return verdict.ok ? 0 : 1;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    process.exit(main(process.argv.slice(2)));
}
