import { queryOptions, useSuspenseQuery, type QueryClient } from "@tanstack/react-query";
import { createContext, use } from "react";
import { api, setAntiforgeryToken } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import { settleStepUp } from "@/shared/api/stepUp";
import type { AuthContextResponseDto, CurrentUserResponseDto } from "@/shared/api/schema";
import { activateLocale, toLocale } from "@/shared/i18n/i18n";
import { forgetColumnWidths } from "@/shared/lib/columnWidths";
import { showColors } from "@/shared/lib/interfaceColors";
import { forgetLastPage } from "@/shared/lib/lastPage";
import { forgetDrafts } from "@/shared/lib/messageDrafts";
import { clearConfirm } from "@/shared/ui/ConfirmHost";

/**
 * The signed-in user as the application sees it.
 */
export type CurrentUser = CurrentUserResponseDto;

/**
 * The start context: language, colours, antiforgery token and the signed-in user (null when signed out). Loaded once by the
 * root route and again after every sign-in, sign-out and language change.
 */
export const authContextQuery = queryOptions({
    queryKey: ["auth", "context"],
    queryFn: async ({ signal }): Promise<AuthContextResponseDto> => {
        const context = await unwrap(api.GET("/api/v1/auth/context", { signal }));
        setAntiforgeryToken(context.antiforgeryToken);
        showColors(context.user?.colors ?? { light: null, dark: null });
        await activateLocale(toLocale(context.language));
        return context;
    },
    staleTime: Infinity,
    // Without the context no page can show: its failure is the route error page, not a toast.
    meta: { loadErrors: "quiet" },
});

/**
 * Loads the start context again: the antiforgery token is bound to the identity, the claims carry the language.
 * @param queryClient The query client.
 * @returns The new context.
 */
export async function reloadAuthContext(queryClient: QueryClient): Promise<AuthContextResponseDto> {
    await queryClient.invalidateQueries({ queryKey: authContextQuery.queryKey, refetchType: "none" });
    return queryClient.fetchQuery(authContextQuery);
}

/**
 * Whose sign-in the page shows.
 * @param queryClient The query client.
 * @returns The account's identifier; null when nobody is signed in, undefined before the start context loaded.
 */
export function identityOf(queryClient: QueryClient): string | null | undefined {
    const context = queryClient.getQueryData(authContextQuery.queryKey);
    return context && (context.user?.id ?? null);
}

/**
 * Forgets what was loaded for the identity whose sign-in ended (or before another one signs in): every query but the
 * auth context and the state of the cabinet's maintenance (nobody's, and every page watches it), the steps of a sign-in
 * too, the remembered last page, the unsent chat messages and the widths given to the columns of the grids, so the next
 * person
 * who signs in in this tab never sees the previous one's data (chats, for one, are cached without going stale). An open
 * question of a dialog is theirs too: it is answered with "no".
 * @param queryClient The query client.
 */
export function forgetSignedOut(queryClient: QueryClient): void {
    const kept = [authContextQuery.queryKey, ["maintenance", "status"]];
    queryClient.removeQueries({ predicate: ({ queryKey }) => !kept.some(([area, part]) => queryKey[0] === area && queryKey[1] === part) });
    forgetLastPage();
    forgetDrafts();
    forgetColumnWidths();
    settleStepUp(false);
    clearConfirm();
}

/**
 * The start context (the root route loads it before anything renders).
 * @returns The context.
 */
export function useAuthContext(): AuthContextResponseDto {
    return useSuspenseQuery(authContextQuery).data;
}

/**
 * The organization the page works in (null before signing in or without one).
 * @returns The organization.
 */
export function useOrganization(): AuthContextResponseDto["organization"] {
    return useAuthContext().organization;
}

/**
 * Names organizations by code for the labels of lists gathered from several (the abbreviation when there is one).
 * @returns The function that names an organization (its code when it is not among the user's).
 */
