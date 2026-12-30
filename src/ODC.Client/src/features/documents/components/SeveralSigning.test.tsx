import { act, cleanup, fireEvent, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { sha256 } from "@/shared/signing/formats";
import { SigningError } from "@/shared/signing/client";
import { keyIdleLimit } from "@/shared/signing/keyIdle";
import { makeProfile, makeUserRef, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { file, json, mockApi, problem } from "@/test/server";
import { resetSigning, signing, signingCommands } from "@/test/signing";
import { makeAnnex, makeAwaitingRow } from "@/features/documents/testing/helpers";
import { SeveralSigningDialog } from "./SeveralSigningDialog";

// The worker with the IIT library cannot run in a test: the client is a fake that answers like it (@/test/signing).
vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

/** The signature each document's route asks for. */
const profiles: Record<string, Schemas["SignatureProfileDto"]> = {
    d1: { format: "CAdES", packaging: "Detached", level: "XL-CSK", international: false },
    d2: { format: "PAdES", packaging: "Enveloped", level: "B-LT", international: false },
    d3: { format: "AsicE", packaging: "Enveloped", level: "XL-CSK", international: false },
    d4: { format: "PAdES", packaging: "Enveloped", level: "B-LT", international: true },
};

/**
 * The signature the route of a document asks for.
 * @param id The document.
 * @returns The signature.
 */
function profileOf(id: string): Schemas["SignatureProfileDto"] {
    const profile = profiles[id];
    if (!profile) {
        throw new Error(`The test knows no document ${id}.`);
    }

    return profile;
}

/** The requests of the signing, in order: `POST d1/signing-session`. */
let sent: string[] = [];

/** The documents whose file on the server is not the registered one. */
let changed: string[] = [];

/** The answers of the server to an uploaded signature, by the document; the others are stored. */
let refusals: Record<string, () => Response> = {};

/**
 * The SHA-256 of a text, as the server registers it.
 * @param value The text.
 * @returns The lower-case hex digest.
 */
async function hashOf(value: string): Promise<string> {
    return sha256(new TextEncoder().encode(value).buffer);
}

/**
 * The card of a document.
 * @param id The document.
 * @returns The card.
 */
async function makeCard(id: string): Promise<Schemas["DocumentDetailsDto"]> {
    return {
        id,
        registrationNumber: `2026/${id}`,
        title: `Наказ ${id}`,
        description: null,
        type: { id: "type-order", name: "Наказ" },
        fields: [],
        tags: [],
        counterparties: [],
        signature: profileOf(id),
        status: "InSigning",
        archivedFrom: null,
        author: makeUserRef(),
        unit: { id: "unit-1", name: "Відділ кадрів" },
        file: {
            fileName: `${id}.pdf`,
            contentType: "application/pdf",
            size: 10,
            sha256: await hashOf(`file ${id}`),
            isPdf: true,
            textStatus: "Indexed",
            isTextTruncated: false,
        },
        createdAt: "2026-11-01T09:30:00Z",
        registeredOn: null,
        submittedAt: "2026-11-02T08:00:00Z",
        completedAt: null,
        stages: [],
        skippedStages: [],
        revision: null,
        annulmentParties: [],
        annexRevisions: [],
        signatures: [],
        actions: {
            canEdit: false,
            canSubmit: false,
            canWithdraw: false,
            canSign: true,
            canReject: true,
            canApprove: false,
            canAcknowledge: false,
            canArchive: false,
            canRestore: false,
            canDelete: false,
            canMoveDeadline: false,
            canSeal: false,
            canAnnul: false,
        },
        combinedSignatureId: null,
        annulledSignatures: [],
        refusals: [],
        isContract: false,
        annexCount: 0,
        mainDocument: null,
        actingFor: null,
        annulment: null,
        annuls: null,
        origin: "Created",
    };
}

/**
 * Mocks the server: the cards, the turns, the files and the signatures. The document d2 holds a signature already.
 */
function mockServer(): void {
    mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: true }));
    mockApi("post", "/api/v1/signing/tax-number/challenge", { confirmed: true, challenge: null, data: null, expiresAt: null });
    mockApi("get", "/api/v1/documents/{id}", async (_, { id = "" }) => json(await makeCard(id)));
    mockApi("post", "/api/v1/documents/{id}/signing-session", async (_, { id = "" }) => {
        sent.push(`turn ${id}`);
        return json({
            baseSignatureId: id === "d2" ? "s1" : null,
            baseSha256: id === "d2" ? await hashOf("signed d2") : null,
            profile: profileOf(id),
            signatureCount: id === "d2" ? 1 : 0,
            turnExpiresAt: "2026-12-01T10:10:00Z",
            seal: null,
        });
    });
    mockApi("get", "/api/v1/documents/{id}/file", (_, { id = "" }) => {
        sent.push(`file ${id}`);
        return file(`${id}.pdf`, changed.includes(id) ? "other" : `file ${id}`);
    });
    mockApi("get", "/api/v1/documents/{id}/signatures/{signatureId}/file", (_, { id = "" }) => {
        sent.push(`previous ${id}`);
        return file("signed.pdf", `signed ${id}`);
    });
    mockApi("post", "/api/v1/documents/{id}/signatures", (_, { id = "" }) => {
        sent.push(`signature ${id}`);
        return refusals[id]?.() ?? json({});
    });
    mockApi("delete", "/api/v1/documents/{id}/signing-session", (_, { id = "" }) => {
        sent.push(`release ${id}`);
        return new Response(null, { status: 204 });
    });
}

