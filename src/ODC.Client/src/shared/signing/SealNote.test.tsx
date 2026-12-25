import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import type { KeyOwner } from "./client";
import { SealNote } from "./SealNote";

/** The organization of the document. */
const organization = { name: "Ліцей № 1", code: "00032112" };

/**
 * The owner of a key whose certificate names this organization.
 * @param edrpou The code in the certificate.
 * @returns The owner.
 */
function owner(edrpou: string): KeyOwner {
    return { edrpou } as KeyOwner;
}

describe("SealNote", () => {
    it("names the organization whose seal is needed", async () => {
        renderPage(<SealNote organization={organization} owner={owner("00032112")} />);

        expect(await screen.findByText("Печатка організації «Ліцей № 1»")).toBeInTheDocument();
        expect(screen.queryByText("Ключ належить іншій організації")).not.toBeInTheDocument();
    });

    it("warns of the key of another organization before anything is sent", async () => {
        renderPage(<SealNote organization={organization} owner={owner("14360570")} />);

        expect(await screen.findByText("Ключ належить іншій організації")).toBeInTheDocument();
    });
});
