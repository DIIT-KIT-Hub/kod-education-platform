import { readdirSync, readFileSync } from "node:fs";
import { basename, join, relative } from "node:path";
import { describe, expect, it } from "vitest";

/**
 * The source folder.
 */
const root = join(process.cwd(), "src");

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
