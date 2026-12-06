import { fireEvent, screen, within } from "@testing-library/react";
import type { ReactNode } from "react";
import { describe, expect, it } from "vitest";
import { renderPage } from "@/test/render";
import { Access, Code, Faq, Figure, Kbd, Muted, Note, Ref, Steps, Table, Tip, Ui, Warning } from "./Manual";
import { ManualContext } from "@/features/help/hooks/manualContext";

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
    it("says a feature is for everyone when it needs no permission", () => {
        renderManual(<Access permissions={[]} />);

        expect(screen.getByText("Для всіх користувачів")).toBeInTheDocument();
    });

    it("tells the reader who holds one of the permissions that it is available to them", () => {
        renderManual(<Access permissions={["documents.create", "users.manage"]} />, ["users.manage"]);

        expect(screen.getByText("Доступно Вам")).toBeInTheDocument();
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

    it("links to the first page of a chapter and to a page by its own id", () => {
        renderManual(
            <p>
                <Ref to="intro">Вступ</Ref> <Ref to="intro-glossary">Словник</Ref> <Ref to="no-such-topic">Невідома</Ref>
            </p>,
        );

        expect(screen.getByRole("link", { name: "Вступ" })).toHaveAttribute("href", "/help/intro-about");
        expect(screen.getByRole("link", { name: "Словник" })).toHaveAttribute("href", "/help/intro-glossary");
        expect(screen.getByRole("link", { name: "Невідома" })).toHaveAttribute("href", "/help/no-such-topic");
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

    it("renders a table with its header and rows", () => {
        renderManual(
            <Table>
                <thead>
                    <tr>
                        <th>Роль</th>
                        <th>Дозвіл</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>Секретар</td>
                        <td>Створення документів</td>
                    </tr>
                </tbody>
            </Table>,
        );

        expect(screen.getByRole("columnheader", { name: "Роль" })).toBeInTheDocument();
        expect(screen.getByRole("cell", { name: "Секретар" })).toBeInTheDocument();
    });

    it("keeps the answers of the FAQ folded until the question is opened", () => {
        renderManual(
            <Faq>
                <details>
                    <summary>Де мій пароль?</summary>
                    <p>Його задаєте Ви під час активації.</p>
                </details>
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

        const callout = screen.getByRole("complementary");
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
    it("shows the image with its description and caption", () => {
        renderManual(<Figure src="/shot-uk.png" alt="Сторінка входу" caption="Вхід до кабінету" />);

        const images = screen.getAllByRole("img", { name: "Сторінка входу", hidden: true });
        expect(images.map((image) => image.getAttribute("src"))).toEqual(["/shot-uk.png", "/shot-uk.png"]);
        expect(screen.getByText("Вхід до кабінету").tagName).toBe("FIGCAPTION");
        expect(screen.getByRole("button", { name: "Збільшити зображення: Сторінка входу" })).toBeInTheDocument();
    });

    it("has no caption when none is given", () => {
        const { container } = renderManual(<Figure src="/shot.png" alt="Сторінка входу" />);

        expect(container.querySelector("figcaption")).toBeNull();
    });

    it("enlarges the image on a click and closes it by the button, a click on the picture or the backdrop", async () => {
        const { user, container } = renderManual(<Figure src="/shot.png" alt="Сторінка входу" />);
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