/**
 * Shows the window for documents.
 * @param ids The documents.
 * @returns The page and what the window told.
 */
function show(...ids: string[]) {
    const onDone = vi.fn();
    const onClose = vi.fn();
    const items = ids.map((id) => makeAwaitingRow(id));
    const page = renderPage(<SeveralSigningDialog open items={items} onDone={onDone} onClose={onClose} />);
    return { ...page, onDone, onClose };
}

/**
 * Looks through the list, says so and reads the key.
 * @param user Clicks and types.
 */
async function readKey(user: ReturnType<typeof renderPage>["user"]): Promise<void> {
    const agree = await screen.findByRole("checkbox", { name: "Перелік переглянуто, підписую ці документи" });
    await waitFor(() => expect(agree).toBeEnabled());
    await user.click(agree);
    await user.click(screen.getByRole("button", { name: "Далі" }));
    const input = screen.getByText("Оберіть файл ключа").closest("label")?.querySelector('input[type="file"]');
    fireEvent.change(input as HTMLInputElement, { target: { files: [new File(["key"], "Key-6.dat")] } });
    await user.type(screen.getByLabelText("Пароль ключа"), "secret");
    await user.click(screen.getByRole("button", { name: "Зчитати ключ" }));
    await screen.findByText("Шевченко Тарас Григорович");
}

/**
 * The row of a document in the results.
 * @param id The document.
 * @returns Queries inside the row.
 */
function row(id: string) {
    return within(screen.getByText(`Наказ ${id}`).closest("li") as HTMLElement);
}

