import type { QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { Locale } from "@/shared/i18n/i18n";
import { identityOf, reloadAuthContext } from "./session";

/**
 * Changes the interface language and applies it at once, without loading the page again: a signed-in person's is kept in
 * the profile, a visitor's only in this browser (the cookie is the server's to set: scripts cannot reach it).
 * @param queryClient The query client.
 * @param language The language.
 * @returns Settles once the page shows it.
 */
export async function changeLanguage(queryClient: QueryClient, language: Locale): Promise<void> {
    const body = { language };
    await unwrap(identityOf(queryClient) ? api.PUT("/api/v1/auth/language", { body }) : api.POST("/api/v1/auth/language", { body }));
    await reloadAuthContext(queryClient);
    // Some data comes translated by the server (permission titles, role and unit type names): load it again.
    await queryClient.invalidateQueries({ predicate: (query) => query.queryKey[0] !== "auth" });
}
