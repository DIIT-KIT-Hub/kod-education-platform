import { screen, waitFor } from "@testing-library/react";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { FakeSigningClient, FakeTokenClient, makeKeyOwner, resetSigning, signing, signingCommands } from "@/test/signing";
import type { KeyOwner } from "./client";
import { KeyPanel, type KeyKind } from "./KeyPanel";
import { TokenKeyFields } from "./TokenKeyFields";

/**
 * Renders the fields with the fake web library.
 * @returns The rendered page and the callback.
 */
function renderFields() {
    const onRead = vi.fn<(owner: KeyOwner) => void>();
    const page = renderPage(<TokenKeyFields token={new FakeTokenClient() as never} onRead={onRead} />, { user: null });
    return { ...page, onRead };
}

beforeEach(() => {
    resetSigning();
});

describe("TokenKeyFields", () => {
    it("reads the key on the chosen carrier with its PIN and clears the field", async () => {
        const { user, onRead } = renderFields();

        // The carriers are listed first and the first one is chosen right after.
        await waitFor(() => expect(screen.getByRole("combobox", { name: "Носій ключа" })).toHaveTextContent("е.ключ ІІТ Алмаз-1К — 0001"));
        const pin = screen.getByLabelText("PIN-код носія");
        await user.type(pin, "1234{Enter}");

        await waitFor(() => expect(onRead).toHaveBeenCalledWith(makeKeyOwner()));
        expect(signing.calls).toContainEqual({ command: "token.readKey", device: "2:0", pin: "1234" });
        expect(pin).toHaveValue("");
        expect(screen.getByText("PIN-код передається лише веб-бібліотеці ІІТ на Вашому комп'ютері, не на сервер.")).toBeInTheDocument();
    });

    it("asks for the PIN and for a carrier, and lists the carriers again", async () => {
        signing.tokenDevices = [];
        const { user } = renderFields();

        expect(await screen.findByText("Носіїв не знайдено: під'єднайте носій і оновіть перелік.")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
        expect(await screen.findByText("Оберіть носій ключа.")).toBeInTheDocument();

        signing.tokenDevices = [{ id: "1:0", type: "SecureToken-337", device: "77" }];
        await user.click(screen.getByRole("button", { name: "Оновити перелік" }));
        expect(await screen.findByRole("combobox", { name: "Носій ключа" })).toHaveTextContent("SecureToken-337 — 77");
        expect(signingCommands().filter((command) => command === "token.devices")).toHaveLength(2);

        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
        expect(await screen.findByText("Введіть PIN-код носія.")).toBeInTheDocument();
        expect(signingCommands()).not.toContain("token.readKey");
    });

    it("shows the library's message when the key cannot be read", async () => {
        signing.tokenReadFailure = new Error("Неправильний PIN-код або на носії немає ключа.");
        const { user, onRead } = renderFields();

        await screen.findByRole("combobox", { name: "Носій ключа" });
        await user.type(screen.getByLabelText("PIN-код носія"), "0000");
        await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));

        expect(await screen.findByText("Неправильний PIN-код або на носії немає ключа.")).toBeInTheDocument();
        expect(onRead).not.toHaveBeenCalled();
    });

    it("offers the update of an older web library", async () => {
        signing.tokenMissing = "update";
        renderFields();

        expect(await screen.findByText(/Веб-бібліотека ІІТ на комп'ютері застаріла/)).toBeInTheDocument();
        expect(screen.getByRole("link", { name: "Оновлення веб-бібліотеки ІІТ для Windows" })).toHaveAttribute(
            "href",
            "https://iit.com.ua/download/productfiles/EUSignWebUpdate.exe",
        );
        expect(screen.getByRole("link", { name: "Розширення «ІІТ Користувач ЦСК» для Firefox" })).toHaveAttribute("target", "_blank");
        expect(screen.getByText("Докладно — у посібнику, розділ «Підписання захищеним носієм».")).toBeInTheDocument();
    });

    it("offers nothing to install in a browser without the extension", async () => {
        signing.tokenMissing = "browser";
        renderFields();

        expect(await screen.findByText(/Цей браузер не підтримує захищені носії ключів/)).toBeInTheDocument();
        expect(screen.queryByRole("link")).not.toBeInTheDocument();
    });
});

/**
 * Hosts the panel with the kind kept in state, as the wizard keeps it.
 * @param props The props.
 * @param props.onKindChange Told of every change.
 * @returns The panel.
 */
function PanelHost({ onKindChange }: { readonly onKindChange: (kind: KeyKind) => void }) {
    const [kind, setKind] = useState<KeyKind>("file");
    const [clients] = useState(() => ({ client: new FakeSigningClient(), token: new FakeTokenClient() }));
    return (
        <KeyPanel
            client={clients.client as never}
            token={clients.token as never}
            kind={kind}
            onKindChange={(value) => {
                onKindChange(value);
                setKind(value);
            }}
            onRead={vi.fn()}
        />
    );
}

describe("KeyPanel with keys on secure carriers", () => {
    it("switches between a file key and a secure carrier", async () => {
        const onKindChange = vi.fn<(kind: KeyKind) => void>();
        const { user } = renderPage(<PanelHost onKindChange={onKindChange} />, { user: null });

        expect(screen.getByLabelText("Пароль захисту ключа")).toBeInTheDocument();
        await user.click(screen.getByRole("radio", { name: /Захищений носій/ }));

        expect(onKindChange).toHaveBeenCalledWith("token");
        expect(await screen.findByRole("combobox", { name: "Носій ключа" })).toBeInTheDocument();
        expect(screen.queryByLabelText("Пароль захисту ключа")).not.toBeInTheDocument();

        await user.click(screen.getByRole("radio", { name: /Файловий ключ/ }));
        expect(onKindChange).toHaveBeenLastCalledWith("file");
        expect(await screen.findByLabelText("Пароль захисту ключа")).toBeInTheDocument();
    });
});
