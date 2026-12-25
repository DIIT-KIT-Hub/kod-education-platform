// Fails when a built script asks for a message the catalog does not have.
//
// The Lingui macro must run before the React Compiler (vite.config.ts). The other way round the compiler renames a
// variable whose name another scope of the same component uses (number -> number_1) and hoists static elements; the
// macro then makes a message with another placeholder and so another identifier, the catalog knows nothing of it, and
// the page shows the identifier ("ZXZBAV") instead of the text. Nothing else notices: the extractor reads the sources,
// where the name is unchanged. Run after `vite build` (pnpm build does).
import { createHash } from "node:crypto";
import { readdirSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const root = join(dirname(fileURLToPath(import.meta.url)), "..");

/**
 * Decodes the quoted lines of a PO field.
 * @param {string[]} lines The lines, each ending with a quoted string.
 * @returns {string} The text.
 */
function unquote(lines) {
    return lines.map((line) => JSON.parse(line.slice(line.indexOf('"')))).join("");
}

/**
 * The identifier Lingui gives a message.
 * @param {string} message The source text.
 * @param {string} context Its context, or an empty string.
 * @returns {string} Six characters.
 */
function idOf(message, context) {
    return createHash("sha256")
        .update(message + "\u001f" + context)
        .digest("base64url")
        .slice(0, 6);
}

/**
 * Reads the identifiers of a catalog.
 * @param {string} file The PO file.
 * @returns {Set<string>} The identifiers.
 */
function readCatalog(file) {
    const known = new Set();
    for (const block of readFileSync(file, "utf8").split(/\r?\n\r?\n/)) {
        const lines = block.split(/\r?\n/).filter((line) => !line.startsWith("#"));
        const field = (name) => {
            const start = lines.findIndex((line) => line.startsWith(name + " "));
            if (start < 0) {
                return null;
            }

            let end = start + 1;
            while (end < lines.length && lines[end].startsWith('"')) {
                end += 1;
            }

            return unquote(lines.slice(start, end));
        };
        const message = field("msgid");
        if (message) {
            known.add(idOf(message, field("msgctxt") ?? ""));
        }
    }

    return known;
}

const known = readCatalog(join(root, "src/locales/uk/messages.po"));
const assets = join(root, "dist/assets");
const asked = /\bid:\s*[`"']([A-Za-z0-9+/_-]{6})[`"']\s*(?:,\s*values:\s*\{([^}]*)\})?/g;
const problems = [];
for (const name of readdirSync(assets).filter((file) => file.endsWith(".js"))) {
    const text = readFileSync(join(assets, name), "utf8");
    for (const match of text.matchAll(asked)) {
        const renamed = /(?:^|,)\s*[A-Za-z$]\w*_\d+\s*:/.test(match[2] ?? "");
        if (renamed || (match[2] !== undefined && !known.has(match[1]))) {
            problems.push(`${name}: ${match[0]}`);
        }
    }
}

if (problems.length > 0) {
    console.error("Messages the catalog does not have (does the Lingui macro still run before the React Compiler in");
    console.error("vite.config.ts? See src/ODC.Client/CLAUDE.md):");
    for (const problem of [...new Set(problems)]) {
        console.error("  " + problem);
    }

    process.exit(1);
}

console.log("Every message of the build is in the catalog.");
