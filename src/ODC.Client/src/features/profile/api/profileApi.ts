import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import type { ProfileUpdateRequestDto } from "@/shared/api/schema";

/**
 * Changes of the profile.
 */
export const profileApi = {
    update: (body: ProfileUpdateRequestDto) => unwrap(api.PATCH("/api/v1/profile", { body })),
    language: (language: string) => unwrap(api.PUT("/api/v1/auth/language", { body: { language } })),
    recoveryCodes: (code: string) => unwrap(api.POST("/api/v1/profile/recovery-codes", { body: { code } })),
    signOutEverywhere: () => unwrap(api.POST("/api/v1/profile/sign-out-everywhere")),
    taxNumber: (taxNumber: string | null) => unwrap(api.PUT("/api/v1/profile/tax-number", { body: { taxNumber } })),
    sendEmailCode: (previousToken: string | null) => unwrap(api.POST("/api/v1/profile/email/code", { body: { previousToken } })),
    confirmEmail: (token: string, code: string) => unwrap(api.POST("/api/v1/profile/email/confirmation", { body: { token, code } })),
};
