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

    it.each(["ivan@1234", "ivan@0x7f", "ivan@１２３４"])("sees no dot in the domain of %s (review R6-A05)", (address) => {
        // The URL parser reads such a domain as an IPv4 address and writes it with dots (0.0.4.210).
        expect(isEmailAddress(address)).toBe(true);
        expect(isFullEmailAddress(address)).toBe(false);
    });

    it.each(["ivan@example.123", "ivan@1.2.3.4", "ivan@999.1.1.1", "ivan@example.0x1f", "ivan@123.com"])(
        "takes %s as the server does (review R6-A05)",
        (address) => {
            // EmailAddressTests.A_domain_of_digits_is_kept_as_it_is_typed holds the server to the same answers.
            expect(isEmailAddress(address)).toBe(true);
            expect(isFullEmailAddress(address)).toBe(true);
        },
    );

    it("refuses a domain that ends in a dot", () => {
        expect(isEmailAddress("ivan@example.com.")).toBe(false);
        expect(isEmailAddress("ivan@1234.")).toBe(false);
    });

    it("counts the ASCII form of the domain against the limit", () => {
        expect(isEmailAddress(`${"a".repeat(236)}@${"ї".repeat(15)}.укр`)).toBe(false);
        expect(isEmailAddress(`${"a".repeat(236)}@example.com`)).toBe(true);
    });
});
