import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { InterfaceColorsDto, NotificationSettingsRequestDto, ProfileUpdateRequestDto } from "@/shared/api/schema";
import { profileKeys } from "@/shared/session/profile";

/**
 * The person's active sign-ins, always read anew: another device may have signed in or out since.
 */
export const sessionsQuery = queryOptions({
    queryKey: [...profileKeys.all, "sessions"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/profile/sessions", { signal })),
    staleTime: 0,
});

/**
 * How the person wants to be told of notifications outside the cabinet; read anew, since a link of an e-mail or another
 * device may have changed it.
 */
export const notificationSettingsQuery = queryOptions({
    queryKey: [...profileKeys.all, "notification-settings"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/notifications/settings", { signal })),
    staleTime: 0,
});

/**
 * The providers the person signs in through instead of the password.
 */
export const signInLinksQuery = queryOptions({
    queryKey: [...profileKeys.all, "sign-in-links"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/profile/sign-in-links", { signal })),
});

/**
 * Changes of the profile.
 */
export const profileApi = {
    update: (body: ProfileUpdateRequestDto) => unwrap(api.PATCH("/api/v1/profile", { body })),
    language: (language: string) => unwrap(api.PUT("/api/v1/auth/language", { body: { language } })),
    colors: (body: InterfaceColorsDto) => unwrap(api.PUT("/api/v1/profile/colors", { body })),
    notifications: (body: NotificationSettingsRequestDto) => unwrap(api.PUT("/api/v1/notifications/settings", { body })),
    startAuthenticator: (code: string) => unwrap(api.POST("/api/v1/profile/authenticator", { body: { code } })),
    replaceAuthenticator: (token: string, code: string) => unwrap(api.PUT("/api/v1/profile/authenticator", { body: { token, code } })),
    recoveryCodes: (code: string) => unwrap(api.POST("/api/v1/profile/recovery-codes", { body: { code } })),
    passkeyOptions: (code: string) => unwrap(api.POST("/api/v1/profile/passkeys/options", { body: { code } })),
    addPasskey: (credential: string, name: string) => unwrap(api.POST("/api/v1/profile/passkeys", { body: { credential, name } })),
    removePasskey: (id: string) => unwrap(api.DELETE("/api/v1/profile/passkeys/{id}", { params: { path: { id } } })),
    removeSignInLink: (provider: string) =>
        unwrap(api.DELETE("/api/v1/profile/sign-in-links/{provider}", { params: { path: { provider } } })),
    endSession: (id: string) => unwrap(api.DELETE("/api/v1/profile/sessions/{id}", { params: { path: { id } } })),
    signOutEverywhere: () => unwrap(api.POST("/api/v1/profile/sign-out-everywhere")),
    taxNumber: (taxNumber: string | null) => unwrap(api.PUT("/api/v1/profile/tax-number", { body: { taxNumber } })),
    sendEmailCode: (previousToken: string | null) => unwrap(api.POST("/api/v1/profile/email/code", { body: { previousToken } })),
    confirmEmail: (token: string, code: string) => unwrap(api.POST("/api/v1/profile/email/confirmation", { body: { token, code } })),
};
