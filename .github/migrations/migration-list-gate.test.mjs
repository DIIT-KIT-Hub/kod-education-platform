// The self-test of the migration gate (node --test .github/migrations/migration-list-gate.test.mjs): its rules on plain
// values, and the command itself on trees of a throwaway git repository (git write-tree: no commits, nothing signed).
import assert from "node:assert/strict";
import { execFileSync, spawnSync } from "node:child_process";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";
import { buildFileProblems, kindOf, namesInterceptor, refusedDirectives, refusedUsings, sourceProblems } from "./compiled-sources.mjs";
import { brokenContexts, changedMigrations, entriesOf, expectedFiles, fingerprintsOf, formerListPath, judge, layoutProblems, listHash, listPath, migrationFiles, operationsPath, recordedTransitions } from "./migration-list-gate.mjs";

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

/** The files of the released list: exactly its migrations' two files each and both model snapshots. */
const releasedFiles = {
    "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "a1",
    "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs": "a2",
    "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs": "s1",
    "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs": "b1",
    "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.Designer.cs": "b2",
    "src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs": "s2",
};

/**
 * Fingerprints of the released list.
 * @param {string} master The one digit the master's fingerprint is made of.
 * @returns {string} The file.
 */
const fingerprints = (master = "a") => `# comment\nMaster|20260101000000_InitialCreate|${master.repeat(64)}\nOrganization|20260101000001_InitialCreate|${"b".repeat(64)}\n`;

/**
 * A tree listing as git ls-tree -r prints it.
 * @param {Record<string, string>} files Path → blob.
 * @returns {string} The listing.
 */
