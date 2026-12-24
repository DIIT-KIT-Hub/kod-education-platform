// The guard of the released migrations on the build server (reviews R5-N02 and R5-V01). MigrationListTests pins the
// migrations against tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt, but a developer may rewrite that
// file on purpose (ODC_UPDATE_MIGRATION_LIST=rewrite) and the test then passes, and it never sees the content of a migration.
// This gate judges the transition from the revision a change goes into (the base) to the change (the head):
//
//   node .github/migrations/migration-list-gate.mjs <base revision> [<head revision>, HEAD by default]
//
// 1. For every database (the "<context>|" part of a line) the migrations of the base must be the first migrations of
//    the head, in the same order: a change may only append.
// 2. Every migration both lists name keeps its files byte for byte (src/ODC.Web/Migrations/**/<id>.cs and
//    <id>.Designer.cs, compared by their git blobs; the model snapshot is left out): a released migration that is
//    edited would leave the databases it already ran in different from the ones it runs in next.
//    The folder of the head holds exactly what its list names (reviews R5-W01, R5-X01): for every migration of the
//    list its `<id>.cs` and `<id>.Designer.cs` in the folder of its database (`Master|…` in Migrations/Master,
//    `Organization|…` in Migrations/Organization), and each database's model snapshot under its one name
//    (MasterDbContextModelSnapshot.cs, OrganizationDbContextModelSnapshot.cs) — nothing else and nothing missing. Any
//    other file there — a third part of a migration's partial class (`<id>.Extra.cs`), a helper its code would call, a
//    resource, a second "snapshot" (`HelperModelSnapshot.cs`) or a migration the list does not name — would change a
//    released migration or the model unseen, so no record allows it. MigrationSourceTests checks the same folder and
//    keeps the migrations' namespaces out of every other one.
// 3. Only a deliberate squash may break rule 1 or 2, and only when docs/migration-squashes.md of the head records that
//    very transition: the SHA-256 of the base's list and of the head's list written as `<base hash>` → `<head hash>`
//    (the hash of a list's entries, one per line, each ended by "\n", comments left out; the gate prints both). A
//    record names a transition, not a state, so going back to a list recorded earlier (a later migration deleted) is a
//    new transition and fails; a record whose two hashes are equal allows nothing.
// 4. A squash is refused, recorded or not, once the base holds a release (review R7-X02): a release is a git tag
//    `v*` (CONTRIBUTING.md, "Releases"), and when `git tag --merged <base> --list "v*"` names one, databases and backups
//    of that release exist that a squash would leave unable to migrate or restore. After the first release migrations
//    are only appended.
// 5. The sources of the server and the build files of the head may not make the compiler record another file than the
//    one a method stands in (review R7-Z01, compiled-sources.mjs): `#line "<id>.cs"` in the snapshot's file would pass
//    MigrationAssemblyTests, which tells the parts of a released migration apart by the files the assembly names. Nor may
//    any source name an interceptor (`InterceptsLocation`), which would replace a call of a released migration from any
//    other file, or a build file turn the feature on (review R7-A01), or give a name another meaning for every source: a
//    `global using`, an alias (review R7-B01). No record allows either.
// 6. What a released migration does stays the same too (review R7-B01): MigrationOperations.txt beside the list holds the
//    fingerprint of the operations each migration builds (MigrationOperationsTests compares it with the compiled
//    migrations), one for every entry of the list and no other. The fingerprint of a migration both lists name never
//    changes, under the same rules as its files (3 and 4), and the file, once the base has it, never goes away.
//
// The base must be readable: a revision that cannot be resolved fails (a push whose previous head was not fetched must
// not pass unseen), and so does a base commit whose release tags cannot be listed. A base that has no list yet passes
// with a notice. Revisions may be commits or trees (the self-test builds trees without commits); a tree has no
// history, so no release.
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { kindOf, sourceProblems } from "./compiled-sources.mjs";

/** The list, relative to the repository's root. */
export const listPath = "tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt";

/** The fingerprints of what the migrations do, relative to the repository's root. */
export const operationsPath = "tests/ODC.ArchitectureTests/MigrationHistory/MigrationOperations.txt";

/** Where the list was before the tests were split into projects (2026-12-20): a base of before still holds it there. */
export const formerListPath = "tests/ODC.UnitTests/Architecture/MigrationList.txt";

