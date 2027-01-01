import { readdirSync } from "node:fs";
import js from "@eslint/js";
import jsxA11y from "eslint-plugin-jsx-a11y";
import reactHooks from "eslint-plugin-react-hooks";
import globals from "globals";
import tseslint from "typescript-eslint";

/**
 * Unidirectional architecture: shared → features → app. Shared code knows no feature, a feature knows no other
 * feature and nothing of the app. Every folder of src/features is a feature, so a new one is covered at once.
 */
const features = readdirSync(new URL("./src/features", import.meta.url), { withFileTypes: true })
    .filter((entry) => entry.isDirectory())
    .map((entry) => entry.name);

/**
 * Imports across folders use the @/ alias. Every override of no-restricted-imports repeats this pattern: an override
 * replaces the rule's options instead of adding to them.
 */
const aliasAcrossFolders = { group: ["../*"], message: "Use the @/ alias across folders." };

export default tseslint.config(
    {
        ignores: [
            "dist",
            "coverage",
            "test-results",
            "playwright-report",
            "e2e/.state",
            "e2e/.state-*",
            "node_modules",
            "src/locales/**/*.ts",
            "src/shared/api/schema.d.ts",
        ],
    },
    js.configs.recommended,
    tseslint.configs.strict,
    reactHooks.configs.flat.recommended,
    {
        // Accessibility of the markup (labels, roles, keyboard access).
        files: ["src/**/*.tsx"],
        ...jsxA11y.flatConfigs.recommended,
        rules: {
            ...jsxA11y.flatConfigs.recommended.rules,
            // Focus goes where the work is on purpose: the code field of a step, the first field of a dialog.
            "jsx-a11y/no-autofocus": "off",
            // A scrollable log (messages) or region (the pages of a PDF) and the photo frame moved with the arrows take the
            // keyboard's focus.
            "jsx-a11y/no-noninteractive-tabindex": ["error", { roles: ["tabpanel", "log", "img", "region"] }],
        },
    },
    {
        // Rules that need the types: a promise nobody awaits or catches, a promise where a callback returns nothing,
        // an await of a value that is no promise, a cast that changes nothing.
        files: ["src/**/*.{ts,tsx}", "e2e/**/*.ts"],
        languageOptions: { parserOptions: { projectService: true, tsconfigRootDir: import.meta.dirname } },
        rules: {
            "@typescript-eslint/no-floating-promises": "error",
            "@typescript-eslint/no-misused-promises": ["error", { checksVoidReturn: { attributes: false } }],
            "@typescript-eslint/await-thenable": "error",
            "@typescript-eslint/no-unnecessary-type-assertion": "error",
        },
    },
    {
        files: ["scripts/**", "e2e/**", "playwright.config.ts"],
        languageOptions: { globals: globals.node },
    },
    {
        languageOptions: { globals: globals.browser },
        rules: {
            "no-restricted-imports": ["error", { patterns: [aliasAcrossFolders] }],
        },
    },
    {
        files: ["src/shared/**"],
        rules: {
            "no-restricted-imports": [
                "error",
                {
                    patterns: [
                        aliasAcrossFolders,
                        { group: ["@/features/*", "@/app/*"], message: "Shared code must not depend on features or the app." },
                    ],
                },
            ],
        },
    },
    ...features.map((feature) => ({
        files: [`src/features/${feature}/**`],
        rules: {
            "no-restricted-imports": [
                "error",
                {
                    patterns: [
                        aliasAcrossFolders,
                        { group: ["@/app/*"], message: "Features must not depend on the app." },
                        {
                            group: features.filter((other) => other !== feature).map((other) => `@/features/${other}/*`),
                            message: "Features must not depend on each other.",
                        },
                    ],
                },
            ],
        },
    })),
);
