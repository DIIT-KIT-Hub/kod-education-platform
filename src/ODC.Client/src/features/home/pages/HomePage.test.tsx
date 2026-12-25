import { screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { makeUser, type Schemas } from "@/test/factories";
import { renderPage } from "@/test/render";
import { mockApi, problem } from "@/test/server";
import { HomePage } from "./HomePage";

/**
 * The dashboard as the server returns it.
 * @param overrides Changed fields.
 * @returns The summary.
 */
function makeSummary(overrides: Partial<Schemas["DashboardSummaryDto"]> = {}): Schemas["DashboardSummaryDto"] {
    return {
        awaitingMyDecision: 2,
        myDrafts: 1,
        myInSigning: 3,
        signedThisMonth: 12,
        filesSignedThisMonth: 4,
        resolutionsToDo: 3,
        awaiting: [
            {
                organizationId: "00000000-0000-7000-8000-0000000000f1",
                organizationCode: "ORG",
                document: {
                    id: "doc-1",
                    registrationNumber: "2026/0007",
                    title: "Наказ про відпустки",
                    type: { id: "type-order", name: "Наказ" },
                    tags: [],
                    status: "InSigning",
                    archivedFrom: null,
                    authorName: "Коваленко Марія",
                    unitName: "Відділ кадрів",
                    createdAt: "2026-11-01T09:00:00Z",
                    signedCount: 0,
                    signersCount: 2,
                    awaitedRole: "Approve",
                    canAct: true,
                    submittedAt: "2026-11-01T09:00:00Z",
                    authorPhotoId: null,
                    dueAt: null,
                    annexCount: 0,
                    packageId: null,
                    snippet: null,
                    origin: "Created",
                },
            },
        ],
        latestNews: [
            {
                id: "news-1",
                slug: "novyi-grafik",
                title: "Новий графік роботи",
                summary: "З понеділка",
                category: { code: "announcement", name: "Оголошення" },
                coverImageUrl: null,
                isPinned: true,
                publishedAt: "2026-11-05T10:00:00Z",
                authorName: "Прес-служба",
                authorPhotoId: null,
                updatedAt: null,
                commentCount: 0,
                reactionCount: 0,
                viewCount: 0,
            },
        ],
        expiringContracts: 0,
        organizations: [
            makeFigures({
                awaitingMyDecision: 2,
                myDrafts: 1,
                myInSigning: 3,
                signedThisMonth: 12,
                filesSignedThisMonth: 4,
                resolutionsToDo: 3,
            }),
        ],
        ...overrides,
    };
}

/**
 * What an organization adds to the figures: nothing in the page's own organization unless said otherwise.
 * @param overrides Changed fields.
 * @returns The figures.
 */
function makeFigures(overrides: Partial<Schemas["DashboardOrganizationDto"]> = {}): Schemas["DashboardOrganizationDto"] {
    return {
        organizationId: "00000000-0000-7000-8000-0000000000f1",
        organizationCode: "ORG",
        awaitingMyDecision: 0,
        myDrafts: 0,
        myInSigning: 0,
        signedThisMonth: 0,
        filesSignedThisMonth: 0,
        resolutionsToDo: 0,
        expiringContracts: 0,
        ...overrides,
    };
}

afterEach(() => vi.useRealTimers());

describe("HomePage", () => {
    it("marks a document whose deadline has passed", async () => {
        const summary = makeSummary();
        mockApi("get", "/api/v1/dashboard", {
            ...summary,
            awaiting: summary.awaiting.map((item) => ({ ...item, document: { ...item.document, dueAt: "2020-01-12T21:59:59Z" } })),
        });
        renderPage(<HomePage />, { path: "/" });

        const row = await screen.findByRole("link", { name: /Наказ про відпустки/ });
        expect(within(row).getByText(/^Прострочено на/)).toBeInTheDocument();
        expect(within(row).getByTitle("Строк: до 12.01.2020")).toBeInTheDocument();
    });

    it("greets the user by first name and shows the counters, the documents to sign and the news", async () => {
        mockApi("get", "/api/v1/dashboard", makeSummary());
        renderPage(<HomePage />, { path: "/" });

        expect(screen.getByRole("heading", { level: 1, name: /, Тарасе!$/ })).toBeInTheDocument();
        const stats = await screen.findByRole("region", { name: "Показники" });
        expect(within(stats).getByRole("link", { name: /2\s*Очікують на мене/ })).toHaveAttribute("href", "/documents");
        expect(within(stats).getByRole("link", { name: /3\s*Доручення до виконання/ })).toHaveAttribute("href", "/documents/resolutions");
        expect(within(stats).getByText("12")).toBeInTheDocument();
        expect(screen.getByRole("link", { name: /Наказ про відпустки/ })).toHaveAttribute("href", "/documents/doc-1");
        expect(screen.getByText(/№ 2026\/0007 · Наказ · Коваленко Марія/)).toBeInTheDocument();
        expect(screen.getByRole("link", { name: /Новий графік роботи/ })).toHaveAttribute("href", "/news/novyi-grafik");
    });

    it.each([
        ["2026-11-09T00:30:00Z", "Добрий вечір, Тарасе!"],
        ["2026-11-09T06:00:00Z", "Доброго ранку, Тарасе!"],
        ["2026-11-09T12:00:00Z", "Добрий день, Тарасе!"],
        ["2026-11-09T18:00:00Z", "Добрий вечір, Тарасе!"],
    ])("greets by the hour in Kyiv at %s", async (moment, greeting) => {
        vi.useFakeTimers({ toFake: ["Date"] });
        vi.setSystemTime(new Date(moment));
        mockApi("get", "/api/v1/dashboard", makeSummary());
        renderPage(<HomePage />, { path: "/" });

        expect(screen.getByRole("heading", { level: 1, name: greeting })).toBeInTheDocument();
    });

    it("greets without a name whose Ukrainian form of address it does not know", () => {
        mockApi("get", "/api/v1/dashboard", makeSummary());
        renderPage(<HomePage />, { path: "/", user: makeUser({ fullName: "Адміністратор Системний" }) });

        expect(screen.getByRole("heading", { level: 1, name: /^Доб\S+ \S+!$/ })).toBeInTheDocument();
    });

    it("shows the contracts that end soon to whoever is responsible for them", async () => {
        mockApi(
            "get",
            "/api/v1/dashboard",
            makeSummary({ expiringContracts: 2, organizations: [makeFigures({ organizationCode: "FUND", expiringContracts: 2 })] }),
        );
        renderPage(<HomePage />, { path: "/", user: makeUser({ id: "user-7" }) });

        const stats = within(await screen.findByRole("region", { name: "Показники" }));
        expect(stats.getByRole("link", { name: /2\s*Договори, строк дії яких закінчується/ })).toHaveAttribute(
            "href",
            "/o/FUND/contracts?state=Expiring&responsible=user-7",
        );
    });

    it("shows no figure of contracts when none ends soon", async () => {
        mockApi("get", "/api/v1/dashboard", makeSummary());
        renderPage(<HomePage />, { path: "/" });

        const stats = within(await screen.findByRole("region", { name: "Показники" }));
        expect(stats.queryByText("Договори, строк дії яких закінчується")).not.toBeInTheDocument();
    });

    it("leads from a figure to the organization that holds what it counts", async () => {
        mockApi(
            "get",
            "/api/v1/dashboard",
            makeSummary({
                organizations: [
                    makeFigures({ myDrafts: 1, signedThisMonth: 5 }),
                    makeFigures({ organizationCode: "FUND", awaitingMyDecision: 2, signedThisMonth: 7, filesSignedThisMonth: 4 }),
                    makeFigures({ organizationCode: "LAB", awaitingMyDecision: 1 }),
                ],
            }),
        );
        renderPage(<HomePage />, { path: "/" });

        const stats = within(await screen.findByRole("region", { name: "Показники" }));
        // Only elsewhere: the first organization that holds some, at its own address with the view in the query.
        expect(stats.getByRole("link", { name: /Очікують на мене/ })).toHaveAttribute("href", "/o/FUND/documents?scope=AwaitingMe");
        expect(screen.getByRole("link", { name: "Усі документи" })).toHaveAttribute("href", "/o/FUND/documents?scope=AwaitingMe");
        expect(stats.getByRole("link", { name: /Збережено файлів цього місяця/ })).toHaveAttribute("href", "/o/FUND/signing");
        // Here (also when others hold some too), and nowhere at all: this organization's registry.
        expect(stats.getByRole("link", { name: /Мої чернетки/ })).toHaveAttribute("href", "/documents");
        expect(stats.getByRole("link", { name: /Підписано цього місяця/ })).toHaveAttribute("href", "/documents");
        expect(stats.getByRole("link", { name: /Мої документи на розгляді/ })).toHaveAttribute("href", "/documents");
    });

    it("says when nothing awaits a signature and there is no news", async () => {
        mockApi("get", "/api/v1/dashboard", makeSummary({ awaiting: [], latestNews: [], awaitingMyDecision: 0 }));
        renderPage(<HomePage />, { path: "/" });

        expect(await screen.findByText("Немає документів, що очікують на Вас")).toBeInTheDocument();
        expect(screen.getByText("Новин поки немає")).toBeInTheDocument();
    });

    it("shows only what the user may use", async () => {
        mockApi("get", "/api/v1/dashboard", makeSummary());
        renderPage(<HomePage />, { path: "/", user: makeUser({ permissions: [] }) });

        expect(await screen.findByRole("link", { name: /Новий графік роботи/ })).toBeInTheDocument();
        expect(screen.queryByRole("region", { name: "Показники" })).not.toBeInTheDocument();
        expect(screen.queryByText("Наказ про відпустки")).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Новий документ" })).not.toBeInTheDocument();
        expect(screen.queryByRole("link", { name: "Підписати файл" })).not.toBeInTheDocument();
    });

    it("offers a new document and file signing to those allowed", async () => {
        mockApi("get", "/api/v1/dashboard", makeSummary());
        renderPage(<HomePage />, { path: "/" });

        expect(screen.getByRole("link", { name: "Новий документ" })).toHaveAttribute("href", "/documents/new");
        expect(screen.getByRole("link", { name: "Підписати файл" })).toHaveAttribute("href", "/signing");
        await screen.findByRole("region", { name: "Показники" });
    });

    it("says when the summary cannot be loaded", async () => {
        mockApi("get", "/api/v1/dashboard", () => problem(500, "error", "Сервер недоступний."));
        renderPage(<HomePage />, { path: "/" });

        expect(await screen.findByText("Сервер недоступний.")).toBeInTheDocument();
    });
});