/** The record of the deliberate squashes. */
export const recordPath = "docs/migration-squashes.md";

/** The folder of the migrations of both databases. */
export const migrationsFolder = "src/ODC.Web/Migrations/";

/** The pattern of the tags that mark a release (CONTRIBUTING.md, "Releases"). */
export const releaseTagPattern = "v*";

/**
 * The databases of the cabinet, by the context a list's entry names ("Master|…"): the folder of their migrations and
 * the one model snapshot EF Core keeps there (`dotnet ef migrations add … --context <Context>DbContext --output-dir
 * Migrations/<Context>`).
 * @type {ReadonlyMap<string, { folder: string, snapshot: string }>}
 */
export const databases = new Map(["Master", "Organization"].map((context) => [
    context,
    { folder: `${migrationsFolder}${context}/`, snapshot: `${migrationsFolder}${context}/${context}DbContextModelSnapshot.cs` },
]));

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
 * The fingerprints of a file of them ("<entry of the list>|<SHA-256>" per line), and what is wrong with it against the
 * list it stands beside: a line of another form, an entry named twice, one the list does not name, one without a
 * fingerprint.
 * @param {string} text The file.
 * @param {string[]} entries The entries of the list.
 * @returns {{ fingerprints: Map<string, string>, problems: string[] }} The fingerprints by entry, and the problems.
 */
