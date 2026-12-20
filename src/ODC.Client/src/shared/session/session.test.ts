import { describe, expect, it } from "vitest";
import { lastPage, rememberPage } from "@/shared/lib/lastPage";
import { makeAuthContext, makeUser } from "@/test/factories";
import { createTestQueryClient } from "@/test/render";
import { mockApi } from "@/test/server";
import { authContextQuery, forgetSignedOut, reloadAuthContext } from "./session";

describe("authContextQuery", () => {
    it("shows the colours of whoever signed in and takes them away with the sign-in", async () => {
        const queryClient = createTestQueryClient();
        const dark = { accent: "#6cb2ff", background: "#08111d", surface: "#101d2e", text: "#e8f1fb" };
        const light = { accent: "#0b5cad", background: "#eaf2fb", surface: "#ffffff", text: "#0b1f33" };
        const accent = () => document.documentElement.style.getPropertyValue("--ds-color-primary");

        mockApi("get", "/api/v1/auth/context", makeAuthContext(makeUser({ colors: { light, dark } })));
        await reloadAuthContext(queryClient);
        expect(accent()).toBe("#0b5cad");

        mockApi("get", "/api/v1/auth/context", makeAuthContext(null));
        await reloadAuthContext(queryClient);
        expect(accent()).toBe("");
        expect(window.localStorage.getItem("odc-colors")).toBeNull();
    });
});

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