describe("SeveralSigning", () => {
    beforeEach(() => {
        resetSigning();
        sent = [];
        changed = [];
        refusals = {};
        mockServer();
    });

    afterEach(() => {
        vi.useRealTimers();
        cleanup();
    });

    it("shows every document with its format and asks for the person's word before the key", async () => {
        const { user } = show("d1", "d2");

        expect(await screen.findByText(/d1\.pdf · CAdES/)).toBeInTheDocument();
        expect(await screen.findByText(/d2\.pdf · PAdES/)).toBeInTheDocument();
        const link = screen.getByRole("link", { name: /Наказ d1/ });
        expect(link).toHaveAttribute("href", "/documents/d1");
        expect(link).toHaveAttribute("target", "_blank");
        expect(screen.getByRole("button", { name: "Далі" })).toBeDisabled();

        await user.click(screen.getByRole("button", { name: "Прибрати Наказ d2" }));
        expect(screen.queryByText("Наказ d2")).not.toBeInTheDocument();
        await user.click(screen.getByRole("checkbox", { name: "Перелік переглянуто, підписую ці документи" }));
        expect(screen.getByRole("button", { name: "Далі" })).toBeEnabled();
        expect(sent).toEqual([]);
    });

    it("signs a document with its annexes, none of which leaves the list alone", async () => {
        mockApi("get", "/api/v1/documents/{id}/annexes", [makeAnnex("d2"), makeAnnex("d3", { canSign: false })]);
        const onDone = vi.fn();
        const { user } = renderPage(
            <SeveralSigningDialog fixed open items={[makeAwaitingRow("d1", { annexCount: 2 })]} onDone={onDone} onClose={vi.fn()} />,
        );

        expect(await screen.findByText(/d2\.pdf · PAdES/)).toBeInTheDocument();
        expect(screen.getByRole("heading", { name: "Підписання документа з додатками" })).toBeInTheDocument();
        // The person has signed d3 already.
        expect(screen.queryByText("Наказ d3")).not.toBeInTheDocument();
        expect(screen.queryByRole("button", { name: /^Прибрати/ })).not.toBeInTheDocument();

        await readKey(user);
        await user.click(screen.getByRole("button", { name: "Підписати" }));
        expect(await screen.findByRole("heading", { name: "Підписано: 2 з 2" })).toBeInTheDocument();
        await waitFor(() => expect(onDone).toHaveBeenCalledWith(["d1", "d2"]));
        expect(sent.filter((request) => request.startsWith("signature"))).toEqual(["signature d1", "signature d2"]);
    });

    it("takes a document off the register's list together with its annexes", async () => {
        mockApi("get", "/api/v1/documents/{id}/annexes", [makeAnnex("d2")]);
        const items = [makeAwaitingRow("d1", { annexCount: 1 }), makeAwaitingRow("d3")];
        const { user } = renderPage(<SeveralSigningDialog open items={items} onDone={vi.fn()} onClose={vi.fn()} />);

        expect(await screen.findByText(/d2\.pdf · PAdES/)).toBeInTheDocument();
        expect(screen.queryByRole("button", { name: "Прибрати Наказ d2" })).not.toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Прибрати Наказ d1" }));
        expect(screen.queryByText("Наказ d1")).not.toBeInTheDocument();
        expect(screen.queryByText("Наказ d2")).not.toBeInTheDocument();
        expect(screen.getByText("Наказ d3")).toBeInTheDocument();
    });

    it("signs each document whole before the next one, with one reading of the key, and releases it at the end", async () => {
        const { user, onDone } = show("d1", "d2", "d3");
        await readKey(user);
        await user.click(screen.getByRole("button", { name: "Підписати" }));

        expect(await screen.findByRole("heading", { name: "Підписано: 3 з 3" })).toBeInTheDocument();
        await waitFor(() => expect(onDone).toHaveBeenCalledWith(["d1", "d2", "d3"]));
        expect(sent).toEqual([
            "turn d1",
            "file d1",
            "signature d1",
            "turn d2",
            "file d2",
            "previous d2",
            "signature d2",
            "turn d3",
            "file d3",
            "signature d3",
        ]);
        const signatures = signing.calls.filter((call) => call.command === "sign");
        expect(signatures.map((call) => [call.format, call.level, call.files[0]?.text, call.previous])).toEqual([
            ["CAdES", "XL-CSK", "file d1", null],
            ["PAdES", "B-LT", "file d2", { text: "signed d2", signatures: 1 }],
            ["AsicE", "XL-CSK", "file d3", null],
        ]);
        expect(signingCommands().filter((command) => command === "readKey")).toHaveLength(1);
        expect(signingCommands().at(-1)).toBe("reset");
        expect(screen.queryByRole("button", { name: "Підписати решту" })).not.toBeInTheDocument();
    });

    it("goes on after a refused document, gives its turn back and tries it again only when asked, with the key still held", async () => {
        changed = ["d1"];
        refusals = { d2: () => problem(409, "signing_turn", "Документ зараз підписує інша людина.") };
        const { user, onDone } = show("d1", "d2", "d3");
        await readKey(user);
        const before = signingCommands().filter((command) => command === "reset").length;
        await user.click(screen.getByRole("button", { name: "Підписати" }));

        const again = await screen.findByRole("button", { name: "Підписати решту" });
        expect(row("d1").getByText(/Контрольна сума файлу не збігається із зареєстрованою/)).toBeInTheDocument();
        expect(row("d2").getByText("Документ зараз підписує інша людина.")).toBeInTheDocument();
        expect(row("d3").getByText("Підписано")).toBeInTheDocument();
        expect(onDone).toHaveBeenLastCalledWith(["d3"]);
        await waitFor(() => expect(sent).toEqual(expect.arrayContaining(["release d1", "release d2"])));
        expect(sent).not.toContain("signature d1");
        expect(sent.filter((request) => request === "signature d2")).toHaveLength(1);
        expect(signingCommands().filter((command) => command === "reset")).toHaveLength(before);

        changed = [];
        refusals = {};
        await user.click(again);

        expect(await screen.findByRole("heading", { name: "Підписано: 3 з 3" })).toBeInTheDocument();
        expect(sent.filter((request) => request === "signature d3")).toHaveLength(1);
        await waitFor(() => expect(signingCommands().at(-1)).toBe("reset"));
        expect(signingCommands().filter((command) => command === "readKey")).toHaveLength(1);
    });

    it("stops after the document being signed and keeps the key for the rest", async () => {
        let finish = () => {};
        const held = new Promise<void>((resolve) => {
            finish = resolve;
        });
        const { user, onDone } = show("d1", "d2", "d3");
        await readKey(user);
        const before = signingCommands().filter((command) => command === "reset").length;
        mockApi("post", "/api/v1/documents/{id}/signatures", async (_, { id = "" }) => {
            sent.push(`signature ${id}`);
            await held;
            return json({});
        });
        await user.click(screen.getByRole("button", { name: "Підписати" }));
        await waitFor(() => expect(sent).toContain("signature d1"));

        await user.click(screen.getByRole("button", { name: "Зупинити" }));
        finish();

        const heading = await screen.findByRole("heading", {
            name: "Зупинено: підписано 1 з 3. Залишилися 2 документи, їх не змінено.",
        });
        await waitFor(() => expect(heading).toHaveFocus());
        expect(onDone).toHaveBeenLastCalledWith(["d1"]);
        expect(sent).not.toContain("turn d2");
        expect(signingCommands().filter((command) => command === "reset")).toHaveLength(before);
        expect(screen.getByRole("button", { name: "Підписати решту" })).toBeInTheDocument();
    });

    it("signs nothing whose format the author changed after the review", async () => {
        const { user } = show("d1");
        await readKey(user);
        mockApi("post", "/api/v1/documents/{id}/signing-session", {
            baseSignatureId: null,
            baseSha256: null,
            profile: { format: "CAdES", packaging: "Enveloped", level: "XL-CSK", international: false },
            signatureCount: 0,
            turnExpiresAt: "2026-12-01T10:10:00Z",
            seal: null,
        });
        await user.click(screen.getByRole("button", { name: "Підписати" }));

        expect(await screen.findByText(/Формат підпису змінили після того/)).toBeInTheDocument();
        expect(signingCommands()).not.toContain("sign");
        await waitFor(() => expect(sent).toContain("release d1"));
    });

    it("releases the key and stops at an unexpected failure, and leads back to the review", async () => {
        refusals = { d1: () => Response.error() };
        const { user } = show("d1", "d2");
        await readKey(user);
        await user.click(screen.getByRole("button", { name: "Підписати" }));

        expect(await screen.findByText("Підписання зупинено через неочікувану помилку, ключ вивільнено.")).toBeInTheDocument();
        expect(signingCommands().at(-1)).toBe("reset");
        expect(sent).not.toContain("turn d2");
        expect(row("d2").getByText("Не розпочато")).toBeInTheDocument();

        await user.click(screen.getByRole("button", { name: "Переглянути решту й зчитати ключ" }));
        expect(await screen.findByRole("checkbox", { name: "Перелік переглянуто, підписую ці документи" })).not.toBeChecked();
        await waitFor(() => expect(screen.getByRole("link", { name: /Наказ d2/ })).toBeInTheDocument());
    });

    it("ends the worker with its key when the window goes away", async () => {
        const { user, unmount } = show("d1");
        await readKey(user);
        unmount();

        expect(signingCommands().slice(-2)).toEqual(["reset", "dispose"]);
        expect(sent).toEqual([]);
    });

    it("signs nothing with a national key while a document for recipients in the EU is in the list", async () => {
        const { user } = show("d1", "d4");
        expect(await screen.findByText(/d4\.pdf · PAdES-B-LT · для ЄС/)).toBeInTheDocument();
        await readKey(user);

        expect(screen.getByText(/Серед обраних документів є призначені для отримувачів у ЄС/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Підписати" })).toBeDisabled();
        expect(sent).toEqual([]);
    });

    it("releases a key nobody uses", async () => {
        // The clock runs by itself, and the test moves it on once the key is read.
        vi.useFakeTimers({ shouldAdvanceTime: true });
        const { user } = show("d1");
        await readKey(user);
        fireEvent.keyDown(document.body, { key: "Shift" });
        act(() => {
            vi.advanceTimersByTime(keyIdleLimit - 60_000);
        });
        expect(signingCommands()).not.toContain("reset");
        act(() => {
            vi.advanceTimersByTime(60_000);
        });

        // The form of the key comes back and loads the library for the next reading.
        expect(signingCommands()).toContain("reset");
        expect(await screen.findByLabelText("Пароль ключа")).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Підписати" })).toBeDisabled();
    });

    it("asks for no key without a taxpayer number", async () => {
        mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: null, taxNumberConfirmed: false }));
        const { user } = show("d1");
        const agree = await screen.findByRole("checkbox", { name: "Перелік переглянуто, підписую ці документи" });
        await waitFor(() => expect(agree).toBeEnabled());
        await user.click(agree);

        expect(await screen.findByText(/Без нього підписати документ не можна/)).toBeInTheDocument();
        expect(screen.getByRole("button", { name: "Далі" })).toBeDisabled();
    });

    it("says that the library did not load", async () => {
        signing.initFailure = new SigningError(-1, "Бібліотеку підпису не завантажено.");
        const { user } = show("d1");
        const agree = await screen.findByRole("checkbox", { name: "Перелік переглянуто, підписую ці документи" });
        await waitFor(() => expect(agree).toBeEnabled());
        await user.click(agree);
        await user.click(screen.getByRole("button", { name: "Далі" }));

        expect((await screen.findAllByText("Бібліотеку підпису не завантажено.")).length).toBeGreaterThan(0);
    });

    describe("with a taxpayer number no signature has confirmed yet", () => {
        /** The statement of the server. */
        const statement = "Підтверджую, що цей РНОКПП належить мені.";

        /**
         * Answers the challenge with a statement.
         * @param data The statement as base64.
         */
        function serveStatement(data = btoa(String.fromCharCode(...new TextEncoder().encode(statement)))): void {
            mockApi("post", "/api/v1/signing/tax-number/challenge", {
                confirmed: false,
                challenge: "token-1",
                data,
                expiresAt: "2026-12-01T10:10:00Z",
            });
        }

        it("signs the shown statement once, then the documents", async () => {
            serveStatement();
            const confirmed = mockApi("post", "/api/v1/signing/tax-number/confirmation", 204);
            const { user } = show("d1", "d3");
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText(statement)).toBeInTheDocument();
            expect(sent).toEqual([]);
            await user.click(screen.getByRole("checkbox", { name: "Заяву прочитано, підписую саме її" }));
            await user.click(screen.getByRole("button", { name: "Підписати заяву" }));

            expect(await screen.findByRole("heading", { name: "Підписано: 2 з 2" })).toBeInTheDocument();
            expect(confirmed).toHaveLength(1);
            const signatures = signing.calls.filter((call) => call.command === "sign");
            expect(signatures.map((call) => [call.packaging, call.level])).toEqual([
                ["Enveloped", "BES"],
                ["Detached", "XL-CSK"],
                ["Enveloped", "XL-CSK"],
            ]);
        });

        it("signs nothing when the person declines the statement", async () => {
            serveStatement();
            const { user } = show("d1");
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));
            await screen.findByText(statement);
            const dialogs = screen.getAllByRole("button", { name: "Скасувати" });
            await user.click(dialogs.at(-1) as HTMLElement);

            expect(await screen.findByText("Ви не підписали заяву про РНОКПП, тому документи не підписано.")).toBeInTheDocument();
            expect(sent).toEqual([]);
            expect(signingCommands()).not.toContain("sign");
        });

        it("signs nothing it cannot show exactly as it is", async () => {
            serveStatement(btoa("\xff\xfe"));
            const { user } = show("d1");
            await readKey(user);
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText(/Заяву про РНОКПП не вдалося показати саме такою/)).toBeInTheDocument();
            expect(sent).toEqual([]);
        });

        it("shows why the server gives no statement and reads the profile again", async () => {
            const profiles = mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: false }));
            mockApi("post", "/api/v1/signing/tax-number/challenge", () =>
                problem(409, "email_unconfirmed", "Спершу підтвердьте електронну пошту."),
            );
            const { user } = show("d1");
            await readKey(user);
            const before = profiles.length;
            await user.click(screen.getByRole("button", { name: "Підписати" }));

            expect(await screen.findByText("Спершу підтвердьте електронну пошту.")).toBeInTheDocument();
            await waitFor(() => expect(profiles.length).toBeGreaterThan(before));
            expect(sent).toEqual([]);
        });
    });

    it("says when the annexes did not load, and that nothing waits for the person any more", async () => {
        let isDown = true;
        mockApi("get", "/api/v1/documents/{id}/annexes", () =>
            isDown ? problem(503, "organization_unavailable", "Організація тимчасово недоступна.") : json([]),
        );
        const { user } = renderPage(
            <SeveralSigningDialog
                fixed
                open
                items={[makeAwaitingRow("d1", { annexCount: 1, canAct: false })]}
                onDone={vi.fn()}
                onClose={vi.fn()}
            />,
        );
        const alert = (await screen.findByText("Не вдалося завантажити перелік додатків")).closest("[role]") as HTMLElement;
        expect(alert).toHaveTextContent("Організація тимчасово недоступна.");

        isDown = false;
        await user.click(screen.getByRole("button", { name: "Спробувати ще раз" }));

        await waitFor(() => expect(screen.queryByText("Не вдалося завантажити перелік додатків")).not.toBeInTheDocument());
    });
});
