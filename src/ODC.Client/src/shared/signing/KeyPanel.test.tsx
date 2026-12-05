import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { FakeSigningClient, makeKeyOwner, resetSigning, signing, signingCommands } from "@/test/signing";
import type { KeyOwner } from "./client";
import { KeyPanel, OwnerCard } from "./KeyPanel";

/**
 * Picks files in a file drop zone found by its title.
 * @param title The zone's title.
 * @param files The files.
 */
function pick(title: string, ...files: File[]): void {
    const input = screen.getByText(title).closest("label")?.querySelector('input[type="file"]');
    if (!(input instanceof HTMLInputElement)) {
        throw new Error(`No file input under "${title}".`);
    }

    fireEvent.change(input, { target: { files } });
}

/**
 * Renders the panel with the fake worker client.
 * @returns The rendered page, the callback and the client.
 */
function renderPanel() {
    const onRead = vi.fn<(owner: KeyOwner) => void>();
    const client = new FakeSigningClient();
    const page = renderPage(<KeyPanel client={client as never} onRead={onRead} />, { user: null });
    return { ...page, onRead, client };
}

beforeEach(() => {
    resetSigning();
});

describe("KeyPanel", () => {
    it("offers the file key only, with the other kinds unavailable", () => {
        renderPanel();

        expect(screen.getByRole("radio", { name: /Файловий ключ/ })).toBeChecked();
        expect(screen.getByRole("radio", { name: /Захищений носій/ })).toBeDisabled();
        expect(screen.getByRole("radio", { name: /Хмарний/ })).toBeDisabled();
    });

    it("lists the providers the library reports after automatic detection", async () => {
        signing.providers = ["Надавач А", "Надавач Б"];
        const { user } = renderPanel();

        const select = screen.getByRole("combobox", { name: "Надавач електронних довірчих послуг" });
        await waitFor(() => expect(signingCommands()).toContain("init"));
        await user.click(select);
        const listbox = document.getElementById(select.getAttribute("aria-controls") ?? "") as HTMLElement;

        await waitFor(() =>
            expect(
                within(listbox)
                    .getAllByRole("option")
                    .map((option) => option.textContent),
            ).toEqual(["Визначити автоматично", "Надавач А", "Надавач Б"]),
        );
    });

    it("keeps only automatic detection when the library does not load", async () => {
        signing.initFailure = new Error("no library");
        renderPanel();

        await waitFor(() => expect(signingCommands()).toContain("init"));
        expect(screen.getByRole("combobox", { name: "Надавач електронних довірчих послуг" })).toHaveTextContent("Визначити автоматично");
    });

    it("asks for the key file and then for the password before calling the worker", async () => {
        const { user, onRead } = renderPanel();

        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
        expect(await screen.findByText("Оберіть файл ключа.")).toBeInTheDocument();

        pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
        expect(await screen.findByText("Введіть пароль.")).toBeInTheDocument();
        expect(signingCommands()).not.toContain("readKey");
        expect(onRead).not.toHaveBeenCalled();
    });

    it("hands the key, the chosen provider and the certificates to the worker and clears the password", async () => {
        signing.providers = ["Надавач А", "Надавач Б"];
        const { user, onRead } = renderPanel();
        await waitFor(() => expect(signingCommands()).toContain("init"));
        const select = screen.getByRole("combobox", { name: "Надавач електронних довірчих послуг" });
        await user.click(select);
        const listbox = document.getElementById(select.getAttribute("aria-controls") ?? "") as HTMLElement;
        await user.click(await within(listbox).findByRole("option", { name: "Надавач Б" }));

        pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
        pick("Файли сертифікатів", new File(["a"], "a.cer"), new File(["b"], "b.crt"));
        expect(screen.getByText("Key-6.dat")).toBeInTheDocument();
        expect(screen.getByText("a.cer, b.crt")).toBeInTheDocument();
        await user.type(screen.getByLabelText("Пароль захисту ключа"), "secret");
        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));

        await waitFor(() => expect(onRead).toHaveBeenCalledWith(makeKeyOwner()));
        expect(signing.calls.find((call) => call.command === "readKey")).toEqual({
            command: "readKey",
            fileName: "Key-6.dat",
            password: "secret",
            provider: 1,
            certificates: 2,
        });
        expect(screen.getByLabelText("Пароль захисту ключа")).toHaveValue("");
    });

    it("reads the key on Enter in the password field and uses automatic detection by default", async () => {
        const { user, onRead } = renderPanel();

        pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
        await user.type(screen.getByLabelText("Пароль захисту ключа"), "secret{Enter}");

        await waitFor(() => expect(onRead).toHaveBeenCalledOnce());
        expect(signing.calls.find((call) => call.command === "readKey")).toMatchObject({ provider: -1, certificates: 0 });
    });

    it("shows the library's message for a wrong password and lets the user try again", async () => {
        signing.readKeyFailure = new Error("Невірний пароль або пошкоджений ключ.");
        const { user, onRead } = renderPanel();

        pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
        await user.type(screen.getByLabelText("Пароль захисту ключа"), "wrong");
        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));

        expect(await screen.findByText("Невірний пароль або пошкоджений ключ.")).toBeInTheDocument();
        expect(onRead).not.toHaveBeenCalled();
        expect(screen.getByLabelText("Пароль захисту ключа")).toHaveValue("");

        signing.readKeyFailure = null;
        await user.type(screen.getByLabelText("Пароль захисту ключа"), "right");
        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
        await waitFor(() => expect(onRead).toHaveBeenCalledOnce());
    });

    it("shows a failure that is not an Error as text", async () => {
        signing.readKeyFailure = "відмова" as never;
        const { user } = renderPanel();

        pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
        await user.type(screen.getByLabelText("Пароль захисту ключа"), "x");
        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));

        expect(await screen.findByText("відмова")).toBeInTheDocument();
    });

    it("releases a key that was read after the panel left", async () => {
        const { user, onRead, unmount, client } = renderPanel();
        let finish: (owner: KeyOwner) => void = () => undefined;
        vi.spyOn(client, "readKey").mockImplementation(() => new Promise<KeyOwner>((resolve) => (finish = resolve)));
        pick("Оберіть файл ключа", new File(["key"], "Key-6.dat"));
        await user.type(screen.getByLabelText("Пароль захисту ключа"), "secret");
        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
        await waitFor(() => expect(client.readKey).toHaveBeenCalled());
        unmount();
        finish(makeKeyOwner());

        await waitFor(() => expect(signingCommands()).toContain("reset"));
        expect(onRead).not.toHaveBeenCalled();
    });
});

