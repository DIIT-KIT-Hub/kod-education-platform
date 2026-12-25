import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { toFormData } from "@/shared/api/formData";
import { unwrap } from "@/shared/api/problem";
import type { SigningSources } from "@/shared/signing/client";
import type { SignatureUpload } from "@/shared/signing/documentSignature";

/**
 * The visit of a person without an account. It has an identity, a cookie and an antiforgery token of its own, beside
 * whoever may be signed in to the cabinet in the same browser, and it belongs to no organization's address: every call goes
 * to the plain one.
 */
const plain = { baseUrl: window.location.origin };

/** The antiforgery token of the visit, from the newest answer of {@link externalSessionQuery}. */
let visitToken = "";

/**
 * What a changing call of the visit carries.
 * @returns The options.
 */
const changing = () => ({ ...plain, headers: { "X-CSRF-TOKEN": visitToken } });

/** Where the file of the document is. */
export const externalFileUrl = "/api/v1/external-signing/document/file";

/** Where the newest signed version is. */
export const externalSignedFileUrl = "/api/v1/external-signing/document/signed-file";

/** What the signing library is given during a visit. */
export const externalSources: SigningSources = {
    proxy: "/api/v1/external-signing/eusign/proxy",
    providers: "/api/v1/external-signing/eusign/providers",
    certificates: "/api/v1/external-signing/eusign/certificates",
    antiforgery: () => visitToken,
};

/**
 * The visit under way, if there is one. A code changes the identity, so it is read again after one is entered.
 */
export const externalSessionQuery = queryOptions({
    queryKey: ["external-signing", "session"],
    queryFn: async ({ signal }) => {
        const session = await unwrap(api.GET("/api/v1/external-signing/session", { ...plain, signal }));
        visitToken = session.requestToken;
        return session;
    },
    staleTime: 0,
    refetchOnWindowFocus: false,
    meta: { loadErrors: "quiet" },
});

/**
 * Reads the visit again after a step changed it. When it cannot be read, what was known is forgotten: its token may belong
 * to the former identity, so the page offers to read it once more instead of a step that every answer would refuse.
 * @param queryClient The query client.
 * @returns Settles once the visit was read or forgotten.
 */
export async function readVisitAgain(queryClient: QueryClient): Promise<void> {
    const { queryKey } = externalSessionQuery;
    try {
        await queryClient.refetchQueries({ queryKey }, { throwOnError: true });
    } catch {
        await queryClient.resetQueries({ queryKey });
    }
}

/**
 * The document of the visit, once the person proved who they are.
 */
export const externalDocumentQuery = queryOptions({
    queryKey: ["external-signing", "document"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/external-signing/document", { ...plain, signal })),
    staleTime: 0,
    refetchOnWindowFocus: false,
    meta: { loadErrors: "quiet" },
});

/**
 * The changes a visit makes.
 */
export const externalSigningApi = {
    /**
     * Opens a visit by the code of an invitation.
     * @param code The code as it was typed.
     * @returns Settles once the visit began.
     */
    enter: (code: string) => unwrap(api.POST("/api/v1/external-signing/code", { ...changing(), body: { code } })),
    /**
     * Ends the visit in this browser.
     * @returns Settles once it is ended.
     */
    leave: () => unwrap(api.DELETE("/api/v1/external-signing/session", changing())),
    /**
     * Asks for the statement the person's key signs to prove who they are.
     * @returns The statement.
     */
    challenge: () => unwrap(api.POST("/api/v1/external-signing/challenge", changing())),
    /**
     * Sends the signed statement.
     * @param challenge The token of the statement.
     * @param signature The signature in base64.
     * @returns Settles once the key is recognized.
     */
    identify: (challenge: string, signature: string) =>
        unwrap(api.POST("/api/v1/external-signing/identification", { ...changing(), body: { challenge, signature } })),
    /**
     * Takes the turn to sign, or renews it.
     * @returns The signing session.
     */
    takeTurn: () => unwrap(api.POST("/api/v1/external-signing/document/signing-session", changing())),
    /**
     * Lets the turn go. The request outlives the page.
     * @returns Settles once it is free.
     */
    giveUpTurn: () => unwrap(api.DELETE("/api/v1/external-signing/document/signing-session", { ...changing(), keepalive: true })),
    /**
     * Stores the signature.
     * @param body The signature with its parameters.
     * @returns Settles once it is stored.
     */
    sign: (body: SignatureUpload) =>
        unwrap(api.POST("/api/v1/external-signing/document/signatures", { ...changing(), body, bodySerializer: toFormData })),
    /**
     * Refuses to sign.
     * @param reason Why.
     * @returns Settles once the author is told.
     */
    refuse: (reason: string) => unwrap(api.POST("/api/v1/external-signing/document/refusal", { ...changing(), body: { reason } })),
};
