// The guard of the released migrations on the build server (review R5-N02). MigrationListTests pins the migrations
// against tests/ODC.UnitTests/Architecture/MigrationList.txt, but a developer may rewrite that file on purpose
// (ODC_UPDATE_MIGRATION_LIST=rewrite) and the test then passes. This gate compares the list with the one of the branch
// the change goes into:
//
//   node .github/migrations/migration-list-gate.mjs <base revision>
//
// For every database (the "<context>|" part of a line) the migrations of the base must be the first migrations of the
// change, in the same order: a change may only append. A deliberate squash passes only when docs/migration-squashes.md
// of the change names the SHA-256 of the new list (the hash this gate prints: of the list's entries, one per line, each
// ended by "\n", comments left out), so the squash is a reviewed, recorded decision tied to exactly that list and not a
// local rewrite that slipped through. A base without the list (or a revision that cannot be read) is reported and passes.
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { existsSync, readFileSync } from "node:fs";

/** The list, relative to the repository's root. */
const listPath = "tests/ODC.UnitTests/Architecture/MigrationList.txt";

/** The record of the deliberate squashes. */
const recordPath = "docs/migration-squashes.md";

/**
 * The entries of a list: its lines without comments and empty lines.
 * @param {string} text The file.
 * @returns {string[]} The entries.
 */
function entriesOf(text) {
    return text.split(/\r?\n/u).map((l) => l.trim()).filter((l) => l.length > 0 && !l.startsWith("#"));
}

/**
 * The migrations of one database in their order.
 * @param {string[]} entries The entries.
 * @param {string} context The database's context.
 * @returns {string[]} Its migrations.
 */
function ofContext(entries, context) {
    return entries.filter((e) => e.startsWith(`${context}|`));
}

/**
 * Reads the list of a revision.
 * @param {string} revision The revision.
 * @returns {string | null} The file, or null when the revision has none or cannot be read.
 */
function listAt(revision) {
    try {
        return execFileSync("git", ["show", `${revision}:${listPath}`], { encoding: "utf8", stdio: ["ignore", "pipe", "pipe"] });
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

const base = process.argv[2];
if (!base) {
    console.error("Usage: node .github/migrations/migration-list-gate.mjs <base revision>");
    process.exit(2);
}

const before = listAt(base);
if (before === null) {
    annotate("notice", `${base} has no ${listPath} (or it cannot be read): nothing to compare.`);
    process.exit(0);
}

const now = readFileSync(listPath, "utf8");
const was = entriesOf(before);
const is = entriesOf(now);
const contexts = [...new Set([...was, ...is].map((e) => e.slice(0, e.indexOf("|"))))];
const broken = contexts.filter((context) => {
    const released = ofContext(was, context);
    const current = ofContext(is, context);
    return released.some((migration, i) => current[i] !== migration);
});

if (broken.length === 0) {
    const added = is.filter((e) => !was.includes(e));
    console.log(added.length === 0 ? "The migration list is unchanged." : `New migrations appended: ${added.join(", ")}.`);
    process.exit(0);
}

const hash = createHash("sha256").update(is.map((e) => `${e}\n`).join("")).digest("hex");
const record = existsSync(recordPath) ? readFileSync(recordPath, "utf8") : "";
if (record.toLowerCase().includes(hash)) {
    annotate("notice", `The released migrations of ${broken.join(", ")} were replaced: a deliberate squash recorded in ${recordPath} (${hash}).`);
    process.exit(0);
}

annotate(
    "error",
    `The released migrations of ${broken.join(", ")} in ${base} are not the first ones of this change any more (removed, renamed or reordered): `
        + "databases and backups made with them could not be migrated. Restore them and only append new migrations. "
        + `A deliberate squash must be recorded in ${recordPath} with the SHA-256 of the new list: ${hash}.`,
);
process.exit(1);
