// The self-test of the migration gate (node --test .github/migrations/migration-list-gate.test.mjs): its rules on plain
// values, and the command itself on trees of a throwaway git repository (git write-tree: no commits, nothing signed).
import assert from "node:assert/strict";
import { execFileSync, spawnSync } from "node:child_process";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";
import { brokenContexts, changedMigrations, entriesOf, judge, listHash, migrationFiles, recordedTransitions, strayFiles } from "./migration-list-gate.mjs";

/** The gate's script. */
const gate = join(dirname(fileURLToPath(import.meta.url)), "migration-list-gate.mjs");

/** A released list of two databases. */
const released = "# comment\nMaster|20260101000000_InitialCreate\nOrganization|20260101000001_InitialCreate\n";

/**
 * Migration files as git ls-tree lists them.
 * @param {Record<string, string>} files Path → blob.
 * @returns {Map<string, Map<string, string>>} The files by migration.
 */
function filesOf(files) {
    return migrationFiles(Object.entries(files).map(([path, blob]) => `100644 blob ${blob}\t${path}`).join("\n"));
}

/** The files of the released list. */
const releasedFiles = {
    "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "a1",
    "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs": "a2",
    "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs": "s1",
    "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs": "b1",
    "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.Designer.cs": "b2",
};

describe("the rules", () => {
    it("reads entries without comments and hashes them one per line", () => {
        assert.deepEqual(entriesOf(released), ["Master|20260101000000_InitialCreate", "Organization|20260101000001_InitialCreate"]);
        assert.equal(listHash(["a", "b"]), listHash(entriesOf("# x\r\na\r\n\r\nb")));
        assert.notEqual(listHash(["a", "b"]), listHash(["b", "a"]));
    });

    it("allows appending and refuses removing, renaming and reordering per database", () => {
        const was = entriesOf(released);
        assert.deepEqual(brokenContexts(was, [...was, "Master|20260102000000_Next"]), []);
        assert.deepEqual(brokenContexts(was, [was[1], was[0]]), []);
        assert.deepEqual(brokenContexts(was, [was[1]]), ["Master"]);
        assert.deepEqual(brokenContexts(was, ["Master|20260101000000_Renamed", was[1]]), ["Master"]);
        assert.deepEqual(brokenContexts([...was, "Master|20260102000000_Next"], [...was, "Master|20260103000000_Other", "Master|20260102000000_Next"]), ["Master"]);
    });

    it("reads transitions, not states, and ignores a pair of equal hashes", () => {
        const a = "a".repeat(64);
        const b = "b".repeat(64);
        const transitions = recordedTransitions(`| x | \`${a}\` → \`${b}\` | y |\n${b} -> ${b}\nonly ${a}`);
        assert.deepEqual([...transitions], [`${a}→${b}`]);
    });

    it("finds edited, moved, removed and added files of released migrations and leaves the snapshot out", () => {
        const before = filesOf(releasedFiles);
        assert.equal(before.size, 2);
        assert.deepEqual(changedMigrations(["20260101000000_InitialCreate"], before, filesOf(releasedFiles)), []);
        const after = filesOf({
            ...releasedFiles,
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "changed",
            "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs": "s2",
        });
        assert.deepEqual(changedMigrations(["20260101000000_InitialCreate", "20260101000001_InitialCreate"], before, after), ["src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs was changed"]);

        const moved = { ...releasedFiles };
        delete moved["src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.Designer.cs"];
        moved["src/ODC.Web/Migrations/Other/20260101000001_InitialCreate.Designer.cs"] = "b2";
        assert.equal(changedMigrations(["20260101000001_InitialCreate"], before, filesOf(moved)).length, 2);
    });

    it("judges a transition: appended passes, an unrecorded squash or edit fails, a recorded transition passes", () => {
        const files = filesOf(releasedFiles);
        const appended = `${released}Master|20260102000000_Next\n`;
        assert.equal(judge({ baseList: released, headList: appended, record: "", baseFiles: files, headFiles: files }).ok, true);

        const squashed = "Master|20260105000000_InitialCreate\nOrganization|20260105000001_InitialCreate\n";
        const refused = judge({ baseList: released, headList: squashed, record: "", baseFiles: files, headFiles: files });
        assert.equal(refused.ok, false);
        assert.match(refused.message, new RegExp(`\`${refused.from}\` → \`${refused.to}\``, "u"));

        // Only the very transition passes: the state alone (the old format of the record) does not.
        assert.equal(judge({ baseList: released, headList: squashed, record: `\`${refused.to}\``, baseFiles: files, headFiles: files }).ok, false);
        assert.equal(judge({ baseList: released, headList: squashed, record: `\`${refused.from}\` → \`${refused.to}\``, baseFiles: files, headFiles: files }).ok, true);

        // Going back to a recorded list (a later migration deleted) is a transition of its own.
        const back = judge({ baseList: appended, headList: released, record: `\`${listHash(entriesOf(appended))}\` → \`${refused.to}\`\n\`${refused.from}\` → \`${refused.to}\``, baseFiles: files, headFiles: files });
        assert.equal(back.ok, false);

        // A released migration edited under an unchanged list: no record can allow it.
        const edited = filesOf({ ...releasedFiles, "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs": "b9" });
        const verdict = judge({ baseList: released, headList: released, record: `\`${refused.from}\` → \`${refused.from}\``, baseFiles: files, headFiles: edited });
        assert.equal(verdict.ok, false);
        assert.match(verdict.message, /20260101000001_InitialCreate\.cs was changed/u);
    });

    it("finds every file of the migrations folder that is no migration's and refuses it whatever the record says", () => {
        const listing = (files) => Object.entries(files).map(([path, blob]) => `100644 blob ${blob}\t${path}`).join("\n");
        assert.deepEqual(strayFiles(listing(releasedFiles)), []);
        const extra = {
            ...releasedFiles,
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Extra.cs": "x",
            "src/ODC.Web/Migrations/Master/Helpers.cs": "y",
            "src/ODC.Web/Migrations/Organization/trigger.sql": "z",
            "src/ODC.Web/Other/Helpers.cs": "w",
        };
        const stray = strayFiles(listing(extra));
        assert.deepEqual(stray, [
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Extra.cs",
            "src/ODC.Web/Migrations/Master/Helpers.cs",
            "src/ODC.Web/Migrations/Organization/trigger.sql",
        ]);

        // The partial class's third file is not one of the migration's two files, so the file comparison alone would
        // not see it (review R5-W01): the gate refuses it, even under a recorded transition.
        const files = filesOf(releasedFiles);
        assert.deepEqual(changedMigrations(["20260101000000_InitialCreate"], files, filesOf(extra)), []);
        const from = listHash(entriesOf(released));
        const verdict = judge({ baseList: released, headList: released, record: `\`${from}\` → \`${"c".repeat(64)}\``, baseFiles: files, headFiles: filesOf(extra), headStray: stray });
        assert.equal(verdict.ok, false);
        assert.match(verdict.message, /20260101000000_InitialCreate\.Extra\.cs/u);
    });
});