function listingOf(files) {
    return Object.entries(files).map(([path, blob]) => `100644 blob ${blob}\t${path}`).join("\n");
}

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

    it("expects exactly the two files of every listed migration in its database's folder and both snapshots", () => {
        const { files, unknown } = expectedFiles(entriesOf(released));
        assert.deepEqual([...files].sort(), Object.keys(releasedFiles).sort());
        assert.deepEqual(unknown, []);
        assert.deepEqual(expectedFiles(["Other|20260101000000_A", "Master|InitialCreate", "Master|20260101000000_A"]).unknown, ["Other|20260101000000_A", "Master|InitialCreate"]);
        assert.deepEqual(layoutProblems(listingOf(releasedFiles), entriesOf(released)), []);
    });

    it("finds every file of the migrations folder that is no listed migration's and refuses it whatever the record says", () => {
        const extra = {
            ...releasedFiles,
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Extra.cs": "x",
            "src/ODC.Web/Migrations/Master/Helpers.cs": "y",
            "src/ODC.Web/Migrations/Organization/trigger.sql": "z",
            "src/ODC.Web/Other/Helpers.cs": "w",
        };
        const stray = layoutProblems(listingOf(extra), entriesOf(released));
        assert.deepEqual(stray, [
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Extra.cs belongs to no migration of the list",
            "src/ODC.Web/Migrations/Master/Helpers.cs belongs to no migration of the list",
            "src/ODC.Web/Migrations/Organization/trigger.sql belongs to no migration of the list",
        ]);

        // The partial class's third file is not one of the migration's two files, so the file comparison alone would
        // not see it (review R5-W01): the gate refuses it, even under a recorded transition.
        const files = filesOf(releasedFiles);
        assert.deepEqual(changedMigrations(["20260101000000_InitialCreate"], files, filesOf(extra)), []);
        const from = listHash(entriesOf(released));
        const verdict = judge({ baseList: released, headList: released, record: `\`${from}\` → \`${"c".repeat(64)}\``, baseFiles: files, headFiles: filesOf(extra), headLayout: stray });
        assert.equal(verdict.ok, false);
        assert.match(verdict.message, /20260101000000_InitialCreate\.Extra\.cs/u);
    });

    it("refuses a second model snapshot, an undeclared migration, one in the other database's folder and missing files (review R5-X01)", () => {
        const entries = entriesOf(released);
        // A file named like a snapshot is no snapshot: each database has exactly one, under its context's name.
        assert.deepEqual(layoutProblems(listingOf({ ...releasedFiles, "src/ODC.Web/Migrations/Master/HelperModelSnapshot.cs": "h" }), entries), ["src/ODC.Web/Migrations/Master/HelperModelSnapshot.cs belongs to no migration of the list"]);
        // A migration's code the list does not name (its partial class could add to a released one, or run unpinned).
        assert.deepEqual(layoutProblems(listingOf({ ...releasedFiles, "src/ODC.Web/Migrations/Master/20260101000009_Hidden.cs": "u" }), entries), ["src/ODC.Web/Migrations/Master/20260101000009_Hidden.cs belongs to no migration of the list"]);
        assert.deepEqual(layoutProblems(listingOf({ ...releasedFiles, "src/ODC.Web/Migrations/20260101000009_Hidden.Designer.cs": "u" }), entries), ["src/ODC.Web/Migrations/20260101000009_Hidden.Designer.cs belongs to no migration of the list"]);
        // A listed migration in the folder of the other database.
        const moved = { ...releasedFiles };
        delete moved["src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs"];
        moved["src/ODC.Web/Migrations/Master/20260101000001_InitialCreate.cs"] = "b1";
        assert.deepEqual(layoutProblems(listingOf(moved), entries), [
            "src/ODC.Web/Migrations/Master/20260101000001_InitialCreate.cs belongs to no migration of the list",
            "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs is missing",
        ]);
        // A designer file or a snapshot that is missing, and an entry of no database of the cabinet.
        const missing = { ...releasedFiles };
        delete missing["src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs"];
        delete missing["src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs"];
        assert.deepEqual(layoutProblems(listingOf(missing), [...entries, "Logs|20260101000002_InitialCreate"]), [
            "the list names Logs|20260101000002_InitialCreate, which is no \"<Master|Organization>|<14 digits>_<Name>\" migration of the cabinet",
            "src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs is missing",
            "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs is missing",
        ]);
    });

    it("refuses a squash, recorded or not, once the base holds a release (review R7-X02)", () => {
        const files = filesOf(releasedFiles);
        const squashed = "Master|20260105000000_InitialCreate\nOrganization|20260105000001_InitialCreate\n";
        const record = `\`${listHash(entriesOf(released))}\` → \`${listHash(entriesOf(squashed))}\``;
        assert.equal(judge({ baseList: released, headList: squashed, record, baseFiles: files, headFiles: files }).ok, true);

        const refused = judge({ baseList: released, headList: squashed, record, baseFiles: files, headFiles: files, releases: ["v1.0.0"] });
        assert.equal(refused.ok, false);
        assert.match(refused.message, /release v1\.0\.0/u);

        // An edit of a released migration is refused alike; appending stays allowed after a release.
        const edited = filesOf({ ...releasedFiles, "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "a9" });
        assert.equal(judge({ baseList: released, headList: released, record, baseFiles: files, headFiles: edited, releases: ["v1.0.0", "v1.1.0"] }).ok, false);
        assert.equal(judge({ baseList: released, headList: `${released}Master|20260102000000_Next\n`, record: "", baseFiles: files, headFiles: files, releases: ["v1.0.0"] }).ok, true);
    });

    it("pins what the released migrations do like their files (review R7-B01)", () => {
        const entries = entriesOf(released);
        assert.deepEqual(fingerprintsOf(fingerprints(), entries).problems, []);
        assert.equal(fingerprintsOf(fingerprints(), entries).fingerprints.get("Master|20260101000000_InitialCreate"), "a".repeat(64));
        assert.deepEqual(fingerprintsOf(`${fingerprints()}Master|20260101000000_InitialCreate|${"c".repeat(64)}\nMaster|2_B|${"c".repeat(64)}\nMaster|1_A|xyz\n`, [...entries, "Master|3_C"]).problems, [
            "Master|20260101000000_InitialCreate has two fingerprints",
            "Master|2_B is not in the list",
            "\"Master|1_A|xyz\" is no \"<context>|<migration>|<SHA-256>\"",
            "Master|3_C has no fingerprint",
        ]);

        const files = filesOf(releasedFiles);
        const same = { baseList: released, headList: released, record: "", baseFiles: files, headFiles: files };
        // The first fingerprints of all, unchanged ones, and none on either side (a base of before them).
        assert.equal(judge({ ...same, headOperations: fingerprints() }).ok, true);
        assert.equal(judge({ ...same, baseOperations: fingerprints(), headOperations: fingerprints() }).ok, true);
        assert.equal(judge(same).ok, true);

        // Changed under an unchanged list, gone, and a new migration without one.
        const from = listHash(entries);
        const changed = judge({ ...same, record: `\`${from}\` → \`${from}\``, baseOperations: fingerprints(), headOperations: fingerprints("c") });
        assert.equal(changed.ok, false);
        assert.match(changed.message, /what Master\|20260101000000_InitialCreate does was changed/u);
        assert.match(judge({ ...same, baseOperations: fingerprints() }).message, /is gone/u);
        const next = { ...same, headList: `${released}Master|20260102000000_Next\n`, baseOperations: fingerprints() };
        assert.match(judge({ ...next, headOperations: fingerprints() }).message, /20260102000000_Next has no fingerprint/u);
        const appended = `${fingerprints()}Master|20260102000000_Next|${"d".repeat(64)}\n`;
        assert.equal(judge({ ...next, headOperations: appended, releases: ["v1.0.0"] }).ok, true);
        assert.equal(judge({ ...next, headOperations: appended.replace("a".repeat(64), "c".repeat(64)), releases: ["v1.0.0"] }).ok, false);

        // A squash: recorded before a release, never after one.
        const squashed = "Master|20260105000000_InitialCreate\nOrganization|20260105000001_InitialCreate\n";
        const squash = {
            ...same,
            headList: squashed,
            record: `\`${from}\` → \`${listHash(entriesOf(squashed))}\``,
            baseOperations: fingerprints(),
            headOperations: entriesOf(squashed).map((e) => `${e}|${"e".repeat(64)}\n`).join(""),
        };
        assert.equal(judge(squash).ok, true);
        assert.equal(judge({ ...squash, record: "" }).ok, false);
        assert.equal(judge({ ...squash, releases: ["v1.0.0"] }).ok, false);
    });

    it("refuses usings that could give a name another meaning, however they are written (review R7-B01)", () => {
        const refused = [
            "global using System.Text;", "global using static System.Math;", "global /* a * b */ // c\n using\tSystem.Text;", "using ReferentialAction = ODC.Web.Hidden;",
            "using @ReferentialAction=ODC.Web.Hidden;", "using Referential\\u0041ction = ODC.Web.Hidden;", "using Referential\u200DAction = ODC.Web.Hidden;", "using unsafe Pointer = int*;",
            "using Pair = (int A, int B);", "using /* a */ ReferentialAction // b\r\n = ODC.Web.Hidden;", "using\n#nullable disable\nReferentialAction = ODC.Web.Hidden;",
            "namespace ODC.Web { using ReferentialAction = ODC.Web.Hidden; }", "using P = ODC.Web.Hidden;",
        ];
        for (const source of refused) {
            assert.equal(refusedUsings(`using System;\n${source}\nclass A { }\n`).length, 1, JSON.stringify(source));
        }

        assert.equal(refusedUsings("global using ReferentialAction = ODC.Web.Hidden;").length, 2);
        const harmless = [
            "using System.Text;", "using static System.Math;", "using P = ODC.SharedKernel.Access.Permissions;", "using var stream = Open();", "using Stream stream = Open();",
            "await using var stream = Open();", "using (stream = Open()) { }", "using (var stream = Open()) { }", "var type = global::System.Type.EmptyTypes;", "// what a person is using = nothing",
        ];
        for (const source of harmless) {
            assert.deepEqual(refusedUsings(source), [], source);
        }

        // A build file's usings reach every source as well: only the listed namespaces, with no alias.
        for (const element of [
            "<Using Include=\"ODC.Web.Hidden\" />", "<Using Include=\"Xunit\" Alias=\"ReferentialAction\" />", "<Using Include=\"Xunit\" Static=\"true\" />", "<Using Include=\"Xunit\"><Alias>A</Alias></Using>",
            "<Using Include=\"Xunit;ODC.Web.Hidden\" />", "<using Update=\"Xunit\" Alias=\"A\" />", "<Using Remove=\"System\" />", "<ItemDefinitionGroup><Using><Alias>A</Alias></Using></ItemDefinitionGroup>",
            "<ImplicitUsings>disable</ImplicitUsings>", "<ImplicitUsings Condition=\"'$(A)' == ''\">enable</ImplicitUsings>", "<implicitusings>false</implicitusings>",
        ]) {
            assert.ok(buildFileProblems(`<Project>\n  ${element}\n</Project>`).length > 0, element);
        }

        assert.deepEqual(buildFileProblems("<Project>\n  <ImplicitUsings>enable</ImplicitUsings>\n  <Using Include=\"Xunit\" />\n</Project>"), []);
    });

    it("refuses every directive that could name another file, as C# reads it (review R7-Z01)", () => {
        // Every form the compiler obeys (measured with csc 11.0.101).
        const forms = [
            "#line 1 \"x.cs\"", "\t #line 1 \"x.cs\"", "# \t line 1 \"x.cs\"", "\u00A0#\u3000line 1 \"x.cs\"", "\v\f#line 1 \"x.cs\"",
            "\u001A#line 1 \"x.cs\"", "\uFEFF#line 1 \"x.cs\"", "#line (1,1)-(2,2) \"x.cs\"", "#line hidden", "#line default", "#line",
            "#pragma checksum \"x.cs\" \"{8829d00f-11b8-4213-878b-770e8597ac16}\" \"00\"", "# pragma\tchecksum \"x.cs\"",
            "#r \"x.dll\"", "#load \"x.cs\"", "#:property PathMap=a=b", "#!x", "#unknown", "#",
        ];
        for (const form of forms) {
            for (const start of ["", "class A { }\n", "class A { }\r\n", "class A { }\r", "class A { }\u0085", "class A { }\u2028", "class A { }\u2029"]) {
                assert.equal(refusedDirectives(`${start}${form}\nclass B { }\n`).length, 1, JSON.stringify(start + form));
            }
        }

        // The harmless ones, and what is no directive: `#` inside a line.
        const harmless = [
            "#nullable disable", "#pragma warning disable RS0030 // reason", "  #  pragma  warning restore", "#region Parts", "#endregion", "#if DEBUG", "#elif X", "#else", "#endif",
            "#define X", "#undef X", "#error no", "#warning later", "var a = \"#line 1\";", "// #line 1", "/* #line 1 */", "var c = '#';",
        ];
        assert.deepEqual(refusedDirectives(harmless.join("\n")), []);
        assert.deepEqual(refusedDirectives("#iffy\n#pragma warnings\n#pragma\n#regionline"), ["#iffy", "#pragma warnings", "#pragma", "#regionline"]);

        // Inside a raw string or a comment over several lines it is no directive; refusing it there is the safe side.
        assert.equal(refusedDirectives("/*\n#line 1\n*/").length, 1);
    });

    it("refuses build files that map paths, name sources by hand, add generators or import other files (review R7-Z01)", () => {
        const refused = [
            "<PathMap>a=b</PathMap>", "<pathmap>a=b</pathmap>", "<AppendedPathMap />", "<CompilerResponseFile>x.rsp</CompilerResponseFile>",
            "<Compile Include=\"../x.txt\" />", "<compile\n  Update=\"x\" />", "< Compile Include=\"x\" />", "<Analyzer Include=\"g.dll\" />",
            "<ProjectReference Include=\"g.csproj\" OutputItemType=\"Analyzer\" />", "<Csc Sources=\"x\" />", "<UsingTask TaskName=\"x\" />",
            "<!DOCTYPE p [<!ENTITY x SYSTEM \"x\">]>", "<Import Project=\"x.xml\" />", "<Import Project='x.txt' />", "<Import Project=\"*\" />", "<Import Sdk=\"x\" />",
        ];
        for (const text of refused) {
            assert.ok(buildFileProblems(`<Project>\n  ${text}\n</Project>`).length > 0, text);
        }

        assert.deepEqual(buildFileProblems("<Project>\n  <Import Project=\"../../ODC.Server.props\" />\n  <Exec Command=\"pnpm build\" />\n  <InternalsVisibleTo Include=\"x\" />\n</Project>"), []);
    });

    it("finds the attribute of an interceptor however its name is written (review R7-A01)", () => {
        // Every form the compiler reads as the same identifier.
        const named = [
            "[System.Runtime.CompilerServices.InterceptsLocation(1, \"x\")]", "[InterceptsLocationAttribute(1, \"x\")]", "[@InterceptsLocation(1, \"x\")]",
            "[\\u0049nterceptsLocation(1, \"x\")]", "[Intercepts\\U0000004Cocation(1, \"x\")]", "[Intercepts\\u004cocation(1, \"x\")]",
            "[Intercepts\u200DLocation(1, \"x\")]", "[Intercepts\u00ADLocation(1, \"x\")]", "[Intercepts\\u200DLocation(1, \"x\")]", "[Inter\\U0000200Cce\\u0070tsLocation(1, \"x\")]",
            "global using Other = System.Runtime.CompilerServices.InterceptsLocationAttribute;",
            "namespace System.Runtime.CompilerServices { sealed class InterceptsLocationAttribute(int version, string data) : Attribute; }",
        ];
        for (const source of named) {
            assert.equal(namesInterceptor(`class A { }\n${source}\n`), true, JSON.stringify(source));
        }

        // EF Core's interceptors are none, and a malformed or far escape stays text.
        for (const source of ["class AuditInterceptor : SaveChangesInterceptor { }", "var a = \"\\u00\" + \"\\UFFFFFFFF\";", "// intercepts a location"]) {
            assert.equal(namesInterceptor(source), false, source);
        }
    });

    it("refuses build files that turn interceptors on or reach a build file this check does not read (review R7-A01)", () => {
        const refused = [
            "<InterceptorsNamespaces>$(InterceptorsNamespaces);ODC.Web</InterceptorsNamespaces>", "<interceptorspreviewnamespaces>ODC.Web</interceptorspreviewnamespaces>",
            "<Features>$(Features);$(Hidden)=ODC.Web</Features>", "<Exec Command=\"dotnet build -p:InterceptorsNamespaces=ODC.Web\" />",
            "<Output TaskParameter=\"Value\" PropertyName=\"Interceptors$(Nothing)Namespaces\" />", "<Output TaskParameter=\"Value\" PropertyName=\"&#x49;nterceptorsNamespaces\" />",
            "<Output TaskParameter=\"Value\" PropertyName=\"&#0000073;nterceptorsNamespaces\" />", "<Output TaskParameter=\"Lines\" ItemName=\"Compile\" />",
            "<CustomAfterMicrosoftCommonTargets>x.xml</CustomAfterMicrosoftCommonTargets>", "<DirectoryBuildTargetsPath>x.xml</DirectoryBuildTargetsPath>", "<AfterMicrosoftNETSdkTargets>x.xml</AfterMicrosoftNETSdkTargets>",
            "<CscToolPath>x</CscToolPath>", "<RoslynTargetsPath>x</RoslynTargetsPath>", "<MSBuildProjectExtensionsPath>x</MSBuildProjectExtensionsPath>", "<MSBuild Projects=\"x.xml\" />",
            "<Sdk Name=\"Other.Sdk\" />", "<Import Project=\"a.props\" Sdk=\"Other.Sdk\" />", "<Import Project=\"a.props\" Condition=\"'a' > 'b'\" Sdk='Other.Sdk' />",
            "<Import Project=\"../../tools/Hidden/a.targets\" />", "<Import Project=\"..\\..\\Tools\\a.props\" />", "<Import Project=\"$(Folder)/a.props\" />", "<Import Project=\"/elsewhere/a.props\" />",
            "<Import Project=\"C:\\elsewhere\\a.props\" />", "<Import Project=\"%74ools/a.props\" />", "<Import Project=\"&#116;ools/a.props\" />",
            "<Import Condition='&apos;a&apos; != &apos; Project=\"a.props\"&apos;' Project=\"x.xml\" />",
        ];
        for (const text of refused) {
            assert.ok(buildFileProblems(`<Project>\n  ${text}\n</Project>`).length > 0, text);
        }

        assert.ok(buildFileProblems("<Project Sdk=\"Microsoft.NET.Sdk;Other.Sdk/1.0\" />").length > 0);
        assert.deepEqual(buildFileProblems([
            "<Project Sdk=\"Microsoft.NET.Sdk.Web\">", "<Import Project=\"..\\ODC.Server.props\" Condition=\"'$(A)' > '1'\" />", "<Target Name=\"A\" BeforeTargets=\"Build\">",
            "<Exec Command=\"pnpm build\"><Output TaskParameter=\"ExitCode\" PropertyName=\"ClientExitCode\" /></Exec>", "</Target>", "<OutputType>Exe</OutputType>", "</Project>",
        ].join("\n")), []);
    });

    it("reads every source of the server and every build file but the tools', as the text the compiler would read (review R7-Z01)", () => {
        assert.deepEqual(
            ["src/ODC.Web/A.cs", "src/ODC.Web/A.CS", "src/ODC.Web/ODC.Web.csproj", "Directory.Build.props", "src/ODC.Web/ODC.Web.csproj.user", "src/ODC.Web/Properties/PublishProfiles/a.pubxml", "tools/SampleSigner/SampleSigner.csproj", "tools/SampleSigner/A.cs", "tests/ODC.Platform.UnitTests/A.cs", "src/ODC.Client/a.ts"].map(kindOf),
            ["source", "source", "build", "build", "build", "build", null, null, null, null]);

        const problemsOf = (path, content, mode = "100644") => sourceProblems([{ mode, path }], () => Buffer.from(content));
        assert.deepEqual(problemsOf("src/A.cs", "class A { }"), []);
        assert.deepEqual(problemsOf("src/A.cs", "#line 1 \"B.cs\"\r\nclass A { }"), ["src/A.cs holds the directive \"#line 1 \"B.cs\"\""]);
        assert.deepEqual(problemsOf("src/A.cs", Buffer.from("\uFEFF#line 1 \"B.cs\"", "utf16le")), ["src/A.cs is not UTF-8"]);
        assert.match(problemsOf("src/A.cs", Buffer.from("#line 1 \"B.cs\"", "utf16le"))[0], /U\+0000/u);
        assert.deepEqual(problemsOf("src/A.cs", Buffer.from([0xa0, 0x23, 0x6c])), ["src/A.cs is not UTF-8"]);
        assert.match(problemsOf("src/A.cs", "B.cs", "120000")[0], /symbolic link/u);
        assert.match(problemsOf("src/Parts", "", "160000")[0], /submodule/u);
        assert.match(problemsOf("src/ODC.Web/A.cshtml", "")[0], /Razor/u);
        assert.match(problemsOf("Directory.Build.rsp", "")[0], /response file/u);
        assert.match(problemsOf("src/A.cs", "[\\u0049nterceptsLocation(1, \"x\")] class A { }")[0], /src\/A\.cs names InterceptsLocation/u);
        assert.match(problemsOf("Directory.Build.targets", "<Project><PropertyGroup><PathMap>a=b</PathMap></PropertyGroup></Project>")[0], /PathMap/u);
    });
});

