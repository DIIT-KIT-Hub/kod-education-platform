import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { titleCutText } from "./cutText";

/** The table under test. */
let root: HTMLElement;

/**
 * An element of the page.
 * @param id Its identifier.
 * @returns The element.
 */
function part(id: string): HTMLElement {
    return document.getElementById(id) as HTMLElement;
}

/**
 * Says how wide an element's text is and how much room it has (nothing is laid out here).
 * @param element The element.
 * @param text The width of its text.
 * @param room The width it has.
 */
function lay(element: HTMLElement, text: number, room: number): void {
    Object.defineProperty(element, "scrollWidth", { configurable: true, value: text });
    Object.defineProperty(element, "clientWidth", { configurable: true, value: room });
}

describe("the tooltip of a text that is cut", () => {
    beforeEach(() => {
        document.body.innerHTML = `
            <table id="root"><tbody><tr>
                <td id="cell"><div id="box" style="text-overflow: ellipsis"><span id="inner">Наказ
                    про   відпустку</span></div></td>
                <td><div id="free">Вільний текст</div></td>
                <td><div id="named" style="text-overflow: ellipsis" title="Пояснення">Очікує</div></td>
            </tr></tbody></table>
            <p id="outside" style="text-overflow: ellipsis">Поза таблицею</p>`;
        root = part("root");
    });

    afterEach(() => document.body.replaceChildren());

    it("gives a cut text its whole self, with the white space folded, to whatever of it is pointed at", () => {
        lay(part("box"), 300, 120);
        titleCutText(root, part("inner"));
        expect(part("box")).toHaveAttribute("title", "Наказ про відпустку");
        expect(part("inner")).not.toHaveAttribute("title");
        expect(part("cell")).not.toHaveAttribute("title");
    });

    it("takes its tooltip back once the text fits, and writes the text anew when it changed", () => {
        lay(part("box"), 300, 120);
        titleCutText(root, part("box"));
        part("inner").textContent = "Розпорядження";
        titleCutText(root, part("box"));
        expect(part("box")).toHaveAttribute("title", "Розпорядження");

        lay(part("box"), 120, 120);
        titleCutText(root, part("box"));
        expect(part("box")).not.toHaveAttribute("title");
    });

    it("names the whole cell of a grid wherever in it the pointer stands, while a line inside it is cut", () => {
        part("cell").innerHTML = `<div id="inside" data-grid-cell=""><img id="photo" alt="" /><span id="name"
            style="text-overflow: ellipsis">Шевченко Олександр</span> <span id="mail" style="text-overflow: ellipsis">director@odc.local</span></div>`;
        lay(part("name"), 200, 40);
        titleCutText(root, part("photo"));
        expect(part("inside")).toHaveAttribute("title", "Шевченко Олександр director@odc.local");
        expect(part("name")).not.toHaveAttribute("title");

        // On the cut line itself the line answers first, and the cell keeps its own.
        titleCutText(root, part("name"));
        expect(part("name")).toHaveAttribute("title", "Шевченко Олександр");

        lay(part("name"), 40, 40);
        titleCutText(root, part("photo"));
        expect(part("inside")).not.toHaveAttribute("title");
    });

    it("leaves alone a text that fits, one that does not end in an ellipsis and a tooltip somebody else wrote", () => {
        lay(part("box"), 121, 120);
        lay(part("free"), 300, 120);
        lay(part("named"), 300, 120);
        ["box", "free", "named"].forEach((id) => titleCutText(root, part(id)));
        expect(part("box")).not.toHaveAttribute("title");
        expect(part("free")).not.toHaveAttribute("title");
        expect(part("named")).toHaveAttribute("title", "Пояснення");

        // Fitting again, the other's tooltip stays.
        lay(part("named"), 100, 120);
        titleCutText(root, part("named"));
        expect(part("named")).toHaveAttribute("title", "Пояснення");
    });

    it("looks at nothing outside the table", () => {
        lay(part("outside"), 300, 120);
        titleCutText(root, part("outside"));
        titleCutText(root, null);
        expect(part("outside")).not.toHaveAttribute("title");
    });
});
