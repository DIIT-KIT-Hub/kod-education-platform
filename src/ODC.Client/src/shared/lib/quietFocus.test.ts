import { userEvent } from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { quietFocusAttribute, watchQuietFocus } from "./quietFocus";

describe("watchQuietFocus", () => {
    let stop: () => void;

    beforeEach(() => {
        document.body.innerHTML = `
            <main>
                <p><button id="open">Відкрити</button></p>
                <label id="label" for="code">Код</label>
                <div id="shell"><input id="code" /><button id="clear"><svg></svg></button></div>
                <input id="agree" type="checkbox" />
            </main>`;
        stop = watchQuietFocus();
    });

    afterEach(() => {
        stop();
        document.body.innerHTML = "";
    });

    /**
     * An element of the page.
     * @param id Its identifier.
     * @returns The element.
     */
    const element = (id: string) => document.getElementById(id) as HTMLElement;

    it("marks a field that takes the focus by itself until the person types", async () => {
        element("code").focus();
        expect(element("code")).toHaveAttribute(quietFocusAttribute);

        await userEvent.keyboard("1");
        expect(element("code")).not.toHaveAttribute(quietFocusAttribute);
    });

    it("marks the field of a form that a press elsewhere opened, and not once it is pressed itself", async () => {
        element("open").addEventListener("click", () => element("code").focus());
        await userEvent.click(element("open"));
        expect(element("code")).toHaveAttribute(quietFocusAttribute);

        await userEvent.click(element("code"));
        expect(element("code")).not.toHaveAttribute(quietFocusAttribute);
    });

    it("marks a field focused after a key other than Tab", async () => {
        element("open").focus();
        element("open").addEventListener("click", () => element("code").focus());
        await userEvent.keyboard("{Enter}");
        expect(element("code")).toHaveAttribute(quietFocusAttribute);
    });

    it.each(["code", "label"])("leaves a field the person pressed alone (%s)", async (id) => {
        await userEvent.click(element(id));
        expect(document.activeElement).toBe(element("code"));
        expect(element("code")).not.toHaveAttribute(quietFocusAttribute);
    });

    it("leaves a field alone that gets the focus back from a button of its own", async () => {
        element("clear").addEventListener("click", () => element("code").focus());
        await userEvent.click(element("clear"));
        expect(element("code")).not.toHaveAttribute(quietFocusAttribute);
    });

    it("leaves a field the person reached with Tab alone", async () => {
        element("open").focus();
        await userEvent.tab();
        expect(document.activeElement).toBe(element("code"));
        expect(element("code")).not.toHaveAttribute(quietFocusAttribute);
    });

    it("leaves everything that is no text field to the browser", () => {
        element("agree").focus();
        element("open").focus();
        expect(document.querySelector(`[${quietFocusAttribute}]`)).toBeNull();
    });

    it("forgets the mark with the focus, and changes nothing when the person returns from another window", async () => {
        element("code").focus();
        element("open").focus();
        expect(element("code")).not.toHaveAttribute(quietFocusAttribute);

        await userEvent.click(element("code"));
        const away = vi.spyOn(document, "hasFocus").mockReturnValue(false);
        element("code").dispatchEvent(new FocusEvent("focusout", { bubbles: true }));
        away.mockRestore();
        element("code").dispatchEvent(new FocusEvent("focusin", { bubbles: true }));
        expect(element("code")).not.toHaveAttribute(quietFocusAttribute);
    });
});
