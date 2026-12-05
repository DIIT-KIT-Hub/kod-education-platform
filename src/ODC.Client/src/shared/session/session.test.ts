import { describe, expect, it } from "vitest";
import { lastPage, rememberPage } from "@/shared/lib/lastPage";
import { makeAuthContext, makeUser } from "@/test/factories";
import { createTestQueryClient } from "@/test/render";
import { authContextQuery, forgetSignedOut } from "./session";

describe("forgetSignedOut", () => {
    it("keeps only the auth context and forgets the last page", () => {
        const queryClient = createTestQueryClient();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(makeUser()));
        queryClient.setQueryData(["chats", "thread", "c1"], { messages: [], hasOlder: false });
        queryClient.setQueryData(["auth", "login", "pending"], { email: "a@b.c" });
        rememberPage({ path: "/documents/1", state: null });

        forgetSignedOut(queryClient);

        expect(
            queryClient
                .getQueryCache()
                .getAll()
                .map((query) => query.queryKey),
        ).toEqual([authContextQuery.queryKey]);
        expect(lastPage().path).toBe("/");
    });
});
