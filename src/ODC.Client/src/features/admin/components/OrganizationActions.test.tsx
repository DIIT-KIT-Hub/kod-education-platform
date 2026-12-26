import { screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { answerConfirm, clearToastsAfterEach, findToast, toastTone } from "@/features/admin/testing/helpers";
import { OrganizationActionButtons, useOrganizationActions, type OrganizationTarget } from "./OrganizationActions";

clearToastsAfterEach();

/**
 * An organization the actions work on.
 * @param overrides The fields to change.
 * @returns The organization.
 */
function makeTarget(overrides: Partial<OrganizationTarget> = {}): OrganizationTarget {
    return {
        id: "o-2",
        code: "FUND",
        name: "Фонд",
        state: "Active",
        ownRoles: true,
        deleteAfter: null,
        deletionGraceDays: 7,
        deletionFailedAt: null,
        ...overrides,
    };
}

/**
 * The buttons and the deletion dialog of an organization.
 * @param props The organization and the callback.
 * @param props.organization The organization.
 * @param props.onDeleted Called after a deletion.
 * @returns The harness.
 */
function Harness({ organization, onDeleted }: { readonly organization: OrganizationTarget; readonly onDeleted?: () => void }) {
    const actions = useOrganizationActions(onDeleted);
    return (
        <>
            <OrganizationActionButtons organization={organization} actions={actions} />
            {actions.dialog}
        </>
    );
}

/**
 * The names of the buttons on the page.
 * @returns The names.
 */
function buttons(): string[] {
    return screen
        .queryAllByRole("button", { hidden: true })
        .filter((button) => !button.closest("dialog"))
        .map((button) => button.textContent ?? "");
}

/**
 * Opens the deletion dialog of the suspended organization and types its code.
 * @param user The simulated user.
 * @param code What to type.
 * @returns The dialog.
 */
async function openDeletion(user: ReturnType<typeof renderPage>["user"], code: string): Promise<HTMLElement> {
    await user.click(screen.getByRole("button", { name: "Видалити" }));
    const dialog = (await screen.findByRole("heading", { name: "Видалити організацію назавжди?" })).closest("dialog") as HTMLElement;
    if (code) {
        await user.type(within(dialog).getByRole("textbox", { name: /Введіть код організації/ }), code);
    }

    return dialog;
}

describe("OrganizationActionButtons", () => {
    it("offers suspension and new passwords for a working organization", () => {
        renderPage(<Harness organization={makeTarget()} />);

        expect(buttons()).toEqual(["Призупинити", "Змінити паролі бази"]);
    });

    it("offers resuming, deletion and new passwords for a suspended one", () => {
        renderPage(<Harness organization={makeTarget({ state: "Suspended" })} />);

        expect(buttons()).toEqual(["Відновити", "Видалити", "Змінити паролі бази"]);
    });

    it("leaves out the passwords of a database that uses the master account", () => {
        renderPage(<Harness organization={makeTarget({ ownRoles: false })} />);

        expect(buttons()).toEqual(["Призупинити"]);
    });

    it("offers nothing while an organization is being deleted or created without roles", () => {
        const deleting = renderPage(<Harness organization={makeTarget({ state: "Deleting" })} />);
        expect(buttons()).toEqual([]);
        deleting.unmount();

        renderPage(<Harness organization={makeTarget({ state: "Creating", ownRoles: false })} />);
        expect(buttons()).toEqual([]);
    });
});

describe("useOrganizationActions", () => {
    it("decides a deletion after the days of grace unless the administrator wants it at once", async () => {
        const deleted = mockApi("delete", "/api/v1/organizations/{id}", 204);
        const onDeleted = vi.fn();
        const page = renderPage(<Harness organization={makeTarget({ state: "Suspended" })} onDeleted={onDeleted} />);

        const dialog = await openDeletion(page.user, "FUND");
        expect(within(dialog).getByText(/Це станеться за 7 днів:/)).toBeInTheDocument();
        await page.user.click(within(dialog).getByRole("button", { name: "Призначити видалення" }));

        await findToast("Видалення організації «Фонд» призначено");
        expect(deleted[0]?.query.get("atOnce")).toBe("false");
        expect(onDeleted).not.toHaveBeenCalled();
    });

    it("cancels a deletion that waits, or deletes now without another choice", async () => {
        const cancelled = mockApi("post", "/api/v1/organizations/{id}/cancel-deletion", 204);
        const deleted = mockApi("delete", "/api/v1/organizations/{id}", 204);
        const page = renderPage(<Harness organization={makeTarget({ state: "Deleting", deleteAfter: "2100-01-08T10:30:00Z" })} />);
        expect(buttons()).toEqual(["Скасувати видалення", "Видалити зараз"]);

        await page.user.click(screen.getByRole("button", { name: "Скасувати видалення" }));
        await findToast("Видалення скасовано: організація «Фонд» знову призупинена");
        expect(cancelled[0]?.path).toBe("/api/v1/organizations/o-2/cancel-deletion");

        await page.user.click(screen.getByRole("button", { name: "Видалити зараз" }));
        const dialog = (await screen.findByRole("heading", { name: "Видалити організацію назавжди?" })).closest("dialog") as HTMLElement;
        expect(within(dialog).queryByRole("checkbox")).not.toBeInTheDocument();
        await page.user.type(within(dialog).getByRole("textbox", { name: /Введіть код організації/ }), "FUND");
        await page.user.click(within(dialog).getByRole("button", { name: "Видалити назавжди" }));
        await findToast("Організацію «Фонд» видалено");
        expect(deleted[0]?.query.get("atOnce")).toBe("true");
    });

    it("suspends an organization after a confirmation that says what happens", async () => {
        const suspended = mockApi("post", "/api/v1/organizations/{id}/suspend", 204);
        const page = renderPage(<Harness organization={makeTarget()} />);

        await page.user.click(screen.getByRole("button", { name: "Призупинити" }));
        expect(await screen.findByText(/^Організацію не можна буде відкрити/)).toBeInTheDocument();
        expect(await answerConfirm(page.user, "Призупинити")).toBe("Призупинити «Фонд»?");

        await findToast("Організацію «Фонд» призупинено");
        expect(suspended[0]?.path).toBe("/api/v1/organizations/o-2/suspend");
        expect(suspended[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
    });

    it("resumes a suspended organization at once and gives its database new passwords after a confirmation", async () => {
        const resumed = mockApi("post", "/api/v1/organizations/{id}/resume", 204);
        const rotated = mockApi("post", "/api/v1/organizations/{id}/rotate-passwords", 204);
        const page = renderPage(<Harness organization={makeTarget({ state: "Suspended" })} />);

        await page.user.click(screen.getByRole("button", { name: "Відновити" }));
        await findToast("Організація «Фонд» знову працює");
        expect(resumed).toHaveLength(1);

        await page.user.click(screen.getByRole("button", { name: "Змінити паролі бази" }));
        expect(await answerConfirm(page.user, "Змінити паролі")).toBe("Змінити паролі бази «Фонд»?");
        await findToast("Паролі бази «Фонд» змінено");
        expect(rotated[0]?.path).toBe("/api/v1/organizations/o-2/rotate-passwords");
    });

    it("reports the refusal of a suspension", async () => {
        mockApi("post", "/api/v1/organizations/{id}/suspend", () =>
            problem(400, "validation", "Не можна призупинити останню активну організацію."),
        );
        const page = renderPage(<Harness organization={makeTarget()} />);

        await page.user.click(screen.getByRole("button", { name: "Призупинити" }));
        await answerConfirm(page.user, "Призупинити");

        expect(await toastTone("Не можна призупинити останню активну організацію.")).toBe("error");
    });

    it("suspends nothing when the confirmation is cancelled, and changes no passwords", async () => {
        const suspended = mockApi("post", "/api/v1/organizations/{id}/suspend", 204);
        const rotated = mockApi("post", "/api/v1/organizations/{id}/rotate-passwords", 204);
        const page = renderPage(<Harness organization={makeTarget()} />);

        await page.user.click(screen.getByRole("button", { name: "Призупинити" }));
        await answerConfirm(page.user, "Скасувати");
        await page.user.click(screen.getByRole("button", { name: "Змінити паролі бази" }));
        await answerConfirm(page.user, "Скасувати");

        expect(suspended).toHaveLength(0);
        expect(rotated).toHaveLength(0);
    });

    it("reports the refusal of a resume, and says in general words when a rotation fails without a message", async () => {
        mockApi("post", "/api/v1/organizations/{id}/resume", () => problem(409, "not_ready", "База недоступна."));
        mockApi("post", "/api/v1/organizations/{id}/rotate-passwords", () => problem(500, "error", ""));
        const page = renderPage(<Harness organization={makeTarget({ state: "Suspended" })} />);

        await page.user.click(screen.getByRole("button", { name: "Відновити" }));
        expect(await toastTone("База недоступна.")).toBe("error");

        await page.user.click(screen.getByRole("button", { name: "Змінити паролі бази" }));
        await answerConfirm(page.user, "Змінити паролі");
        expect(await toastTone("Не вдалося виконати дію. Спробуйте ще раз.")).toBe("error");
        expect(screen.getByRole("button", { name: "Змінити паролі бази" })).toBeEnabled();
    });

    it("deletes after the code is typed in any case, tells the caller and closes the dialog", async () => {
        const deleted = mockApi("delete", "/api/v1/organizations/{id}", 204);
        const onDeleted = vi.fn();
        const page = renderPage(<Harness organization={makeTarget({ state: "Suspended" })} onDeleted={onDeleted} />);

        const dialog = await openDeletion(page.user, " fund");
        await page.user.click(within(dialog).getByRole("checkbox", { name: /Видалити зараз/ }));
        await page.user.click(within(dialog).getByRole("button", { name: "Видалити назавжди" }));

        await findToast("Організацію «Фонд» видалено");
        expect(deleted[0]?.query.get("confirmation")).toBe("fund");
        expect(deleted[0]?.headers.get("X-CSRF-TOKEN")).toBe("csrf-test-token");
        expect(onDeleted).toHaveBeenCalledTimes(1);
        expect(document.querySelector("dialog[open]")).toBeNull();
    });

    it("keeps the dialog open after a refusal, with the server's message or a general one", async () => {
        mockApi("delete", "/api/v1/organizations/{id}", () => problem(409, "has_people", "В організації є люди."));
        const onDeleted = vi.fn();
        const page = renderPage(<Harness organization={makeTarget({ state: "Suspended", deletionGraceDays: 0 })} onDeleted={onDeleted} />);

        const dialog = await openDeletion(page.user, "FUND");
        await page.user.click(within(dialog).getByRole("button", { name: "Видалити назавжди" }));
        expect(await toastTone("В організації є люди.")).toBe("error");

        mockApi("delete", "/api/v1/organizations/{id}", () => problem(500, "error", ""));
        await page.user.click(within(dialog).getByRole("button", { name: "Видалити назавжди" }));
        expect(await toastTone("Не вдалося видалити організацію. Спробуйте ще раз.")).toBe("error");
        expect(document.querySelector("dialog[open]")).not.toBeNull();
        expect(onDeleted).not.toHaveBeenCalled();
    });

    it("forgets the typed code when the dialog is cancelled", async () => {
        const deleted = mockApi("delete", "/api/v1/organizations/{id}", 204);
        const page = renderPage(<Harness organization={makeTarget({ state: "Suspended" })} />);

        const dialog = await openDeletion(page.user, "FUN");
        expect(within(dialog).getByRole("button", { name: "Призначити видалення" })).toBeDisabled();
        await page.user.click(within(dialog).getByRole("button", { name: "Скасувати" }));
        expect(document.querySelector("dialog[open]")).toBeNull();

        const again = await openDeletion(page.user, "");
        expect(within(again).getByRole("textbox", { name: /Введіть код організації/ })).toHaveValue("");
        expect(deleted).toHaveLength(0);
    });
});
