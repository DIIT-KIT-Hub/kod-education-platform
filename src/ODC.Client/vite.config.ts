import { lingui } from "@lingui/vite-plugin";
import babel from "@rolldown/plugin-babel";
import react, { reactCompilerPreset } from "@vitejs/plugin-react";
import { readdirSync, readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { defineConfig, type Plugin } from "vitest/config";

/**
 * The SHA-256 of the scripts of the IIT signing library, from the manifest of ODC.Web that the server checks the same
 * files against (`Native/iit/manifest.json`, group `browser`). The signing worker runs a script only when its bytes
 * have this hash (`shared/signing/libraryIntegrity.ts`).
 * @returns The hashes by file name.
 */
function eusignLibraryHashes(): Record<string, string> {
    const manifest = JSON.parse(readFileSync(new URL("../ODC.Web/Native/iit/manifest.json", import.meta.url), "utf8")) as {
        browser: Record<string, string>;
    };
    return Object.fromEntries(Object.entries(manifest.browser).filter(([file]) => /^[^/]+\.js$/.test(file)));
}

/**
 * Puts what the PDF viewer loads at run time (`shared/pdf/pdfDocument.ts`) into `assets/pdf/<version of pdf.js>/`, under
 * the names pdf.js asks for: its worker, the character maps, the standard fonts and the decoders of scanned images
 * (JBIG2, JPEG 2000), with their licences. The version in the address changes with the files, so they are cached like the
 * hashed bundles, and the folder has a Content-Security-Policy of its own (SecurityHeadersMiddleware.PdfPath). The script
 * sandbox of pdf.js (`pdf.sandbox`, `quickjs-eval`) is left out on purpose: the scripts of a PDF never run.
 * @returns The plugin.
 */
function pdfViewerFiles(): Plugin {
    const source = new URL("./node_modules/pdfjs-dist/", import.meta.url);
    const list = (folder: string) => readdirSync(new URL(folder, source)).map((name) => folder + name);
    return {
        name: "odc:pdf-viewer-files",
        apply: "build",
        generateBundle() {
            const { version } = JSON.parse(readFileSync(new URL("package.json", source), "utf8")) as { version: string };
            const files = [
                "LICENSE",
                ...list("cmaps/"),
                ...list("standard_fonts/"),
                ...list("wasm/").filter((path) => /\/(?:jbig2\.wasm|openjpeg\.wasm|LICENSE_(?:PDFJS_)?(?:JBIG2|OPENJPEG))$/.test(path)),
            ];
            const emit = (path: string, name: string) =>
                this.emitFile({ type: "asset", fileName: `assets/pdf/${version}/${name}`, source: readFileSync(new URL(path, source)) });
            files.forEach((path) => emit(path, path));
            emit("build/pdf.worker.min.mjs", "pdf.worker.min.js");
        },
    };
}

/**
 * The application is served by ODC.Web from the same origin as the API, in development too (`pnpm dev` rebuilds into
 * `dist`, which ODC.Web serves at the root of the site).
 */
export default defineConfig(({ mode }) => ({
    base: "/",
    define: {
        __EUSIGN_LIBRARY__: JSON.stringify(eusignLibraryHashes()),
    },
    worker: {
        // Workers get a Content-Security-Policy of their own from ODC.Web (SecurityHeadersMiddleware.WorkersPath):
        // scripts only from blob: URLs of what they checked.
        rolldownOptions: {
            output: {
                entryFileNames: "assets/workers/[name]-[hash].js",
                chunkFileNames: "assets/workers/[name]-[hash].js",
            },
        },
    },
    resolve: {
        alias: { "@": fileURLToPath(new URL("./src", import.meta.url)) },
    },
    plugins: [
        // Compiles the .po catalogs on import and transforms the Lingui macros natively; a production build fails on a
        // message without an English translation. Before the React Compiler: the compiler renames a variable whose
        // name another scope of the component uses (number_1) and hoists static elements, and a macro that ran after
        // it made messages with other placeholders and so other identifiers than the catalog has — the page showed
        // the identifier. What the macro leaves (a call of the hook's function, a Trans element) is plain React.
        lingui({ macroTransform: true, failOnMissing: mode === "production", failOnCompileError: true }),
        // The React Compiler before every other transform of the components.
        babel({ presets: [reactCompilerPreset()] }),
        react(),
        pdfViewerFiles(),
    ],
    css: {
        modules: {
            localsConvention: "camelCaseOnly",
            generateScopedName: mode === "production" ? "[hash:base64:6]" : "[name]__[local]__[hash:base64:4]",
        },
    },
    build: {
        outDir: "dist",
        emptyOutDir: true,
        sourcemap: mode !== "production",
        // One rebuild in development must not leave stale hashed files behind.
        assetsDir: "assets",
        // The Content-Security-Policy allows fonts and scripts only from the site itself: never inline assets as data: URLs.
        assetsInlineLimit: 0,
    },
    test: {
        environment: "happy-dom",
        environmentOptions: { happyDOM: { url: "https://localhost/" } },
        include: ["src/**/*.test.{ts,tsx}", "scripts/**/*.test.mjs"],
        setupFiles: ["src/test/setup.ts"],
        // Long flows (activation, the manual's search) take several seconds when the whole suite runs in parallel.
        testTimeout: 20_000,
        // As long as Testing Library waits (src/test/setup.ts): a busy machine takes more than the default second.
        expect: { poll: { timeout: 5000 } },
        coverage: {
            provider: "v8",
            include: ["src/**/*.{ts,tsx}"],
            exclude: ["src/**/*.test.{ts,tsx}", "src/test/**", "src/**/*.d.ts", "src/locales/**", "src/main.tsx"],
            reporter: ["text-summary", "json-summary", "html"],
            // The minimums: pnpm test:coverage and the CI fail below them and print what the suite reaches (v8 counts
            // statements apart from lines). Raise them when the coverage grows; some leave well under 1 %.
            thresholds: { lines: 97, statements: 89, functions: 95, branches: 84 },
        },
    },
}));
