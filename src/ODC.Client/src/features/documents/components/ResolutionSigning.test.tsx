import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { makeProfile, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi } from "@/test/server";
import { signing, signingCommands } from "@/test/signing";
import { makeResolution } from "@/features/documents/testing/resolutions";
import { DocumentResolutions } from "./DocumentResolutions";

vi.mock("@/shared/signing/client", async (original) => ({
    ...(await original<typeof import("@/shared/signing/client")>()),
    SigningClient: (await import("@/test/signing")).FakeSigningClient,
}));

/**
 * Shows a document with one resolution.
 * @param resolution The resolution.
 * @returns The rendered section.
 */
function show(resolution: Schemas["ResolutionDto"]) {
    mockApi("get", "/api/v1/documents/{id}/resolutions", { items: [resolution], canCreate: false, requiresSignature: true });
    return renderPage(<DocumentResolutions documentId="doc-1" />);
}

describe("a signed resolution", () => {
    it("signs exactly the statement on the screen and releases the key", async () => {
        const text = "Доручення до документа\nТекст доручення: Підготувати кошторис";
        const data = btoa(String.fromCharCode(...new TextEncoder().encode(text)));
        mockApi("get", "/api/v1/profile", makeProfile({ taxNumber: "1234567899", taxNumberConfirmed: true }));
        mockApi("post", "/api/v1/signing/tax-number/challenge", { confirmed: true, challenge: null, data: null, expiresAt: null });
        const issued = mockApi("post", "/api/v1/resolutions/{id}/statement", { token: "statement-token", data, expiresAt: "2027-01-08T10:10:00Z" });
        const signed = mockApi("post", "/api/v1/resolutions/{id}/signature", 204);
        const { user } = show(makeResolution({ state: "Draft", requiresSignature: true, canSign: true }));

        expect(await screen.findByText("Чекає на підпис")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: "Підписати й надіслати" }));
        const window = within(await screen.findByRole("dialog", { name: "Підписати доручення" }));
        const input = (await window.findByText("Оберіть файл ключа")).closest("label")?.querySelector('input[type="file"]');
        fireEvent.change(input as HTMLInputElement, { target: { files: [new File(["key"], "Key-6.dat")] } });
        await user.type(window.getByLabelText("Пароль ключа"), "secret");
        await user.click(window.getByRole("button", { name: "Зчитати ключ" }));
        await user.click(await window.findByRole("button", { name: "Перейти до заяви" }));

        await waitFor(() => expect(window.getByRole("region", { name: "Текст заяви до доручення" }).textContent).toBe(text));
        expect(issued[0]?.body).toEqual({ revision: 3 });
        expect(window.getByRole("button", { name: "Підписати заяву" })).toBeDisabled();
        await user.click(window.getByRole("checkbox", { name: "Заяву прочитано, підписую саме її" }));
        await user.click(window.getByRole("button", { name: "Підписати заяву" }));

        expect(await screen.findByText("Доручення підписано й надіслано виконавцям")).toBeInTheDocument();
        expect(signing.calls.find((item) => item.command === "sign")).toMatchObject({ format: "CAdES", packaging: "Enveloped", files: [{ text }] });
        expect(signed[0]?.body).toEqual({ token: "statement-token", signature: btoa(String.fromCharCode(...signing.signature)) });
        expect(signingCommands().lastIndexOf("reset")).toBeGreaterThan(signingCommands().indexOf("sign"));
    });

    it("marks what changed after the signature and shows what was signed", async () => {
        mockApi("get", "/api/v1/resolutions/{id}/signatures/{signatureId}", {
            id: "sig-1",
            statement: "Строк виконання: 2027-01-12",
            signedAt: "2027-01-08T10:00:00Z",
            certificateIssuer: "КНЕДП «Тест»",
            certificateSerialNumber: "5E984D",
            isCurrent: false,
        });
        const { user } = show(makeResolution({ canSign: true, signatures: [{ id: "sig-1", signedAt: "2027-01-08T10:00:00Z", isCurrent: false }] }));

        expect(await screen.findByText("Змінено після підпису")).toBeInTheDocument();
        await user.click(screen.getByRole("button", { name: /^Показати підписану заяву/ }));
        const window = within(await screen.findByRole("dialog", { name: "Підписана заява" }));

        expect(await window.findByText("Строк виконання: 2027-01-12")).toBeInTheDocument();
        expect(window.getByText("Сертифікат: КНЕДП «Тест», № 5E984D")).toBeInTheDocument();
        expect(window.getByRole("link", { name: "Завантажити файл підпису" }).getAttribute("href")).toContain("/api/v1/resolutions/res-1/signatures/sig-1/file");
    });
});