describe("the command", () => {
    /**
     * Runs a test in a throwaway repository and removes it afterwards.
     * @param {(repo: { tree: (files: Record<string, string>) => string, run: (...args: string[]) => { status: number | null, output: string } }) => void} body The test.
     */
    function inRepository(body) {
        const root = mkdtempSync(join(tmpdir(), "odc-migration-gate-"));
        const git = (...args) => execFileSync("git", ["-c", "core.autocrlf=false", ...args], { cwd: root, encoding: "utf8" }).trim();
        try {
            git("init", "--quiet");
            body({
                tree: (files) => {
                    git("rm", "-r", "--cached", "--quiet", "--ignore-unmatch", ".");
                    for (const [path, content] of Object.entries(files)) {
                        mkdirSync(dirname(join(root, path)), { recursive: true });
                        writeFileSync(join(root, path), content);
                        git("add", "--", path);
                    }

                    return git("write-tree");
                },
                run: (...args) => {
                    const result = spawnSync(process.execPath, [gate, ...args], { cwd: root, encoding: "utf8", env: { ...process.env, GITHUB_ACTIONS: "" } });
                    return { status: result.status, output: result.stdout + result.stderr };
                },
            });
        } finally {
            rmSync(root, { recursive: true, force: true });
        }
    }

    /** The files of a repository with the released list. */
    const base = {
        "tests/ODC.UnitTests/Architecture/MigrationList.txt": released,
        "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "class A {}\n",
        "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs": "class B {}\n",
    };

    it("passes an appended migration and fails an edited one, an unreadable base and a list that is gone", () => {
        inRepository(({ tree, run }) => {
            const before = tree(base);
            const appended = tree({
                ...base,
                "tests/ODC.UnitTests/Architecture/MigrationList.txt": `${released}Master|20260102000000_Next\n`,
                "src/ODC.Web/Migrations/Master/20260102000000_Next.cs": "class C {}\n",
            });
            assert.equal(run(before, appended).status, 0);

            const edited = tree({ ...base, "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "class A { int x; }\n" });
            const verdict = run(before, edited);
            assert.equal(verdict.status, 1, verdict.output);
            assert.match(verdict.output, /20260101000000_InitialCreate\.cs was changed/u);

            assert.equal(run("0123456789abcdef0123456789abcdef01234567", appended).status, 1);
            assert.equal(run(before, tree({ "README.md": "x" })).status, 1);
            assert.equal(run(tree({ "README.md": "x" }), before).status, 0);

            const extra = run(before, tree({ ...base, "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Extra.cs": "partial class A {}\n" }));
            assert.equal(extra.status, 1, extra.output);
            assert.match(extra.output, /belong to no migration/u);
        });
    });

    it("passes a squash only with its transition recorded in the head", () => {
        inRepository(({ tree, run }) => {
            const before = tree(base);
            const squash = {
                "tests/ODC.UnitTests/Architecture/MigrationList.txt": "Master|20260105000000_InitialCreate\nOrganization|20260105000001_InitialCreate\n",
                "src/ODC.Web/Migrations/Master/20260105000000_InitialCreate.cs": "class A2 {}\n",
                "src/ODC.Web/Migrations/Organization/20260105000001_InitialCreate.cs": "class B2 {}\n",
            };
            const unrecorded = run(before, tree(squash));
            assert.equal(unrecorded.status, 1);
            const transition = /`[0-9a-f]{64}` → `[0-9a-f]{64}`/u.exec(unrecorded.output)?.[0];
            assert.ok(transition, unrecorded.output);
            assert.equal(run(before, tree({ ...squash, "docs/migration-squashes.md": `| 2026-01-05 | squash | ${transition} | why |\n` })).status, 0);
        });
    });
});