export function useOrganizationNames(): (code: string | null | undefined) => string {
    const { organizations } = useAuthContext();
    return (code) => {
        const found = organizations.find((o) => o.code.toLowerCase() === (code ?? "").toLowerCase());
        return found ? (found.shortName ?? found.name) : (code ?? "");
    };
}

/**
 * The user the guard outlet (`SignedInOutlet`) last rendered its pages for. When a sign-in ends, the auth context loses
 * the user before the outlet unmounts the pages; a page that renders on its own in between (a query of its own settled)
 * still gets this user instead of throwing, and goes away with the outlet's next render.
 */
export const SignedInUserContext = createContext<CurrentUser | null>(null);

/**
 * The signed-in user; only for routes behind the sign-in guard.
 * @returns The user.
 */
export function useCurrentUser(): CurrentUser {
    const signedIn = use(SignedInUserContext);
    const user = useAuthContext().user ?? signedIn;
    if (!user) {
        throw new Error("The route needs a signed-in user.");
    }

    return user;
}

/**
 * Whether the user holds a permission.
 * @param user The user.
 * @param permission The permission code (e.g. `documents.view`).
 * @returns True when granted.
 */
export function hasPermission(user: CurrentUser, permission: string): boolean {
    return user.permissions.includes(permission);
}

/**
 * The work somebody may have in the organization without a permission that tells of it (the codes of the server's
 * `IPersonalDuties`).
 */
export const Duties = {
    /** Citizens' appeals the person carries out, their own or an absent colleague's. */
    appeals: "appeals",
    /** Deal rooms the person is in. The server tells no such duty: the shell works it out from the rooms themselves. */
    deals: "deals",
} as const;

/**
 * Whether the person has a kind of work in the organization, whatever their permissions.
 * @param context The start context, or the part of it that names the duties.
 * @param duty The code of the duty ({@link Duties}).
 * @returns True when they have it.
 */
export function hasDuty(context: Pick<AuthContextResponseDto, "duties">, duty: string): boolean {
    return context.duties.includes(duty);
}

/**
 * Reads the start context again because the person's work may have changed, so that the menu follows without a reload of
 * the page. It answers nobody's press: when it fails, the menu stays as it is until the next load.
 * @param queryClient The query client.
 * @returns Settles once the context is fresh, or could not be read.
 */
export async function refreshDuties(queryClient: QueryClient): Promise<void> {
    await reloadAuthContext(queryClient).catch(() => undefined);
}

/**
 * Permission codes used by the interface (the server catalog is ODC.SharedKernel.Access.Permissions).
 */
export const Permissions = {
    documentsView: "documents.view",
    documentsCreate: "documents.create",
    documentsRoutes: "documents.routes",
    documentsManage: "documents.manage",
    documentsTypes: "documents.types",
    documentsAcquaint: "documents.acquaint",
    documentsImport: "documents.import",
    documentsResolve: "documents.resolve",
    documentsControl: "documents.control",
    documentsJournals: "documents.journals",
    documentsRegister: "documents.register",
    documentsCaseFiles: "documents.casefiles",
    documentsDestroy: "documents.destroy",
    documentsSeal: "documents.seal",
    counterpartiesManage: "counterparties.manage",
    appealsView: "appeals.view",
    appealsManage: "appeals.manage",
    dealsManage: "deals.manage",
    signingUse: "signing.use",
    newsManage: "news.manage",
    structureView: "structure.view",
    structureManage: "structure.manage",
    usersView: "users.view",
    rolesManage: "roles.manage",
    auditView: "audit.view",
    usersManage: "users.manage",
    usersSecurity: "users.security",
    usersImport: "users.import",
    usersExport: "users.export",
    administrationAll: "administration.all",
    chatsUse: "chats.use",
    ticketsManage: "tickets.manage",
    integrationsUse: "integrations.use",
    integrationsManage: "integrations.manage",
} as const;
