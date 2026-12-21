import { queryOptions } from "@tanstack/react-query";
import { api } from "./client";
import { unwrap } from "./problem";

/**
 * The key figures of the home page with what each of the person's organizations adds to them, the documents awaiting the
 * signature and the latest news of the cabinet. The home page shows them; the registry of documents, which holds one organization, says
 * what waits in the others.
 */
export const dashboardQuery = queryOptions({
    queryKey: ["dashboard"],
    queryFn: ({ signal }) => unwrap(api.GET("/api/v1/dashboard", { signal })),
});
