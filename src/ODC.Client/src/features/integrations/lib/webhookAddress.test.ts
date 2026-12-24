import { describe, expect, it } from "vitest";
import { isWebhookAddress } from "./webhookAddress";

describe("isWebhookAddress", () => {
    it.each(["https://hooks.example.com/odc", "https://hooks.example.com:8443/", "https://hooks.example.com/?key=1"])(
        "takes %s",
        (address) => {
            expect(isWebhookAddress(address)).toBe(true);
        },
    );

    it.each([
        "",
        "hooks.example.com",
        "http://hooks.example.com/",
        "https://localhost/",
        "https://10.0.0.1/",
        "https://2130706433/",
        "https://[::1]/",
        "https://user:secret@hooks.example.com/",
        "https://hooks.example.com/#part",
        `https://hooks.example.com/${"a".repeat(500)}`,
    ])("refuses %s", (address) => {
        expect(isWebhookAddress(address)).toBe(false);
    });
});
