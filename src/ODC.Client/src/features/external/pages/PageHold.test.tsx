import { screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { watchIdentity } from "@/shared/session/identity";
import { sessionChannel } from "@/shared/session/sessionWatch";
import { makeAuthContext, makeUser } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { SignFilePage } from "./SignFilePage";
import { SignPage } from "./SignPage";

vi.mock("@/shared/signing/client", async (original) => {
    const { FakeSigningClient } = await import("@/test/signing");
    return { ...(await original<typeof import("@/shared/signing/client")>()), SigningClient: FakeSigningClient };
});

describe("a sign-in in another tab (review R6-E01, R3-F04)", () => {
    it.each([
        ["/sign-file", <SignFilePage key="file" />],
        ["/sign", <SignPage key="code" />],
    ])("leaves the page %s where it is", async (path, page) => {
        mockApi("get", "/api/v1/external-signing/info", {
            siteUrl: "https://odc.example",
            senderDomain: null,
            externalSigning: true,
            publicSigning: true,
        });
        mockApi("get", "/api/v1/external-signing/session", { requestToken: "first-token", visit: null });
        const { queryClient } = renderPage(page, { user: null, path, url: path });
        await screen.findAllByRole("heading");
        const person = makeUser();
        const asked = mockApi("get", "/api/v1/auth/context", makeAuthContext(person));
        const leave = vi.fn();
        const stop = watchIdentity(queryClient, leave);
        const tab = new BroadcastChannel(sessionChannel);
        try {
            tab.postMessage({ userId: person.id });
            await new Promise((resolve) => setTimeout(resolve, 600));
            expect(asked).toHaveLength(0);
            expect(leave).not.toHaveBeenCalled();
        } finally {
            stop();
            tab.close();
        }
    });
});
