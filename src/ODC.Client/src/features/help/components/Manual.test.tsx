import { fireEvent, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { Access, Code, Faq, Figure, Kbd, Muted, Note, Question, Ref, Related, Steps, Table, Tip, Ui, Warning } from "./Manual";
import { ManualContext } from "@/features/help/hooks/manualContext";
import sizes from "@/features/help/images/sizes.json";
import { screenshotOf } from "@/features/help/lib/images";

/** The titles of the permissions the badges name. */
const titles = new Map([
    ["documents.create", "Створення документів"],
    ["users.manage", "Керування користувачами"],
    ["news.manage", "Керування новинами"],
]);

/**
 * Renders manual content for a reader who holds some permissions.
 * @param content The content.
 * @param held The permissions the reader holds.
 * @returns The rendered page.
 */
function renderManual(content: ReactNode, held: readonly string[] = []) {
    return renderPage(
        <ManualContext.Provider value={{ permissionTitles: titles, has: (permission) => held.includes(permission) }}>
            {content}
        </ManualContext.Provider>,
        { user: null },
    );
}

describe("Access", () => {
    it("says nothing about a feature that needs no permission", () => {
        renderManual(<Access permissions={[]} />);

        expect(screen.queryByText(/Потрібен дозвіл/)).not.toBeInTheDocument();
    });

    it("says nothing to the reader who holds one of the permissions", () => {
        renderManual(<Access permissions={["documents.create", "users.manage"]} />, ["users.manage"]);

        expect(screen.queryByText(/Потрібен дозвіл/)).not.toBeInTheDocument();
    });

    it("names the one missing permission", () => {
        renderManual(<Access permissions={["documents.create"]} />);

        expect(screen.getByText("Потрібен дозвіл: «Створення документів»")).toBeInTheDocument();
    });

    it("names two missing permissions with 'or' and lists them in the tooltip", () => {
        renderManual(<Access permissions={["documents.create", "users.manage"]} />);

        const badge = screen.getByText("Потрібен дозвіл: «Створення документів» або «Керування користувачами»");
        expect(badge.closest("span[title]")).toHaveAttribute("title", "Створення документів, Керування користувачами");
    });

    it("counts the others when three or more are missing", () => {
        renderManual(<Access permissions={["documents.create", "users.manage", "news.manage", "unknown.code"]} />);

        expect(
            screen.getByText("Потрібен дозвіл: «Створення документів», «Керування користувачами» або один з інших (2)"),
        ).toBeInTheDocument();
        expect(screen.getByText(/Потрібен дозвіл/).closest("span[title]")).toHaveAttribute(
            "title",
            "Створення документів, Керування користувачами, Керування новинами, unknown.code",
        );
    });

    it("uses the code when a permission has no title", () => {
        renderManual(<Access permissions={["unknown.code"]} />);

        expect(screen.getByText("Потрібен дозвіл: «unknown.code»")).toBeInTheDocument();
    });
});

describe("inline building blocks", () => {
    it("writes interface labels, keys, literal values and secondary text", () => {
        renderManual(
            <p>
                Натисніть <Ui>Зберегти</Ui>, потім <Kbd>Ctrl + K</Kbd> і введіть <Code>odc.local</Code> <Muted>(за потреби)</Muted>
            </p>,
        );

        expect(screen.getByText("Зберегти")).toBeInTheDocument();
        expect(screen.getByText("Ctrl + K").tagName).toBe("KBD");
        expect(screen.getByText("odc.local").tagName).toBe("CODE");
        expect(screen.getByText("(за потреби)")).toBeInTheDocument();
    });

    it("links to a chapter and to a page by its own id", () => {
        renderManual(
            <p>
                <Ref to="intro">Вступ</Ref> <Ref to="intro-glossary">Словник</Ref> <Ref to="no-such-topic">Невідома</Ref>
            </p>,
        );

        expect(screen.getByRole("link", { name: "Вступ" })).toHaveAttribute("href", "/help/intro");
        expect(screen.getByRole("link", { name: "Словник" })).toHaveAttribute("href", "/help/intro-glossary");
        expect(screen.getByRole("link", { name: "Невідома" })).toHaveAttribute("href", "/help/no-such-topic");
    });

    it("names a link without a text by the title of its page or chapter", () => {
        renderManual(
            <p>
                <Ref to="documents-create" /> <Ref to="documents" />
            </p>,
        );

        expect(screen.getByRole("link", { name: "Створення документа" })).toHaveAttribute("href", "/help/documents-create");
        expect(screen.getByRole("link", { name: "Документи" })).toHaveAttribute("href", "/help/documents");
    });
});

describe("block building blocks", () => {
    it("numbers the steps", () => {
        renderManual(
            <Steps>
                <li>Відкрийте сторінку.</li>
                <li>Натисніть кнопку.</li>
            </Steps>,
        );

        const list = screen.getByRole("list");
        expect(list.tagName).toBe("OL");
        expect(
            within(list)
                .getAllByRole("listitem")
                .map((item) => item.textContent),
        ).toEqual(["Відкрийте сторінку.", "Натисніть кнопку."]);
    });

    it("renders a table with its caption, columns and the names of its rows", () => {
        renderManual(
            <Table caption="Ролі кабінету" columns={["Роль", "Дозвіл"]}>
                <tr>
                    <th scope="row">Секретар</th>
                    <td>Створення документів</td>
                </tr>
            </Table>,
        );

        const table = within(screen.getByRole("table", { name: "Ролі кабінету" }));
        expect(table.getAllByRole("columnheader").map((header) => header.textContent)).toEqual(["Роль", "Дозвіл"]);
        expect(table.getByRole("rowheader", { name: "Секретар" })).toHaveAttribute("data-label", "Роль");
        // The stacked rows of a narrow page write the title of the column over the cell.
        expect(table.getByRole("cell", { name: "Створення документів" })).toHaveAttribute("data-label", "Дозвіл");
    });

    it("lists the related pages by their titles", () => {
        renderManual(<Related topics={["documents-sign", "documents-route"]} />);

        const related = within(screen.getByRole("navigation", { name: "Дивіться також" }));
        expect(related.getAllByRole("link").map((link) => link.getAttribute("href"))).toEqual([
            "/help/documents-sign",
            "/help/documents-route",
        ]);
        expect(related.getByRole("link", { name: "Підписання документа" })).toBeInTheDocument();
    });

    it("keeps the answers of the FAQ folded until the question is opened", () => {
        renderManual(
            <Faq>
                <Question title="Де мій пароль?">
                    <p>Його задаєте Ви під час активації.</p>
                </Question>
            </Faq>,
        );

        const details = screen.getByText("Де мій пароль?").closest("details") as HTMLDetailsElement;
        expect(details.open).toBe(false);
        details.open = true;
        expect(screen.getByText("Його задаєте Ви під час активації.")).toBeVisible();
    });

    it.each([
        ["Tip", Tip, "Порада"],
        ["Note", Note, "Зверніть увагу"],
        ["Warning", Warning, "Важливо"],
    ] as const)("titles a %s callout by its kind", (_name, Callout, title) => {
        renderManual(<Callout>Текст зауваження.</Callout>);

        const callout = screen.getByRole("note");
        expect(within(callout).getByText(title)).toBeInTheDocument();
        expect(within(callout).getByText("Текст зауваження.")).toBeInTheDocument();
    });

    it("lets a callout carry its own title", () => {
        renderManual(<Warning title="Не можна скасувати">Видалення назавжди.</Warning>);

        expect(screen.getByText("Не можна скасувати")).toBeInTheDocument();
        expect(screen.queryByText("Важливо")).not.toBeInTheDocument();
    });
});

describe("Figure", () => {
    it("shows the image of the reader's language in its own size, with its description and caption", () => {
        const { container } = renderManual(<Figure name="login" alt="Сторінка входу" caption="Вхід до кабінету" />);

        const [width, height] = sizes["uk/login"];
        const image = container.querySelector("img");
        expect(image).toHaveAttribute("src", expect.stringContaining("login"));
        expect(image).toHaveAttribute("alt", "Сторінка входу");
        expect(image).toHaveAttribute("width", String(width));
        expect(image).toHaveAttribute("height", String(height));
        expect(screen.getByText("Вхід до кабінету").tagName).toBe("FIGCAPTION");
        expect(screen.getByRole("button", { name: "Збільшити зображення: Сторінка входу" })).toBeInTheDocument();
    });

    it("fails for a screenshot the manual does not have", () => {
        expect(() => screenshotOf("uk", "no-such-picture")).toThrow('The manual has no screenshot "uk/no-such-picture".');
    });

    it("has no caption when none is given", () => {
        const { container } = renderManual(<Figure name="login" alt="Сторінка входу" />);

        expect(container.querySelector("figcaption")).toBeNull();
    });

    it("enlarges the image on a click and closes it by the button, a click on the picture or the backdrop", async () => {
        const { user, container } = renderManual(<Figure name="login" alt="Сторінка входу" />);
        const viewer = container.querySelector("dialog") as HTMLDialogElement;
        const zoom = () => user.click(screen.getByRole("button", { name: "Збільшити зображення: Сторінка входу" }));
        expect(viewer.open).toBe(false);

        await zoom();
        expect(viewer.open).toBe(true);
        await user.click(within(viewer).getByRole("button", { name: "Закрити", hidden: true }));
        expect(viewer.open).toBe(false);

        await zoom();
        fireEvent.click(within(viewer).getByRole("img", { hidden: true }));
        expect(viewer.open).toBe(false);

        await zoom();
        fireEvent.click(viewer);
        expect(viewer.open).toBe(false);
    });
});