export function fingerprintsOf(text, entries) {
    const fingerprints = new Map();
    const problems = [];
    for (const line of entriesOf(text)) {
        const [, entry, hash] = /^([^|]+\|[^|]+)\|([0-9a-f]{64})$/u.exec(line) ?? [];
        if (entry === undefined) {
            problems.push(`"${line}" is no "<context>|<migration>|<SHA-256>"`);
        } else if (fingerprints.has(entry)) {
            problems.push(`${entry} has two fingerprints`);
        } else {
            fingerprints.set(entry, hash);
            if (!entries.includes(entry)) {
                problems.push(`${entry} is not in the list`);
            }
        }
    }

    problems.push(...entries.filter((entry) => !fingerprints.has(entry)).map((entry) => `${entry} has no fingerprint`));
    return { fingerprints, problems };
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
 * The files the migrations folder must hold for a list (reviews R5-W01, R5-X01): `<id>.cs` and `<id>.Designer.cs` of
 * every entry in the folder of its database, and the model snapshot of each database.
 * @param {string[]} entries The entries of the list.
 * @returns {{ files: Set<string>, unknown: string[] }} The paths, and the entries that name no database of the cabinet.
 */
export function expectedFiles(entries) {
    const files = new Set([...databases.values()].map((d) => d.snapshot));
    const unknown = [];
    for (const entry of entries) {
        const database = databases.get(entry.slice(0, Math.max(entry.indexOf("|"), 0)));
        const id = idOf(entry);
        if (database === undefined || !/^\d{14}_\w+$/u.test(id)) {
            unknown.push(entry);
            continue;
        }

        files.add(`${database.folder}${id}.cs`);
        files.add(`${database.folder}${id}.Designer.cs`);
    }

    return { files, unknown };
}

/**
 * What is wrong with the migrations folder of a revision against its list (reviews R5-W01, R5-X01): a file the list
 * does not account for (a third part of a partial class, a helper, a resource, another `*ModelSnapshot.cs`, a migration
 * the list does not name, a migration in the other database's folder), a file it names that is missing, and an entry
 * that names no database of the cabinet. No record allows any of them.
 * @param {string} listing The output of git ls-tree -r (lines "<mode> <type> <id>\t<path>").
 * @param {string[]} entries The entries of the revision's list.
 * @returns {string[]} A description of each problem.
 */
export function layoutProblems(listing, entries) {
    const { files, unknown } = expectedFiles(entries);
    const present = new Set();
    const problems = unknown.map((entry) => `the list names ${entry}, which is no "<Master|Organization>|<14 digits>_<Name>" migration of the cabinet`);
    for (const line of listing.split(/\r?\n/u)) {
        const tab = line.indexOf("\t");
        if (tab < 0) {
            continue;
        }

        const path = line.slice(tab + 1);
        if (!path.startsWith(migrationsFolder)) {
            continue;
        }

        present.add(path);
        if (!files.has(path)) {
            problems.push(`${path} belongs to no migration of the list`);
        }
    }

    for (const path of files) {
        if (!present.has(path)) {
            problems.push(`${path} is missing`);
        }
    }

    return problems;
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
 * @param {string[]} [input.headLayout] What is wrong with the head's migrations folder against its list
 * ({@link layoutProblems}).
 * @param {string[]} [input.headSources] What in the head's sources and build files could make the assembly name other
 * files than it was built from (compiled-sources.mjs).
 * @param {string | null} [input.baseOperations] The base's fingerprints of what its migrations do, or null when it has none.
 * @param {string | null} [input.headOperations] The head's, or null.
 * @param {string[]} [input.releases] The release tags the base holds (`git tag --merged <base> --list "v*"`).
 * @returns {{ ok: boolean, level: "notice" | "error", message: string, from: string, to: string }} The verdict.
 */
export function judge({ baseList, headList, record, baseFiles, headFiles, headLayout = [], headSources = [], baseOperations = null, headOperations = null, releases = [] }) {
    const was = entriesOf(baseList);
    const is = entriesOf(headList);
    const from = listHash(was);
    const to = listHash(is);
    if (headLayout.length > 0) {
        return {
            ok: false,
            level: "error",
            message: `The migrations folder does not hold exactly the migrations of the list: ${headLayout.join("; ")}. A migration is exactly <id>.cs and <id>.Designer.cs in the folder of its database, and each database has one model snapshot; any other file could change a released migration or the model unseen, so no record allows it.`,
            from,
            to,
        };
    }

    if (headSources.length > 0) {
        return {
            ok: false,
            level: "error",
            message: `The compiled server could name other files than it was built from, or run other code in a migration than its files say: ${headSources.slice(0, 20).join("; ")}${headSources.length > 20 ? `; and ${headSources.length - 20} more` : ""}. No record allows it (.github/migrations/compiled-sources.mjs).`,
            from,
            to,
        };
    }

    if (headOperations === null && baseOperations !== null) {
        return { ok: false, level: "error", message: `${operationsPath} is gone: what the released migrations do is no longer pinned. Restore it.`, from, to };
    }

    const operations = fingerprintsOf(headOperations ?? "", is);
    if (headOperations !== null && operations.problems.length > 0) {
        return {
            ok: false,
            level: "error",
            message: `${operationsPath} does not hold one fingerprint for every migration of the list: ${operations.problems.join("; ")}. Append the new ones with ODC_UPDATE_MIGRATION_LIST=1 (MigrationOperationsTests).`,
            from,
            to,
        };
    }

    const broken = brokenContexts(was, is);
    const common = was.filter((e) => is.includes(e));
    const changed = changedMigrations(common.map(idOf), baseFiles, headFiles);
    const released = fingerprintsOf(baseOperations ?? "", was).fingerprints;
    changed.push(...common.filter((e) => released.has(e) && released.get(e) !== operations.fingerprints.get(e)).map((e) => `the fingerprint of what ${e} does was changed`));

    if (broken.length === 0 && changed.length === 0) {
        const added = is.filter((e) => !was.includes(e));
        const message = added.length === 0 ? "The migration list and the released migrations are unchanged." : `New migrations appended: ${added.join(", ")}.`;
        return { ok: true, level: "notice", message, from, to };
    }

    const what = [
        ...(broken.length > 0 ? [`the released migrations of ${broken.join(", ")} are not the first ones of this change any more (removed, renamed or reordered)`] : []),
        ...(changed.length > 0 ? [`released migrations were edited: ${changed.join("; ")}`] : []),
    ].join("; and ");

    if (releases.length > 0) {
        return {
            ok: false,
            level: "error",
            message: `In this change ${what}, but the base already holds the release${releases.length > 1 ? "s" : ""} ${releases.join(", ")} (git tags ${releaseTagPattern}): databases and backups of a release could not be migrated or restored after a squash, so none is allowed after the first release, recorded in ${recordPath} or not. Restore the released migrations and only append new ones.`,
            from,
            to,
        };
    }

    if (recordedTransitions(record).has(`${from}→${to}`)) {
        return { ok: true, level: "notice", message: `A deliberate squash recorded in ${recordPath} (\`${from}\` → \`${to}\`): ${what}.`, from, to };
    }

    const hint = from === to
        ? "The list itself is unchanged, so no record can allow this: restore the released migrations and put the change into a new migration."
        : `Restore them and only append new migrations; a deliberate squash before the first release must be recorded in ${recordPath} with this transition: \`${from}\` → \`${to}\`.`;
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
 * What is wrong with the sources and the build files of a revision (compiled-sources.mjs): read from its git blobs, in
 * one git process.
 * @param {string} revision The revision.
 * @returns {string[]} A description of each problem.
 */
function sourceProblemsOf(revision) {
    const files = git(["ls-tree", "-r", "-z", "--full-tree", revision]).split("\0").filter((l) => l.length > 0).map((line) => {
        const tab = line.indexOf("\t");
        const [mode, , blob] = line.slice(0, tab).split(" ");
        return { mode, blob, path: line.slice(tab + 1) };
    });
    const wanted = [...new Set(files.filter((f) => f.mode !== "160000" && kindOf(f.path) !== null).map((f) => f.blob))];
    const output = wanted.length === 0
        ? Buffer.alloc(0)
        : execFileSync("git", ["cat-file", "--batch"], { input: wanted.map((b) => `${b}\n`).join(""), maxBuffer: 512 * 1024 * 1024 });
    const contents = new Map();
    for (let at = 0; at < output.length;) {
        const end = output.indexOf(0x0a, at);
        const [blob, type, size] = output.toString("latin1", at, end).split(" ");
        if (type !== "blob") {
            throw new Error(`git cannot read ${blob} (${type})`);
        }

        contents.set(blob, output.subarray(end + 1, end + 1 + Number(size)));
        at = end + 1 + Number(size) + 1;
    }

    const blobs = new Map(files.map((f) => [f.path, f.blob]));
    return sourceProblems(files, (path) => contents.get(blobs.get(path)));
}

/**
 * The release tags a revision holds: the tags `v*` among its commit's ancestors (the commit itself included). A tree
 * has no history and holds none; a commit whose tags git cannot list throws, so the gate fails instead of letting a
 * squash after a release pass.
 * @param {string} revision The revision.
 * @returns {string[]} The tags.
 */
function releasesOf(revision) {
    try {
        git(["rev-parse", "--verify", "--quiet", `${revision}^{commit}`]);
    } catch {
        return [];
    }

    return git(["tag", "--merged", revision, "--list", releaseTagPattern]).split(/\r?\n/u).map((t) => t.trim()).filter((t) => t.length > 0);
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

    const baseList = fileAt(base, listPath) ?? fileAt(base, formerListPath);
    if (baseList === null) {
        annotate("notice", `${base} has no ${listPath}: nothing to compare.`);
        return 0;
    }

    const headList = fileAt(head, listPath);
    if (headList === null) {
        annotate("error", `${head} has no ${listPath} any more: the released migrations are no longer pinned.`);
        return 1;
    }

    let releases;
    try {
        releases = releasesOf(base);
    } catch (error) {
        annotate("error", `The release tags of ${base} cannot be listed (${String(error?.message ?? error).trim()}): whether a squash is still allowed cannot be judged.`);
        return 1;
    }

    const headListing = git(["ls-tree", "-r", head, "--", migrationsFolder]);
    const verdict = judge({
        baseList,
        headList,
        record: fileAt(head, recordPath) ?? "",
        baseFiles: migrationFiles(git(["ls-tree", "-r", base, "--", migrationsFolder])),
        headFiles: migrationFiles(headListing),
        headLayout: layoutProblems(headListing, entriesOf(headList)),
        headSources: sourceProblemsOf(head),
        baseOperations: fileAt(base, operationsPath),
        headOperations: fileAt(head, operationsPath),
        releases,
    });
    if (verdict.ok && verdict.level === "notice" && !verdict.message.startsWith("A deliberate")) {
        console.log(verdict.message);
    } else {
        annotate(verdict.level, verdict.message);
    }

    console.log(`List of ${base}: ${verdict.from}; list of ${head}: ${verdict.to}; releases the base holds: ${releases.length > 0 ? releases.join(", ") : "none"}.`);
    return verdict.ok ? 0 : 1;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    process.exit(main(process.argv.slice(2)));
}
