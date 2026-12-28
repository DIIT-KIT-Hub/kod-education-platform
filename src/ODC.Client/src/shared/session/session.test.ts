import { describe, expect, it, vi } from "vitest";
import { api } from "@/shared/api/client";
import { stepUpAsked, subscribeStepUp } from "@/shared/api/stepUp";
import { lastPage, rememberPage } from "@/shared/lib/lastPage";
import { makeAuthContext, makeUser } from "@/test/factories";
import { createTestQueryClient } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { authContextQuery, Duties, forgetSignedOut, hasDuty, refreshDuties, reloadAuthContext } from "./session";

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

describe("duties", () => {
    it("are told apart from the permissions", () => {
        const context = { ...makeAuthContext(makeUser({ permissions: [] })), duties: ["appeals"] };

        expect(hasDuty(context, Duties.appeals)).toBe(true);
        expect(hasDuty(makeAuthContext(), Duties.appeals)).toBe(false);
    });

    it("are read again, and stay as they were when the server does not answer", async () => {
        const queryClient = createTestQueryClient();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext());

        mockApi("get", "/api/v1/auth/context", { ...makeAuthContext(), duties: ["appeals"] });
        await refreshDuties(queryClient);
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.duties).toEqual(["appeals"]);

        mockApi("get", "/api/v1/auth/context", 500);
        await refreshDuties(queryClient);
        expect(queryClient.getQueryData(authContextQuery.queryKey)?.duties).toEqual(["appeals"]);
    });
});

describe("forgetSignedOut", () => {
    it("keeps only the auth context and forgets the last page", () => {
        const queryClient = createTestQueryClient();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(makeUser()));
        queryClient.setQueryData(["chats", "thread", "c1"], { messages: [], hasOlder: false });
        queryClient.setQueryData(["auth", "login", "pending"], { email: "a@b.c" });
        queryClient.setQueryData(["maintenance", "windows"], []);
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

    it("answers an open question for the second factor with a refusal, so the next person finds none (review R6-C06)", async () => {
        const queryClient = createTestQueryClient();
        queryClient.setQueryData(authContextQuery.queryKey, makeAuthContext(makeUser()));
        // A question opens only while something on the page can show it.
        const unsubscribe = subscribeStepUp(() => undefined);
        const changes = mockApi("put", "/api/v1/users/{id}/status", () => problem(403, "step_up_required", "Підтвердьте, що це Ви."));
        const refused = api.PUT("/api/v1/users/{id}/status", { params: { path: { id: "u-1" } }, body: { isActive: false } });
        await vi.waitFor(() => expect(stepUpAsked()).toBe(true));

        forgetSignedOut(queryClient);
        unsubscribe();

        expect(stepUpAsked()).toBe(false);
        // The refused change keeps its refusal: nobody confirmed it, so it is not sent again.
        expect((await refused).response.status).toBe(403);
        expect(changes).toHaveLength(1);
    });
});
