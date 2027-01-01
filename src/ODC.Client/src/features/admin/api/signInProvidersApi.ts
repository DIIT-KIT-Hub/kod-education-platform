import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type {
    CheckSignInDirectoryRequestDto,
    SamlMetadataRequestDto,
    SignInProviderRequestDto,
    UpdateSignInProviderRequestDto,
} from "@/shared/api/schema";
import { adminKeys } from "./adminApi";

/**
 * The providers people sign in through instead of the password, with the address to register at each.
 */
export const signInProvidersQuery = queryOptions({
    queryKey: [...adminKeys.all, "sign-in-providers"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/sign-in-providers", { signal })),
});

/**
 * The providers an account is linked with (under the key of the account, so a change of it reads them anew).
 * @param id The account.
 * @returns The query.
 */
export function userSignInLinksQuery(id: string) {
    return queryOptions({
        queryKey: [...adminKeys.user(id), "sign-in-links"] as const,
        queryFn: ({ signal }) => unwrap(api.GET("/api/v1/users/{id}/sign-in-links", { signal, params: { path: { id } } })),
    });
}

/**
 * Changes of the providers and of the links; the server asks for a fresh second factor before each.
 */
export const signInProvidersApi = {
    create: (body: SignInProviderRequestDto) => unwrap(api.POST("/api/v1/sign-in-providers", { body })),
    update: (id: string, body: UpdateSignInProviderRequestDto) =>
        unwrap(api.PUT("/api/v1/sign-in-providers/{id}", { params: { path: { id } }, body })),
    remove: (id: string) => unwrap(api.DELETE("/api/v1/sign-in-providers/{id}", { params: { path: { id } } })),
    checkDirectory: (body: CheckSignInDirectoryRequestDto) => unwrap(api.POST("/api/v1/sign-in-providers/directory-check", { body })),
    readMetadata: (body: SamlMetadataRequestDto) => unwrap(api.POST("/api/v1/sign-in-providers/saml-metadata", { body })),
    unlink: (id: string, provider: string) =>
        unwrap(api.DELETE("/api/v1/users/{id}/sign-in-links/{provider}", { params: { path: { id, provider } } })),
};
