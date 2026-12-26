import { readdirSync, readFileSync } from "node:fs";
import { basename, join, relative } from "node:path";
import { describe, expect, it } from "vitest";

/**
 * The source folder.
 */
const root = join(process.cwd(), "src");

/**
 * Lists the CSS modules.
 * @param folder The folder.
 * @returns The file paths.
 */
function styles(folder: string): string[] {
    return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
        const path = join(folder, entry.name);
        if (entry.isDirectory()) {
            return styles(path);
        }

        return entry.name.endsWith(".module.css") ? [path] : [];
    });
}

/**
 * Lists the TypeScript sources (tests and generated files left out).
 * @param folder The folder.
 * @returns The file paths.
 */
function sources(folder: string): string[] {
    return readdirSync(folder, { withFileTypes: true }).flatMap((entry) => {
        const path = join(folder, entry.name);
        if (entry.isDirectory()) {
            return entry.name === "locales" || entry.name === "test" ? [] : sources(path);
        }

        return /\.tsx?$/.test(entry.name) && !entry.name.includes(".test.") && !entry.name.endsWith(".d.ts") ? [path] : [];
    });
}

describe("client architecture", () => {
    it("passes the abort signal of every query to its request, so a page left early cancels it", () => {
        const offenders = sources(root).flatMap((file) => {
            const text = readFileSync(file, "utf8");
            return [...text.matchAll(/queryFn:\s*(async\s*)?\(\s*\)/g)].map(() => relative(root, file));
        });

        expect(offenders).toEqual([]);
    });

    it("uses the API client only through the shared module (no hand-written fetch to the API)", () => {
        const offenders = sources(root)
            .filter((file) => !file.includes(join("shared", "api")))
            .filter((file) => /\bfetch\(\s*["'`]\/api\//.test(readFileSync(file, "utf8")))
            .map((file) => relative(root, file));

        expect(offenders).toEqual([]);
    });

    it("never composes a class from another stylesheet: the bundler would copy that file into every stylesheet that does", () => {
        // A copy that arrives with a later page stands after a component's own rules and overrides them from then on:
        // the button of the calendar left its field that way. The element carries both classes instead
        // (scripts/check-styles.mjs checks the build for copies).
        const offenders = styles(root)
            .filter((file) => /^\s*composes\s*:[^;]*\bfrom\b/m.test(readFileSync(file, "utf8").replace(/\/\*[\s\S]*?\*\//g, "")))
            .map((file) => relative(root, file));

        expect(offenders).toEqual([]);
    });

    it("draws nothing over a text field: an icon or a button of a field stands in its row (InputShell)", () => {
        // Something laid over an input by position: absolute covers the text and leaves the field as soon as another
        // rule wins; the shell of shared/ui/TextInput.module.css is the one place that frames a field with extras.
        const offenders = sources(root)
            .filter((file) => file.endsWith(".tsx") && !file.includes(join("shared", "ui", "InputShell")))
            .filter((file) => /<InputShell\b/.test(readFileSync(file, "utf8")) && !/bareInput/.test(readFileSync(file, "utf8")))
            .map((file) => relative(root, file));

        expect(offenders).toEqual([]);
    });

    it("keeps a feature's files in folders of one kind", () => {
        const offenders = subfolders(join(root, "features")).flatMap((feature) => [
            ...files(feature).map((file) => `loose file ${relative(root, join(feature, file))}`),
            ...subfolders(feature)
                .filter((folder) => !featureKinds.has(basename(folder)))
                .map((folder) => `unknown folder ${relative(root, folder)}`),
        ]);

        expect(offenders).toEqual([]);
    });

    it("keeps code either in files or in folders, never both in one folder", () => {
        const offenders = [root, ...subfolders(root).flatMap(allFolders)]
            .filter((folder) => folder !== root && basename(folder) !== "locales")
            .filter((folder) => files(folder).some(isCode) && subfolders(folder).some(holdsCode))
            .map((folder) => relative(root, folder));

        expect(files(root).filter(isCode).sort()).toEqual(["env.d.ts", "main.tsx"]);
        expect(offenders).toEqual([]);
    });
});

/**
 * The folders a feature may hold (bulletproof-react): its API calls, components, pages, hooks, plain logic, test
 * helpers and the manual's content and images.
 */
const featureKinds = new Set(["api", "components", "pages", "hooks", "lib", "testing", "assets", "content", "images"]);

/**
 * Lists the folders of a folder.
 * @param folder The folder.
 * @returns Their paths.
 */
function subfolders(folder: string): string[] {
    return readdirSync(folder, { withFileTypes: true })
        .filter((entry) => entry.isDirectory())
        .map((entry) => join(folder, entry.name));
}

/**
 * Lists a folder and every folder below it.
 * @param folder The folder.
 * @returns Their paths.
 */
function allFolders(folder: string): string[] {
    return [folder, ...subfolders(folder).flatMap(allFolders)];
}

/**
 * Lists the files of a folder.
 * @param folder The folder.
 * @returns Their names.
 */
function files(folder: string): string[] {
    return readdirSync(folder, { withFileTypes: true })
        .filter((entry) => entry.isFile())
        .map((entry) => entry.name);
}

/**
 * Tells whether a file is code (TypeScript or JavaScript).
 * @param name The file name.
 * @returns Whether it is code.
 */
function isCode(name: string): boolean {
    return /\.(ts|tsx|js)$/.test(name);
}

/**
 * Tells whether a folder holds code anywhere below it.
 * @param folder The folder.
 * @returns Whether it does.
 */
function holdsCode(folder: string): boolean {
    return files(folder).some(isCode) || subfolders(folder).some(holdsCode);
}
