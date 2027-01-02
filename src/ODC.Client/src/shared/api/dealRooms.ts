import { queryOptions } from "@tanstack/react-query";
import { api } from "./client";
import { unwrap } from "./problem";

/** What every key of the deal rooms begins with: a change of one reads them all again. */
export const dealRoomsKey = ["deal-rooms"] as const;

/**
 * The deal rooms the person is in, in every organization they take part in. The register of deals shows those of the other
 * organizations; the menu asks whether there is any.
 */
export const dealPlacesQuery = queryOptions({
    queryKey: [...dealRoomsKey, "everywhere"] as const,
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/deal-rooms/everywhere", { signal })),
    staleTime: 60_000,
});
