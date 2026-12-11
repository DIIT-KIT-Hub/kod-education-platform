/// <reference types="vite/client" />

/**
 * Lingui catalogs: the Vite plugin compiles a .po file into its messages when it is imported.
 */
/**
 * The SHA-256 (hexadecimal) of every script of the IIT signing library by file name: defined by `vite.config.ts` from
 * the manifest of ODC.Web (`Native/iit/manifest.json`).
 */
declare const __EUSIGN_LIBRARY__: Readonly<Record<string, string>>;

/** The integrity (`sha256-…`) of the IIT EndUser library for keys on secure carriers, from the same manifest (vite.config.ts). */
declare const __EUSIGN_WRAPPER_INTEGRITY__: string;

declare module "*.po" {
    import type { Messages } from "@lingui/core";

    export const messages: Messages;
}
