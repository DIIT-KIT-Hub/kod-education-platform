import { fireEvent, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import type { StagedAnnex } from "@/features/documents/lib/annexes";
import { renderPage } from "@/test/render";
import { StagedAnnexes } from "./StagedAnnexes";

/**
 * Keeps the annexes as the form of a document does.
 * @returns The card.
 */
function Host() {
    const [annexes, setAnnexes] = useState<readonly StagedAnnex[]>([]);
    return <StagedAnnexes annexes={annexes} accept=".pdf,.docx" disabled={false} onChange={setAnnexes} />;
}

/**
 * Chooses files for the annexes.
 * @param names The names of the files.
 */
function addFiles(...names: string[]): void {
    const input = document.querySelector('input[type="file"]') as HTMLInputElement;
    fireEvent.change(input, { target: { files: names.map((name) => new File(["x"], name)) } });
}

/**
 * The titles of the annexes in their order.
 * @returns The titles.
 */
function titles(): string[] {
    return screen.queryAllByRole<HTMLInputElement>("textbox", { name: /^Назва додатка/ }).map((field) => field.value);
}

describe("StagedAnnexes", () => {
    it("names every annex by its file, lets it be renamed, moved and taken off", async () => {
        const { user } = renderPage(<Host />);
        addFiles("Кошторис.pdf", "Графік.docx");
        expect(titles()).toEqual(["Кошторис", "Графік"]);

        await user.clear(screen.getByRole("textbox", { name: /Назва додатка 1/ }));
        expect(screen.getByText("Вкажіть назву додатка.")).toBeInTheDocument();
        await user.type(screen.getByRole("textbox", { name: /Назва додатка 1/ }), "Кошторис робіт");
        await user.click(screen.getByRole("button", { name: "Перемістити нижче: Кошторис робіт" }));
        expect(titles()).toEqual(["Графік", "Кошторис робіт"]);

        await user.click(screen.getByRole("button", { name: "Прибрати додаток: Графік" }));
        expect(titles()).toEqual(["Кошторис робіт"]);
    });

    it("takes the files that fit and says why the others do not", async () => {
        renderPage(<Host />);
        addFiles("Кошторис.pdf", "setup.exe");

        expect(titles()).toEqual(["Кошторис"]);
        expect(await screen.findByText(/Цей тип файлу не підтримується/)).toBeInTheDocument();
    });

    it("takes no more than twenty", async () => {
        renderPage(<Host />);
        addFiles(...Array.from({ length: 21 }, (_, index) => `${index + 1}.pdf`));

        expect(titles()).toHaveLength(20);
        expect(await screen.findByText(/не більше 20 додатків/)).toBeInTheDocument();
        expect(document.querySelector('input[type="file"]')).toBeNull();
    });
});
