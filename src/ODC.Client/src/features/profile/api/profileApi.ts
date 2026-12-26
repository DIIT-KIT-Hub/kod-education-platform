import { queryOptions, type QueryClient } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { ApiError, unwrap } from "@/shared/api/problem";
import type {
    ChannelSettingsDto,
    InterfaceColorsDto,
    NotificationSettingsDto,
    NotificationSettingsRequestDto,
    ProfileUpdateRequestDto,
} from "@/shared/api/schema";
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

/**
 * What a channel beside the e-mails tells of at once: a flag for every category.
 */
export type ChannelChoice = Omit<ChannelSettingsDto, "available" | "connected">;

/**
 * What the person chooses about the e-mails: the settings without what the server says about the address, without the
 * revision and without the other channels.
 */
export type EmailChoice = Omit<NotificationSettingsDto, "emailConfirmed" | "emailAvailable" | "push" | "telegram" | "revision">;

/**
 * What one save changes: the whole choice about the e-mails, and a channel when it is that channel's.
 */
export interface NotificationChoice extends EmailChoice {
    /** What the browsers tell of. */
    readonly push?: ChannelChoice;
    /** What Telegram tells of. */
    readonly telegram?: ChannelChoice;
}

/**
 * How often a choice is offered to settings that keep changing elsewhere.
 */
const settingsAttempts = 3;

/**
 * Saves a choice of the notification settings on the revision it was made on. When the settings changed meanwhile (another
 * tab or device, a link of an e-mail), they are read again and the choice is asked for anew: it either still stands on them
 * and is saved, or it does not and the person decides.
 * @param queryClient The query client, whose settings are the current ones afterwards.
 * @param shown The settings on the page.
 * @param choose Gives what to save on top of the given settings, or null when the person must look at them first.
 * @returns Whether the choice is saved.
 */
export async function saveNotificationSettings(
    queryClient: QueryClient,
    shown: NotificationSettingsDto,
    choose: (current: NotificationSettingsDto) => NotificationChoice | null,
): Promise<boolean> {
    const { queryKey } = notificationSettingsQuery;
    for (let attempt = 1; ; attempt++) {
        const current = queryClient.getQueryData(queryKey) ?? shown;
        const choice = choose(current);
        if (!choice) {
            return false;
        }

        try {
            await profileApi.notifications({ ...choice, revision: current.revision });
        } catch (failure) {
            if (!(failure instanceof ApiError) || failure.code !== "concurrency" || attempt === settingsAttempts) {
                throw failure;
            }

            await queryClient.refetchQueries({ queryKey, exact: true }, { throwOnError: true });
            continue;
        }

        // A read under way would bring the former settings back.
        await queryClient.cancelQueries({ queryKey, exact: true });
        queryClient.setQueryData(queryKey, {
            ...current,
            ...choice,
            push: { ...current.push, ...choice.push },
            telegram: { ...current.telegram, ...choice.telegram },
        });
        // The next choice needs the new revision. If this read fails, that choice is refused once and the settings are read then.
        await queryClient.refetchQueries({ queryKey, exact: true });
        return true;
    }
}
