// What the server's sources and build files may not hold, so that the compiled assembly names the files it was really
// built from (review R7-Z01). MigrationAssemblyTests reads the portable PDB of ODC.Web and asks that every method of a
// released migration come from that migration's two files. The PDB says what the compiler was told, and the compiler
// can be told otherwise: `#line 1 "<id>.cs"` in front of a third part of the partial class — hidden in the model
// snapshot's file, say — attributes its methods to the migration's own file, and the test, the text checks and the
// gate all passed. Everything that may change the document a method is recorded under is refused here, whatever a
// record says:
//
// - every preprocessor directive of a C# source under src/ but the few that cannot (`#line` and `#pragma checksum` are
//   not among them, nor is any directive this list does not know);
// - a source that is not plain UTF-8 (the compiler reads UTF-16 and UTF-32 and guesses the rest, so a directive could be
//   written where this check would not read it), a symbolic link and a submodule (the compiled content is another file's);
// - Razor files under src/ (their generated C# carries `#line`) and response files anywhere (`Directory.Build.rsp`,
//   `MSBuild.rsp` and `CompilerResponseFile` pass arguments such as /pathmap past the project files);
// - in the MSBuild files outside tools/ (no tool is part of the server): a path map, a source named by hand
//   (`<Compile …>` — a file under another name or from another folder), a source generator or a compiler call of their own, a document type (its
//   entities hide elements) and an import of anything but a .props or .targets file, which this check reads too.
//
// The check reads text, not the language: a directive inside a raw string literal or a comment is refused too, which is
// the safe side (write it otherwise). CompiledSourceTests applies the same rules to the working tree. What neither
// sees is what a package brings (a source generator of a NuGet package, an MSBuild SDK of global.json): packages are
// pinned in Directory.Packages.props and packages.lock.json and reviewed there.

/** The folder of the server's sources. */
export const sourcesFolder = "src/";

/** The folder of the tools: programs of their own, no part of the server. */
const toolsFolder = "tools/";

/**
 * The white space C# allows before and after the `#` of a directive: the Unicode space separators, tab, vertical tab,
 * form feed, the byte order mark and Ctrl+Z (both measured with the compiler).
 */
const space = "[\\p{Zs}\\t\\v\\f\\uFEFF\\u001A]";

/** A directive: the first thing on a line (the line ends of C#) that begins with `#`, with what follows it. */
const directive = new RegExp(`(?:^|[\\r\\n\\u0085\\u2028\\u2029])${space}*#${space}*([^\\r\\n\\u0085\\u2028\\u2029]*)`, "gu");

/** The directives that change no document: conditions, regions, nullability and the compiler's own warnings. */
const allowed = new RegExp(`^(?:(?:if|elif|else|endif|define|undef|region|endregion|nullable|error|warning)(?![\\p{L}\\p{N}_])|pragma${space}+warning(?![\\p{L}\\p{N}_]))`, "u");

/** What the build files may not hold (MSBuild compares names without case). */
const buildRules = [
    { pattern: /PathMap/iu, what: "maps the paths of the sources (PathMap)" },
    { pattern: /ResponseFile/iu, what: "passes the compiler a response file" },
    { pattern: /<\s*Compile\b/iu, what: "names a source by hand (<Compile>)" },
    { pattern: /<\s*Analyzer\b|OutputItemType/iu, what: "adds a source generator (<Analyzer>, OutputItemType)" },
    { pattern: /<\s*(?:Csc|CreateItem|UsingTask)\b/iu, what: "calls the compiler or a task of its own" },
    { pattern: /<!\s*(?:DOCTYPE|ENTITY)/iu, what: "declares a document type" },
];

/**
 * The directives of a C# source that could change the document its methods are recorded under: every one the list of the
 * harmless ones does not name.
 * @param {string} text The source.
 * @returns {string[]} The directives, as `#…`.
 */
export function refusedDirectives(text) {
    return [...text.matchAll(directive)].map((m) => m[1].trimEnd()).filter((d) => !allowed.test(d)).map((d) => `#${d}`);
}

/**
 * What is wrong with a build file.
 * @param {string} text The file.
 * @returns {string[]} A description of each problem.
 */
export function buildFileProblems(text) {
    const problems = buildRules.filter((r) => r.pattern.test(text)).map((r) => r.what);
    for (const [element] of text.matchAll(/<\s*Import\b[^>]*/giu)) {
        const project = /\bProject\s*=\s*(?:"([^"]*)"|'([^']*)')/iu.exec(element);
        if (!/^[^*?]+\.(?:props|targets)$/iu.test(project?.[1] ?? project?.[2] ?? "")) {
            problems.push("imports a file that is no .props or .targets");
        }
    }

    return problems;
}

/**
 * Whether the content of a file decides what is wrong with it: a C# source of the server or a build file.
 * @param {string} path The path, relative to the repository's root.
 * @returns {"source" | "build" | null} The kind, or null for any other file.
 */
export function kindOf(path) {
    if (/^src\/.*\.cs$/iu.test(path)) {
        return "source";
    }

    return !path.startsWith(toolsFolder) && /(?:proj|\.props|\.targets|\.user|\.projitems)$/iu.test(path) ? "build" : null;
}

/**
 * What is wrong with the sources and the build files of a revision.
 * @param {Iterable<{ mode: string, path: string }>} files The files of the revision (`git ls-tree -r`).
 * @param {(path: string) => Uint8Array} read Reads a file's content (only of those {@link kindOf} names).
 * @returns {string[]} A description of each problem.
 */
export function sourceProblems(files, read) {
    const problems = [];
    for (const { mode, path } of files) {
        const kind = kindOf(path);
        if ((kind !== null || path.startsWith(sourcesFolder)) && (mode === "120000" || mode === "160000")) {
            problems.push(`${path} is a ${mode === "120000" ? "symbolic link" : "submodule"}: what is compiled would be another file`);
            continue;
        }

        if (/\.rsp$/iu.test(path) && !path.startsWith(toolsFolder)) {
            problems.push(`${path} is a response file: it passes arguments to the build unseen`);
        } else if (/^src\/.*\.(?:cshtml|razor)$/iu.test(path)) {
            problems.push(`${path} is a Razor file: the C# generated from it names other files`);
        }

        if (kind === null) {
            continue;
        }

        let text;
        try {
            text = new TextDecoder("utf-8", { fatal: true }).decode(read(path));
        } catch {
            problems.push(`${path} is not UTF-8`);
            continue;
        }

        if (text.includes("\0")) {
            problems.push(`${path} is not plain UTF-8 text (it holds U+0000)`);
        }

        problems.push(...(kind === "source"
            ? refusedDirectives(text).map((d) => `${path} holds the directive "${d}"`)
            : buildFileProblems(text).map((p) => `${path} ${p}`)));
    }

    return problems;
}