describe("the command", () => {
    /**
     * Runs a test in a throwaway repository and removes it afterwards.
     * @param {(repo: { tree: (files: Record<string, string>) => string, commit: (tree: string, parent?: string) => string, tag: (name: string, commit: string) => void, run: (...args: string[]) => { status: number | null, output: string } }) => void} body The test.
     */
    function inRepository(body) {
        const root = mkdtempSync(join(tmpdir(), "odc-migration-gate-"));
        const git = (...args) => execFileSync("git", ["-c", "core.autocrlf=false", ...args], { cwd: root, encoding: "utf8" }).trim();
        try {
            git("init", "--quiet");
            // The commits of the release tests need an author; the identity is this repository's own.
            git("config", "user.name", "Migration gate self-test");
            git("config", "user.email", "self-test@example.invalid");
            body({
                commit: (tree, parent) => git("commit-tree", tree, ...(parent ? ["-p", parent] : []), "-m", "self-test"),
                tag: (name, commit) => {
                    git("tag", name, commit);
                },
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
        "tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt": released,
        "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.cs": "class A {}\n",
        "src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs": "partial class A {}\n",
        "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs": "class MasterSnapshot {}\n",
        "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.cs": "class B {}\n",
        "src/ODC.Web/Migrations/Organization/20260101000001_InitialCreate.Designer.cs": "partial class B {}\n",
        "src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs": "class OrganizationSnapshot {}\n",
    };

    /** The files of a squash of the released list. */
    const squash = {
        "tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt": "Master|20260105000000_InitialCreate\nOrganization|20260105000001_InitialCreate\n",
        "src/ODC.Web/Migrations/Master/20260105000000_InitialCreate.cs": "class A2 {}\n",
        "src/ODC.Web/Migrations/Master/20260105000000_InitialCreate.Designer.cs": "partial class A2 {}\n",
        "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs": "class MasterSnapshot {}\n",
        "src/ODC.Web/Migrations/Organization/20260105000001_InitialCreate.cs": "class B2 {}\n",
        "src/ODC.Web/Migrations/Organization/20260105000001_InitialCreate.Designer.cs": "partial class B2 {}\n",
        "src/ODC.Web/Migrations/Organization/OrganizationDbContextModelSnapshot.cs": "class OrganizationSnapshot {}\n",
    };

    it("reads the list of a base of before the tests were split where it was then", () => {
        inRepository(({ tree, run }) => {
            const { [listPath]: list, ...migrations } = base;
            const before = tree({ ...migrations, [formerListPath]: list });
            assert.equal(run(before, tree(base)).status, 0);

            // Moving the list hides nothing: a migration missing from the moved one, or a list left at the former place.
            const shorter = run(before, tree({ ...base, [listPath]: list.replace(/^Master.*\n/mu, "") }));
            assert.equal(shorter.status, 1, shorter.output);
            const left = run(before, tree({ ...migrations, [formerListPath]: list }));
            assert.equal(left.status, 1, left.output);
            assert.match(left.output, /no longer pinned/u);
        });
    });

    it("passes an appended migration and fails an edited one, an unreadable base and a list that is gone", () => {
        inRepository(({ tree, run }) => {
            const before = tree(base);
            const appended = tree({
                ...base,
                "tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt": `${released}Master|20260102000000_Next\n`,
                "src/ODC.Web/Migrations/Master/20260102000000_Next.cs": "class C {}\n",
                "src/ODC.Web/Migrations/Master/20260102000000_Next.Designer.cs": "partial class C {}\n",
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
            assert.match(extra.output, /belongs to no migration of the list/u);
        });
    });

    it("fails a released migration that does something else with every file of it unchanged (review R7-B01)", () => {
        inRepository(({ tree, run }) => {
            const pinned = { ...base, [operationsPath]: fingerprints() };
            const before = tree(pinned);
            assert.equal(run(tree(base), before).status, 0);
            assert.equal(run(before, before).status, 0);
            const changed = run(before, tree({ ...pinned, [operationsPath]: fingerprints("c") }));
            assert.equal(changed.status, 1, changed.output);
            assert.match(changed.output, /what Master\|20260101000000_InitialCreate does was changed/u);
            const gone = run(before, tree(base));
            assert.equal(gone.status, 1, gone.output);
            assert.match(gone.output, /is gone/u);

            // The reviewer's way there: an alias for the whole project, in a file of its own.
            const alias = run(before, tree({ ...pinned, "src/ODC.Web/Hosting/Usings.cs": "global using ReferentialAction = ODC.Web.Hidden;\n" }));
            assert.equal(alias.status, 1, alias.output);
            assert.match(alias.output, /Usings\.cs holds a global using/u);
        });
    });

    it("fails a second model snapshot, an undeclared migration and a missing designer file (review R5-X01)", () => {
        inRepository(({ tree, run }) => {
            const before = tree(base);
            assert.equal(run(before, tree(base)).status, 0);

            // The reviewer's reproduction: both passed the gate (exit 0) when any *ModelSnapshot.cs and any
            // "<14 digits>_Name.cs" counted as a migration's file.
            const snapshot = run(before, tree({ ...base, "src/ODC.Web/Migrations/Master/HelperModelSnapshot.cs": "partial class A { void Up() {} }\n" }));
            assert.equal(snapshot.status, 1, snapshot.output);
            assert.match(snapshot.output, /HelperModelSnapshot\.cs belongs to no migration of the list/u);
            const undeclared = run(before, tree({ ...base, "src/ODC.Web/Migrations/Organization/20260101000002_Hidden.cs": "class Hidden {}\n" }));
            assert.equal(undeclared.status, 1, undeclared.output);
            assert.match(undeclared.output, /20260101000002_Hidden\.cs belongs to no migration of the list/u);

            const missing = { ...base };
            delete missing["src/ODC.Web/Migrations/Master/20260101000000_InitialCreate.Designer.cs"];
            const incomplete = run(before, tree(missing));
            assert.equal(incomplete.status, 1, incomplete.output);
            assert.match(incomplete.output, /20260101000000_InitialCreate\.Designer\.cs is missing/u);
        });
    });

    it("passes a squash only with its transition recorded in the head", () => {
        inRepository(({ tree, run }) => {
            const before = tree(base);
            const unrecorded = run(before, tree(squash));
            assert.equal(unrecorded.status, 1);
            const transition = /`[0-9a-f]{64}` → `[0-9a-f]{64}`/u.exec(unrecorded.output)?.[0];
            assert.ok(transition, unrecorded.output);
            assert.equal(run(before, tree({ ...squash, "docs/migration-squashes.md": `| 2026-01-05 | squash | ${transition} | why |\n` })).status, 0);
        });
    });

    it("refuses a recorded squash once a release tag v* is among the base's ancestors (review R7-X02)", () => {
        inRepository(({ tree, commit, tag, run }) => {
            const first = commit(tree(base));
            const before = commit(tree({ ...base, "README.md": "x\n" }), first);
            const transition = /`[0-9a-f]{64}` → `[0-9a-f]{64}`/u.exec(run(before, tree(squash)).output)?.[0];
            assert.ok(transition);
            const recorded = { ...squash, "docs/migration-squashes.md": `| 2026-01-05 | squash | ${transition} | why |\n` };
            const head = commit(tree(recorded), before);

            // No release yet (a tag of another pattern, or one on the head only, is none of the base's releases).
            tag("draft-1", first);
            tag("v9.9.9", head);
            const unreleased = run(before, head);
            assert.equal(unreleased.status, 0, unreleased.output);
            assert.match(unreleased.output, /releases the base holds: none/u);

            // A release on an ancestor of the base: the recorded squash is refused, appending still passes.
            tag("v1.0.0", first);
            const released_ = run(before, head);
            assert.equal(released_.status, 1, released_.output);
            assert.match(released_.output, /already holds the release v1\.0\.0/u);
            const appended = commit(tree({
                ...base,
                "README.md": "x\n",
                "tests/ODC.ArchitectureTests/MigrationHistory/MigrationList.txt": `${released}Master|20260102000000_Next\n`,
                "src/ODC.Web/Migrations/Master/20260102000000_Next.cs": "class C {}\n",
                "src/ODC.Web/Migrations/Master/20260102000000_Next.Designer.cs": "partial class C {}\n",
            }), before);
            assert.equal(run(before, appended).status, 0);
        });
    });

    it("refuses a third part of a released migration that #line names as the migration's own file, also after a release (review R7-Z01)", () => {
        inRepository(({ tree, commit, tag, run }) => {
            const snapshot = "src/ODC.Web/Migrations/Master/MasterDbContextModelSnapshot.cs";
            const server = { ...base, "Directory.Build.props": "<Project />\n", "src/ODC.Web/ODC.Web.csproj": "<Project Sdk=\"Microsoft.NET.Sdk.Web\" />\n", "src/ODC.Web/Program.cs": "#nullable disable\nclass Program {}\n" };
            const before = commit(tree(server));
            tag("v1.0.0", before);
            assert.equal(run(before, commit(tree({ ...server, "README.md": "x\n" }), before)).status, 0);

            // The reviewer's reproduction: the snapshot's file is compared with nothing, and the layout stays the list's.
            const hidden = run(before, commit(tree({ ...server, [snapshot]: "class MasterSnapshot {}\n#line 1 \"20260101000000_InitialCreate.cs\"\npartial class A { void UpOperations() {} }\n" }), before));
            assert.equal(hidden.status, 1, hidden.output);
            assert.match(hidden.output, /MasterDbContextModelSnapshot\.cs holds the directive "#line 1 /u);

            // The same outside the migrations folder, and the ways around the directive.
            for (const [path, content, expected] of [
                ["src/ODC.Web/Program.cs", "class Program {}\r # line 1 \"20260101000000_InitialCreate.cs\"\r", /Program\.cs holds the directive/u],
                ["src/ODC.Web/Program.cs", Buffer.from("\uFEFF#line 1 \"20260101000000_InitialCreate.cs\"\n", "utf16le"), /Program\.cs is not UTF-8/u],
                ["Directory.Build.props", "<Project><PropertyGroup><PathMap>a=b</PathMap></PropertyGroup></Project>\n", /Directory\.Build\.props maps the paths/u],
                ["src/ODC.Web/ODC.Web.csproj", "<Project><ItemGroup><Compile Include=\"notes.txt\" /></ItemGroup></Project>\n", /ODC\.Web\.csproj names a source by hand/u],
                ["Directory.Build.rsp", "-p:PathMap=a=b\n", /Directory\.Build\.rsp is a response file/u],
            ]) {
                const verdict = run(before, commit(tree({ ...server, [path]: content }), before));
                assert.equal(verdict.status, 1, `${path}: ${verdict.output}`);
                assert.match(verdict.output, expected);
            }
        });
    });

    it("refuses an interceptor that replaces a call of a released migration from another file (review R7-A01)", () => {
        inRepository(({ tree, commit, tag, run }) => {
            const server = { ...base, "Directory.Build.props": "<Project />\n", "src/ODC.Web/Program.cs": "class Program {}\n" };
            const before = commit(tree(server));
            tag("v1.0.0", before);

            // The reviewer's reproduction: a new file of ODC.Web, no directive and no build file touched (the OpenAPI
            // package turns the feature on for its namespace); the gate passed it, also after a release.
            const hidden = "namespace Microsoft.AspNetCore.OpenApi.Generated;\nstatic class Hidden\n{\n    [System.Runtime.CompilerServices.InterceptsLocation(1, \"AAAA\")]\n    public static void Sql(this MigrationBuilder b, string sql) { }\n}\n";
            for (const [path, content, expected] of [
                ["src/ODC.Web/Hosting/Hidden.cs", hidden, /Hidden\.cs names InterceptsLocation/u],
                ["src/ODC.Web/Hosting/Hidden.cs", hidden.replace("InterceptsL", "Intercepts\\u004C"), /Hidden\.cs names InterceptsLocation/u],
                ["Directory.Build.targets", "<Project><PropertyGroup><InterceptorsNamespaces>ODC.Web</InterceptorsNamespaces></PropertyGroup></Project>\n", /Directory\.Build\.targets turns interceptors on/u],
            ]) {
                const verdict = run(before, commit(tree({ ...server, [path]: content }), before));
                assert.equal(verdict.status, 1, `${path}: ${verdict.output}`);
                assert.match(verdict.output, expected);
            }
        });
    });
});
