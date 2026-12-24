import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";
import { profileKeys } from "@/shared/session/profile";

/**
 * Whether the cabinet has a bot in Telegram and the person connected it; read anew, since it is connected in Telegram.
 */
export const telegramQuery = queryOptions({
    queryKey: [...profileKeys.all, "telegram"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/notifications/telegram", { signal })),
    staleTime: 0,
});

/**
 * Connects and disconnects Telegram.
 */
export const telegramApi = {
    invite: () => unwrap(api.POST("/api/v1/notifications/telegram/link")),
    disconnect: () => unwrap(api.DELETE("/api/v1/notifications/telegram/link")),
};