describe("OwnerCard", () => {
    it("shows the owner's name and the certificate fields that are present", () => {
        renderPage(<OwnerCard owner={makeKeyOwner()} />, { user: null });

        expect(screen.getByText("Шевченко Тарас Григорович")).toBeInTheDocument();
        expect(screen.getByText("КОД")).toBeInTheDocument();
        expect(screen.getByText("Інженер")).toBeInTheDocument();
        expect(screen.getByText("1234567890")).toBeInTheDocument();
        expect(screen.getByText("Тестовий надавач")).toBeInTheDocument();
        expect(screen.getByText("0A1B2C")).toBeInTheDocument();
        expect(screen.getByText("Дійсний до")).toBeInTheDocument();
        expect(screen.queryByText("ЄДРПОУ")).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Інший ключ" })).not.toBeInTheDocument();
    });

    it("falls back to the common name, skips the validity and adds the extra rows under a custom title", () => {
        const owner: KeyOwner = { ...makeKeyOwner(), fullName: "", commonName: "ТОВ Приклад", edrpou: "12345678", validTo: null };
        renderPage(<OwnerCard owner={owner} extra={[["Час підпису", "01.12.2026"]]} />, { user: null });

        expect(screen.getByText("ТОВ Приклад")).toBeInTheDocument();
        expect(screen.getByText("ЄДРПОУ")).toBeInTheDocument();
        expect(screen.getByText("12345678")).toBeInTheDocument();
        expect(screen.getByText("01.12.2026")).toBeInTheDocument();
        expect(screen.queryByText("Дійсний до")).not.toBeInTheDocument();
    });

    it("shows a given title instead of the name and forgets the key on request", async () => {
        const onForget = vi.fn();
        const { user } = renderPage(<OwnerCard owner={makeKeyOwner()} title="Підписав" onForget={onForget} />, { user: null });

        expect(screen.getByText("Підписав")).toBeInTheDocument();
        expect(screen.queryByText("Шевченко Тарас Григорович")).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Інший ключ" }));
        expect(onForget).toHaveBeenCalledOnce();
    });
});
