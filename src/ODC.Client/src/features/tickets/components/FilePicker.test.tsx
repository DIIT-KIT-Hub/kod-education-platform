import { fireEvent, screen } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { FilePicker } from "./FilePicker";

const megabyte = 1024 * 1024;

/**
 * A file of a given name and size (the content stays tiny: only the size is read).
 * @param name The file name.
 * @param size The size in bytes.
 * @returns The file.
 */
function makeFile(name: string, size = 10): File {
    const file = new File(["x"], name, { type: "application/octet-stream" });
    Object.defineProperty(file, "size", { value: size });
    return file;
}

/**
 * A picker that keeps its files and reports every change.
 * @param props The first files, the blocking flag and the change spy.
 * @param props.initial The files chosen before.
 * @param props.disabled Whether the choice is blocked.
 * @param props.onChange Called with every new choice.
 * @returns The picker.
 */
function Harness({
    initial = [],
    disabled,
    onChange,
}: {
    readonly initial?: readonly File[];
    readonly disabled?: boolean;
    readonly onChange: (files: readonly File[]) => void;
}) {
    const [files, setFiles] = useState<readonly File[]>(initial);
    return (
        <FilePicker
            files={files}
            disabled={disabled}
            onChange={(next) => {
                setFiles(next);
                onChange(next);
            }}
        />
    );
}

/**
 * The file input of the picker.
 * @returns The input.
 */
function input(): HTMLInputElement {
    return screen.getByLabelText("Додати файли");
}

describe("FilePicker", () => {
    it("tells what may be attached while there are no files", () => {
        renderPage(<Harness onChange={vi.fn()} />);

        expect(screen.getByText("Знімки екрана, документи, архіви — до 10 файлів, кожен до 25 МБ.")).toBeInTheDocument();
        expect(input()).toHaveAttribute("accept", expect.stringContaining(".pdf"));
    });

    it("adds the chosen files as chips with their sizes and removes one on request", async () => {
        const onChange = vi.fn();
        const page = renderPage(<Harness onChange={onChange} />);

        fireEvent.change(input(), { target: { files: [makeFile("report.pdf", 1536), makeFile("scan.png", 2 * megabyte)] } });

        expect(await screen.findByText("report.pdf")).toBeInTheDocument();
        expect(screen.getByText("1,5 КБ")).toBeInTheDocument();
        expect(screen.getByText("2 МБ")).toBeInTheDocument();
        expect(screen.queryByText(/Знімки екрана/)).not.toBeInTheDocument();

        await page.user.click(screen.getByRole("button", { name: "Прибрати файл report.pdf" }));

        expect(screen.queryByText("report.pdf")).not.toBeInTheDocument();
        expect(screen.getByText("scan.png")).toBeInTheDocument();
        expect(onChange).toHaveBeenLastCalledWith([expect.objectContaining({ name: "scan.png" })]);
    });

    it("refuses a file of a type that is not allowed and keeps the others", async () => {
        const onChange = vi.fn();
        renderPage(<Harness onChange={onChange} />);

        fireEvent.change(input(), { target: { files: [makeFile("virus.exe"), makeFile("notes.txt")] } });

        expect(await screen.findByText("Файли такого типу не підтримуються: «virus.exe».")).toBeInTheDocument();
        expect(onChange).toHaveBeenCalledWith([expect.objectContaining({ name: "notes.txt" })]);
    });

    it("refuses a file larger than the limit", async () => {
        const onChange = vi.fn();
        renderPage(<Harness onChange={onChange} />);

        fireEvent.change(input(), { target: { files: [makeFile("big.pdf", 26 * megabyte)] } });

        expect(await screen.findByText("Файл «big.pdf» більший за 25 МБ.")).toBeInTheDocument();
        expect(onChange).toHaveBeenCalledWith([]);
    });

    it("refuses more files than the limit and changes nothing", async () => {
        const onChange = vi.fn();
        renderPage(<Harness initial={[makeFile("one.txt"), makeFile("two.txt")]} onChange={onChange} />);

        fireEvent.change(input(), { target: { files: Array.from({ length: 9 }, (_, index) => makeFile(`file-${index}.txt`)) } });

        expect(await screen.findByText("Можна додати не більше 10 файлів.")).toBeInTheDocument();
        expect(onChange).not.toHaveBeenCalled();
    });

    it("refuses files that are too large together", async () => {
        const onChange = vi.fn();
        renderPage(<Harness onChange={onChange} />);

        fireEvent.change(input(), {
            target: { files: [makeFile("a.zip", 20 * megabyte), makeFile("b.zip", 20 * megabyte), makeFile("c.zip", 20 * megabyte)] },
        });

        expect(await screen.findByText("Файли разом не можуть бути більшими за 50 МБ.")).toBeInTheDocument();
        expect(onChange).not.toHaveBeenCalled();
    });

    it("takes files dropped on it", async () => {
        const onChange = vi.fn();
        const { container } = renderPage(<Harness onChange={onChange} />);
        const zone = container.querySelector("input")?.parentElement as HTMLElement;

        fireEvent.dragOver(zone);
        fireEvent.drop(zone, { dataTransfer: { files: [makeFile("dropped.pdf")] } });

        expect(await screen.findByText("dropped.pdf")).toBeInTheDocument();
    });

    it("blocks the choice, the removal and a drop while sending", () => {
        const onChange = vi.fn();
        const { container } = renderPage(<Harness initial={[makeFile("kept.pdf")]} disabled onChange={onChange} />);
        const zone = container.querySelector("input")?.parentElement as HTMLElement;

        expect(input()).toBeDisabled();
        expect(screen.getByRole("button", { name: "Прибрати файл kept.pdf" })).toBeDisabled();
        fireEvent.drop(zone, { dataTransfer: { files: [makeFile("late.pdf")] } });

        expect(onChange).not.toHaveBeenCalled();
        expect(screen.queryByText("late.pdf")).not.toBeInTheDocument();
    });

    it("warns about files that keep the place they were taken at", () => {
        const { unmount } = renderPage(<Harness initial={[makeFile("photo.jpg")]} onChange={vi.fn()} />);
        expect(screen.queryByText(/місце зйомки/)).not.toBeInTheDocument();
        unmount();

        renderPage(<Harness initial={[makeFile("photo.jpg"), makeFile("IMG_1.heic")]} onChange={vi.fn()} />);
        expect(screen.getByText(/місце зйомки/)).toBeInTheDocument();
    });
});
