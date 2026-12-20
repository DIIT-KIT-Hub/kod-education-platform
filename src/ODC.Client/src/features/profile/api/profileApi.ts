import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { InterfaceColorsDto, ProfileUpdateRequestDto } from "@/shared/api/schema";
import { profileKeys } from "@/shared/session/profile";

/**
 * The passkeys of the signed-in person.
 */
export const passkeysQuery = queryOptions({
    queryKey: [...profileKeys.all, "passkeys"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/profile/passkeys", { signal })),
});

/**
 * Changes of the profile.
 */
export const profileApi = {
    update: (body: ProfileUpdateRequestDto) => unwrap(api.PATCH("/api/v1/profile", { body })),
    language: (language: string) => unwrap(api.PUT("/api/v1/auth/language", { body: { language } })),
    colors: (body: InterfaceColorsDto) => unwrap(api.PUT("/api/v1/profile/colors", { body })),
    recoveryCodes: (code: string) => unwrap(api.POST("/api/v1/profile/recovery-codes", { body: { code } })),
    passkeyOptions: (code: string) => unwrap(api.POST("/api/v1/profile/passkeys/options", { body: { code } })),
    addPasskey: (credential: string, name: string) => unwrap(api.POST("/api/v1/profile/passkeys", { body: { credential, name } })),
    removePasskey: (id: string) => unwrap(api.DELETE("/api/v1/profile/passkeys/{id}", { params: { path: { id } } })),
    signOutEverywhere: () => unwrap(api.POST("/api/v1/profile/sign-out-everywhere")),
    taxNumber: (taxNumber: string | null) => unwrap(api.PUT("/api/v1/profile/tax-number", { body: { taxNumber } })),
    sendEmailCode: (previousToken: string | null) => unwrap(api.POST("/api/v1/profile/email/code", { body: { previousToken } })),
    confirmEmail: (token: string, code: string) => unwrap(api.POST("/api/v1/profile/email/confirmation", { body: { token, code } })),
};
