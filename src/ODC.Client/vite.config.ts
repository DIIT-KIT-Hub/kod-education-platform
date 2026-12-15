import { lingui } from "@lingui/vite-plugin";
import babel from "@rolldown/plugin-babel";
import react, { reactCompilerPreset } from "@vitejs/plugin-react";
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { defineConfig } from "vitest/config";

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
 * The integrity of the IIT EndUser library the page loads to sign with a key on a secure carrier (`web/euscp.enduser.js`
 * of the same manifest group): a `<script integrity>` value, so the browser runs only those bytes
 * (`shared/signing/token.ts`).
 * @returns The integrity value (`sha256-` and the base64 digest).
 */
function eusignWrapperIntegrity(): string {
    const manifest = JSON.parse(readFileSync(new URL("../ODC.Web/Native/iit/manifest.json", import.meta.url), "utf8")) as {
        browser: Record<string, string>;
    };
    const hex = manifest.browser["web/euscp.enduser.js"];
    if (!hex) {
        throw new Error("Native/iit/manifest.json does not pin web/euscp.enduser.js.");
    }

    return `sha256-${Buffer.from(hex, "hex").toString("base64")}`;
}

/**
 * The application is served by ODC.Web from the same origin as the API, in development too (`pnpm dev` rebuilds into
 * `dist`, which ODC.Web serves at the root of the site).
 */
export default defineConfig(({ mode }) => ({
    base: "/",
    define: {
        __EUSIGN_LIBRARY__: JSON.stringify(eusignLibraryHashes()),
        __EUSIGN_WRAPPER_INTEGRITY__: JSON.stringify(eusignWrapperIntegrity()),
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
        // React Compiler first: it must see the original components before other transforms.
        babel({ presets: [reactCompilerPreset()] }),
        react(),
        // Compiles the .po catalogs on import and transforms the Lingui macros natively; a production build fails on a
        // message without an English translation.
        lingui({ macroTransform: true, failOnMissing: mode === "production", failOnCompileError: true }),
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
