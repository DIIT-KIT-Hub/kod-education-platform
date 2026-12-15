import { describe, expect, it } from "vitest";
import { canSignInWith, isEmailAddress, isFullEmailAddress } from "@/shared/lib/emailAddress";

describe("e-mail addresses (review R1-Z04: the client takes what the server takes)", () => {
    it.each([
        "ivan@example.com",
        " Ivan.Petrenko+tag@Sub.Example.UA ",
        "o'brien@example.com",
        "ivan@пошта.укр",
        "Ivan@ПОШТА.УКР",
        "ivan@xn--80a1acn3a.xn--j1amh",
    ])("takes %s", (address) => {
        expect(isEmailAddress(address)).toBe(true);
        expect(isFullEmailAddress(address)).toBe(true);
        expect(canSignInWith(address)).toBe(true);
    });

    it.each([
        "",
        "ivan",
        "ivan@",
        "@example.com",
        "Ivan <ivan@example.com>",
        "ivan@example.com, olena@example.com",
        "ivan@exa_mple.com",
        "ivan@-example.com",
        "ivan@example..com",
        "ivan@example.com/path",
        "ivan@example.com:25",
        "ivan@xn--zz.com",
        "a b@example.com",
    ])("refuses %s", (address) => {
        expect(isEmailAddress(address)).toBe(false);
        expect(isFullEmailAddress(address)).toBe(false);
        expect(canSignInWith(address)).toBe(false);
    });

    it("refuses a mailbox outside Latin for a new address, yet lets its old owner sign in", () => {
        expect(isEmailAddress("іван@example.com")).toBe(false);
        expect(isFullEmailAddress("іван@example.com")).toBe(false);
        expect(canSignInWith("іван@example.com")).toBe(true);
    });

    it("asks for a dot in the domain only where an address is entered for a person", () => {
        expect(isEmailAddress("admin@localhost")).toBe(true);
        expect(canSignInWith("admin@localhost")).toBe(true);
        expect(isFullEmailAddress("ivan@gmail")).toBe(false);
    });

    it("counts the ASCII form of the domain against the limit", () => {
        expect(isEmailAddress(`${"a".repeat(236)}@${"ї".repeat(15)}.укр`)).toBe(false);
        expect(isEmailAddress(`${"a".repeat(236)}@example.com`)).toBe(true);
    });
});
