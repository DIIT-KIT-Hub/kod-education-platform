import { queryOptions } from "@tanstack/react-query";
import { api } from "./client";
import { unwrap } from "./problem";

/**
 * What the cabinet tells anybody of itself: its address, the domain its letters come from and whether people without an
 * account may be invited to sign or may sign files of their own. The page about the letters and the dialog of the invitation read it.
 */
export const signingPageInfoQuery = queryOptions({
    queryKey: ["signing-page-info"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/external-signing/info", { signal })),
    staleTime: 5 * 60_000,
    meta: { loadErrors: "quiet" },
});
