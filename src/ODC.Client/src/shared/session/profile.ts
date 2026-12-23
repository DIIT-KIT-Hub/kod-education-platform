import { queryOptions } from "@tanstack/react-query";
import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/**
 * The keys of the profile queries.
 */
export const profileKeys = {
    all: ["profile"] as const,
};

/**
 * The profile of the signed-in user: positions, modules, permissions, the security state and the taxpayer number every
 * signature must carry (the profile pages show it, the signing window tells its state before anything is signed).
 */
export const profileQuery = queryOptions({
    queryKey: profileKeys.all,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/profile", { signal })),
});

/**
 * The passkeys of the signed-in person (the security page lists them, the confirmation of a sensitive action offers them
 * beside the code).
 */
export const passkeysQuery = queryOptions({
    queryKey: [...profileKeys.all, "passkeys"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/profile/passkeys", { signal })),
});
