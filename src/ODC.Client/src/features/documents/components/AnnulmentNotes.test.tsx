import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { makeCompletedDocument } from "@/features/documents/testing/acquaintance";
import { makeAnnulment, makeFinishedRoute, makeParty } from "@/features/documents/testing/annulment";
import { AnnulmentNotes } from "./AnnulmentNotes";

/** The route of a signed document. */
const stages = makeFinishedRoute(makeParty());

describe("AnnulmentNotes", () => {
    it("says nothing of a document no annulment concerns", () => {
        renderPage(<AnnulmentNotes document={makeCompletedDocument({ stages })} />);

        expect(screen.queryByText(/анул/i)).not.toBeInTheDocument();
    });

    it("tells when, why and by which act the document was annulled", () => {
        const annulment = makeAnnulment({ annulledAt: "2026-11-20T10:00:00Z", agreed: 3 });
        renderPage(<AnnulmentNotes document={makeCompletedDocument({ status: "Annulled", stages, annulment })} />);

        const alert = screen.getByRole("alert");
        expect(alert).toHaveTextContent("Документ анульовано за згодою сторін");
        expect(alert).toHaveTextContent("Не чинний з 20.11.2026, 12:00.");
        expect(alert).toHaveTextContent("Причина: Роботи не виконуватимуть");
        expect(screen.getByRole("link", { name: "Акт про анулювання № 2026/0009" })).toHaveAttribute("href", "/documents/act-1");
    });

    it("counts who has agreed while the parties are deciding", () => {
        renderPage(<AnnulmentNotes document={makeCompletedDocument({ stages, annulment: makeAnnulment() })} />);

        expect(screen.getByText("Триває анулювання: підписали 1 з 3")).toBeInTheDocument();
        expect(screen.getByText("Документ залишається чинним, доки згоду не дадуть усі сторони.")).toBeInTheDocument();
        expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    });

    it("speaks of approvals when nobody signed, and links no act the reader cannot open", () => {
        renderPage(
            <AnnulmentNotes
                document={makeCompletedDocument({
                    status: "Approved",
                    stages: makeFinishedRoute(makeParty({ role: "Approve", status: "Approved" })),
                    annulment: makeAnnulment({ actId: null }),
                })}
            />,
        );

        expect(screen.getByText("Триває анулювання: погодили 1 з 3")).toBeInTheDocument();
        expect(screen.getByText("Акт про анулювання № 2026/0009")).toBeInTheDocument();
        expect(screen.queryByRole("link")).not.toBeInTheDocument();
    });

    it.each([
        ["InSigning", false, "Документ втратить чинність, щойно згоду дадуть усі сторони."],
        ["Signed", true, "Усі сторони дали згоду, тому документ більше не чинний."],
        ["Rejected", false, "Акт відхилили або відкликали, тому за ним документ не анульовано."],
    ] as const)("says what an act in the state %s means for its document", (status, isAnnulled, text) => {
        const annuls = { id: "doc-9", registrationNumber: "2026/0004", isAnnulled };
        renderPage(<AnnulmentNotes document={makeCompletedDocument({ status, stages, annuls })} />);

        expect(screen.getByText("Акт анулює документ № 2026/0004")).toBeInTheDocument();
        expect(screen.getByText(text)).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Відкрити документ, якого стосується акт" })).toHaveAttribute("href", "/documents/doc-9");
    });

    it("bears an act whose document was destroyed", () => {
        const annuls = { id: null, registrationNumber: null, isAnnulled: true };
        renderPage(<AnnulmentNotes document={makeCompletedDocument({ stages, annuls })} />);

        expect(screen.getByText("Акт про анулювання документа")).toBeInTheDocument();
        expect(screen.queryByRole("link")).not.toBeInTheDocument();
    });
});
