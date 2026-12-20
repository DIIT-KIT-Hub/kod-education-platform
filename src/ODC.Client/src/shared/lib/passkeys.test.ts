import { afterEach, describe, expect, it } from "vitest";
import { forgetPasskeys, mockPasskeys } from "@/test/passkeys";
import { createPasskey, passkeyRefusal, supportsPasskeys, usePasskey as askForPasskey } from "./passkeys";

afterEach(forgetPasskeys);

describe("passkeys", () => {
    it("are offered only by a browser that knows them", () => {
        expect(supportsPasskeys()).toBe(false);
        mockPasskeys();
        expect(supportsPasskeys()).toBe(true);
    });

    it("turns the server's options of a new passkey into bytes and the answer into base64url", async () => {
        const { create } = mockPasskeys();
        const answer = await createPasskey(
            JSON.stringify({
                rp: { id: "localhost", name: "КОД" },
                user: { id: "AQI", name: "a@b.ua", displayName: "А Б" },
                challenge: "-_8",
                pubKeyCredParams: [{ type: "public-key", alg: -7 }],
                excludeCredentials: [{ type: "public-key", id: "Aw", transports: ["internal"] }],
            }),
        );

        const asked = create.mock.calls[0]?.[0].publicKey;
        expect([...(asked?.challenge as Uint8Array)]).toEqual([251, 255]);
        expect([...(asked?.user.id as Uint8Array)]).toEqual([1, 2]);
        expect([...(asked?.excludeCredentials?.[0]?.id as Uint8Array)]).toEqual([3]);
        expect(asked?.rp.id).toBe("localhost");
        expect(JSON.parse(answer)).toEqual({
            id: "-_8",
            rawId: "-_8",
            type: "public-key",
            authenticatorAttachment: "platform",
            clientExtensionResults: {},
            response: { clientDataJSON: "AQ", attestationObject: "AgM", transports: ["internal"] },
        });
    });

    it("answers a sign-in with the account the passkey names", async () => {
        const { get } = mockPasskeys();
        const answer = await askForPasskey(JSON.stringify({ challenge: "AQ", rpId: "localhost", userVerification: "required" }));

        expect(get.mock.calls[0]?.[0].publicKey?.userVerification).toBe("required");
        expect(JSON.parse(answer)).toMatchObject({ response: { authenticatorData: "BA", signature: "BQ", userHandle: "Bg" } });
    });

    it("tells a person's refusal from a failure", () => {
        expect(passkeyRefusal(new DOMException("", "NotAllowedError"))).toBe("cancelled");
        expect(passkeyRefusal(new DOMException("", "InvalidStateError"))).toBe("exists");
        expect(passkeyRefusal(new DOMException("", "SecurityError"))).toBeNull();
        expect(passkeyRefusal(new Error("x"))).toBeNull();
    });
});
