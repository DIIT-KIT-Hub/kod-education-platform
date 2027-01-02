import { createBrowserRouter, type RouteObject } from "react-router";
import { organizationBase } from "@/shared/api/organization";
import { authContextQuery, Permissions } from "@/shared/session/session";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { NewRecoveryCodesPage } from "@/features/profile/pages/NewRecoveryCodesPage";
import { requireAnonymous, requireActivation, requireMember, requirePermission, requireReadyUser, requireUser } from "./guards";
import { AppShell } from "@/app/layout/AppShell";
import { SignedInOutlet } from "@/app/layout/SignedInOutlet";
import { adminPermissions } from "@/app/layout/navigation";
import { NotFoundPage } from "@/app/pages/NotFoundPage";
import { RouteError } from "@/app/pages/RouteError";
import { SignOutPage } from "@/app/pages/SignOutPage";
import { queryClient } from "@/app/providers/queryClient";
import { RootLayout } from "@/app/layout/RootLayout";
import { showSectionsOnly } from "./sectionAddresses";

/**
 * The routes. Pages load lazily: every feature is its own chunk. The sign-in pages share one layout; the cabinet pages
 * are inside the application shell. The base of every address is the page's organization (`/o/{code}`).
 */
const routes: RouteObject[] = [
    {
        Component: RootLayout,
        ErrorBoundary: RouteError,
        HydrateFallback: () => <SkeletonPage screen />,
        loader: async () => {
            await queryClient.ensureQueryData(authContextQuery);
            return null;
        },
        children: [
            // Not lazy and outside the lazy layout of the account pages: it is shown when the server cannot be reached.
            { path: "account/sign-out", Component: SignOutPage },
            // Recovery codes made in the profile, shown once (review R6-C05). Not lazy, without a loader and outside the
            // shell: nothing may load the page anew or lead away from it while the codes are in sight, and it shows
            // nothing of the cabinet, so it holds the tab. Without codes it leads to the security settings and their guard.
            { path: "profile/recovery-codes", Component: NewRecoveryCodesPage },
            {
                // The link of an e-mail: open to everybody, signed in or not.
                path: "unsubscribe",
                lazy: async () => ({ Component: (await import("@/features/auth/components/AuthLayout")).AuthLayout }),
                children: [
                    {
                        index: true,
                        lazy: async () => ({ Component: (await import("@/features/auth/pages/UnsubscribePage")).UnsubscribePage }),
                    },
                ],
            },
            {
                // A letter's invitation to sign without an account: open to everybody, whoever is signed in here.
                path: "sign",
                lazy: async () => ({ Component: (await import("@/features/external/pages/SignPage")).SignPage }),
            },
            {
                // Anybody signs a file of their own, without an account.
                path: "sign-file",
                lazy: async () => ({ Component: (await import("@/features/external/pages/SignFilePage")).SignFilePage }),
            },
            {
                // How to recognize the cabinet's letters: every one leads here.
                path: "about-emails",
                lazy: async () => ({ Component: (await import("@/features/external/pages/AboutEmailsPage")).AboutEmailsPage }),
            },
            {
                // The QR code of a printed copy: open to everybody, signed in or not. Without a code the page asks for it.
                path: "verify",
                children: [
                    {
                        index: true,
                        lazy: async () => ({
                            Component: (await import("@/features/documents/pages/VerifyDocumentPage")).VerifyDocumentPage,
                        }),
                    },
                    {
                        path: ":code",
                        lazy: async () => ({
                            Component: (await import("@/features/documents/pages/VerifyDocumentPage")).VerifyDocumentPage,
                        }),
                    },
                ],
            },
            {
                path: "account",
                lazy: async () => ({ Component: (await import("@/features/auth/components/AuthLayout")).AuthLayout }),
                children: [
                    {
                        loader: requireAnonymous,
                        children: [
                            {
                                path: "login",
                                lazy: async () => ({ Component: (await import("@/features/auth/pages/LoginPage")).LoginPage }),
                            },
                            {
                                path: "login-2fa",
                                lazy: async () => ({ Component: (await import("@/features/auth/pages/TwoFactorPage")).TwoFactorPage }),
                            },
                            {
                                path: "login-recovery",
                                lazy: async () => ({ Component: (await import("@/features/auth/pages/RecoveryPage")).RecoveryPage }),
                            },
                            {
                                path: "setup-authenticator",
                                lazy: async () => ({
                                    Component: (await import("@/features/auth/pages/SetupAuthenticatorPage")).SetupAuthenticatorPage,
                                }),
                            },
                            {
                                path: "lockout",
                                lazy: async () => ({ Component: (await import("@/features/auth/pages/LockoutPage")).LockoutPage }),
                            },
                        ],
                    },
                    {
                        path: "change-password",
                        loader: requireUser,
                        lazy: async () => ({
                            Component: (await import("@/features/auth/pages/ChangePasswordPage")).ChangePasswordPage,
                        }),
                    },
                    {
                        path: "activate",
                        loader: requireActivation,
                        lazy: async () => ({ Component: (await import("@/features/auth/pages/ActivationPage")).ActivationPage }),
                    },
                    {
                        Component: SignedInOutlet,
                        children: [
                            {
                                path: "photo",
                                loader: requireUser,
                                lazy: async () => ({ Component: (await import("@/features/auth/pages/PhotoPage")).PhotoPage }),
                            },
                        ],
                    },
                ],
            },
            {
                Component: SignedInOutlet,
                children: [
                    {
                        Component: AppShell,
                        loader: requireReadyUser,
                        children: [
                            {
                                // Errors and forbidden pages show inside the shell, so the menu stays.
                                ErrorBoundary: RouteError,
                                children: [
                                    {
                                        index: true,
                                        lazy: async () => ({ Component: (await import("@/features/home/pages/HomePage")).HomePage }),
                                    },
                                    {
                                        path: "documents",
                                        children: [
                                            {
                                                index: true,
                                                loader: requirePermission(Permissions.documentsView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentsPage")).DocumentsPage,
                                                }),
                                            },
                                            {
                                                path: "new",
                                                loader: requirePermission(Permissions.documentsCreate),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentEditorPage"))
                                                        .DocumentEditorPage,
                                                }),
                                            },
                                            {
                                                path: "routes",
                                                loader: requirePermission(Permissions.documentsCreate),
                                                children: [
                                                    {
                                                        index: true,
                                                        lazy: async () => ({
                                                            Component: (await import("@/features/documents/pages/SavedRoutesPage"))
                                                                .SavedRoutesPage,
                                                        }),
                                                    },
                                                    {
                                                        path: "new",
                                                        lazy: async () => ({
                                                            Component: (await import("@/features/documents/pages/SavedRouteEditorPage"))
                                                                .SavedRouteEditorPage,
                                                        }),
                                                    },
                                                    {
                                                        path: ":id/edit",
                                                        lazy: async () => ({
                                                            Component: (await import("@/features/documents/pages/SavedRouteEditorPage"))
                                                                .SavedRouteEditorPage,
                                                        }),
                                                    },
                                                ],
                                            },
                                            {
                                                path: "groups",
                                                loader: requirePermission(Permissions.documentsRoutes),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/SignerGroupsPage"))
                                                        .SignerGroupsPage,
                                                }),
                                            },
                                            {
                                                path: "reassignment",
                                                loader: requirePermission(Permissions.documentsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/ReassignDocumentsPage"))
                                                        .ReassignDocumentsPage,
                                                }),
                                            },
                                            {
                                                path: "overview",
                                                loader: requirePermission(Permissions.documentsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentsOverviewPage"))
                                                        .DocumentsOverviewPage,
                                                }),
                                            },
                                            {
                                                path: "import",
                                                loader: requirePermission(Permissions.documentsImport),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/ImportDocumentsPage"))
                                                        .ImportDocumentsPage,
                                                }),
                                            },
                                            {
                                                path: "resolutions",
                                                loader: requirePermission(Permissions.documentsView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/ResolutionsPage")).ResolutionsPage,
                                                }),
                                            },
                                            {
                                                path: "control",
                                                loader: requirePermission(Permissions.documentsControl, Permissions.documentsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/ControlBoardPage"))
                                                        .ControlBoardPage,
                                                }),
                                            },
                                            {
                                                path: "journals",
                                                loader: requirePermission(Permissions.documentsRegister, Permissions.documentsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/RegistrationJournalsPage"))
                                                        .RegistrationJournalsPage,
                                                }),
                                            },
                                            {
                                                path: "journals/:id",
                                                loader: requirePermission(Permissions.documentsRegister, Permissions.documentsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/JournalBookPage")).JournalBookPage,
                                                }),
                                            },
                                            {
                                                path: "incoming/new",
                                                loader: requirePermission(Permissions.documentsRegister),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/IncomingDocumentPage"))
                                                        .IncomingDocumentPage,
                                                }),
                                            },
                                            {
                                                path: "seal-uses",
                                                loader: requirePermission(Permissions.documentsSeal, Permissions.auditView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/SealUsesPage")).SealUsesPage,
                                                }),
                                            },
                                            {
                                                path: ":id",
                                                loader: requirePermission(Permissions.documentsView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentPage")).DocumentPage,
                                                }),
                                            },
                                            {
                                                path: ":id/sheet",
                                                loader: requirePermission(Permissions.documentsView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentSheetPage"))
                                                        .DocumentSheetPage,
                                                }),
                                            },
                                            {
                                                path: ":id/acquaintance/:roundId",
                                                loader: requirePermission(Permissions.documentsView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/AcquaintanceSheetPage"))
                                                        .AcquaintanceSheetPage,
                                                }),
                                            },
                                            {
                                                path: ":id/protocol",
                                                loader: requirePermission(Permissions.documentsView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentProtocolPage"))
                                                        .DocumentProtocolPage,
                                                }),
                                            },
                                            {
                                                path: ":id/edit",
                                                loader: requirePermission(Permissions.documentsCreate),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentEditorPage"))
                                                        .DocumentEditorPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "contracts",
                                        loader: requirePermission(Permissions.documentsView),
                                        lazy: async () => ({
                                            Component: (await import("@/features/contracts/pages/ContractsPage")).ContractsPage,
                                        }),
                                    },
                                    {
                                        // No permission opens them: a room is its members', guests too, and the server decides.
                                        path: "deals",
                                        children: [
                                            {
                                                index: true,
                                                lazy: async () => ({
                                                    Component: (await import("@/features/deals/pages/DealsPage")).DealsPage,
                                                }),
                                            },
                                            {
                                                path: ":id",
                                                lazy: async () => ({
                                                    Component: (await import("@/app/pages/DealRoomPage")).DealRoomPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "counterparties",
                                        children: [
                                            {
                                                index: true,
                                                loader: requirePermission(Permissions.documentsCreate, Permissions.counterpartiesManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/counterparties/pages/CounterpartiesPage"))
                                                        .CounterpartiesPage,
                                                }),
                                            },
                                            {
                                                path: "new",
                                                loader: requirePermission(Permissions.counterpartiesManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/counterparties/pages/CounterpartyEditorPage"))
                                                        .CounterpartyEditorPage,
                                                }),
                                            },
                                            {
                                                path: "import",
                                                loader: requirePermission(Permissions.counterpartiesManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/counterparties/pages/CounterpartiesImportPage"))
                                                        .CounterpartiesImportPage,
                                                }),
                                            },
                                            {
                                                path: ":id",
                                                loader: requirePermission(Permissions.documentsCreate, Permissions.counterpartiesManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/counterparties/pages/CounterpartyPage"))
                                                        .CounterpartyPage,
                                                }),
                                            },
                                            {
                                                path: ":id/edit",
                                                loader: requirePermission(Permissions.counterpartiesManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/counterparties/pages/CounterpartyEditorPage"))
                                                        .CounterpartyEditorPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "appeals",
                                        children: [
                                            {
                                                index: true,
                                                loader: requirePermission(
                                                    Permissions.documentsView,
                                                    Permissions.appealsView,
                                                    Permissions.appealsManage,
                                                ),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/appeals/pages/AppealsPage")).AppealsPage,
                                                }),
                                            },
                                            {
                                                path: "new",
                                                loader: requirePermission(Permissions.appealsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/appeals/pages/AppealRegistrationPage"))
                                                        .AppealRegistrationPage,
                                                }),
                                            },
                                            {
                                                path: "report",
                                                loader: requirePermission(Permissions.appealsView, Permissions.appealsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/appeals/pages/AppealReportPage")).AppealReportPage,
                                                }),
                                            },
                                            {
                                                path: ":id",
                                                loader: requirePermission(
                                                    Permissions.documentsView,
                                                    Permissions.appealsView,
                                                    Permissions.appealsManage,
                                                ),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/appeals/pages/AppealPage")).AppealPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "case-files",
                                        children: [
                                            {
                                                index: true,
                                                loader: requirePermission(Permissions.documentsView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/casefiles/pages/CaseFilesPage")).CaseFilesPage,
                                                }),
                                            },
                                            {
                                                path: "new",
                                                loader: requirePermission(Permissions.documentsCaseFiles),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/casefiles/pages/CaseFileEditorPage"))
                                                        .CaseFileEditorPage,
                                                }),
                                            },
                                            {
                                                path: "long-term",
                                                loader: requirePermission(Permissions.documentsCaseFiles, Permissions.documentsDestroy),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/casefiles/pages/LongTermPage")).LongTermPage,
                                                }),
                                            },
                                            {
                                                path: "acts",
                                                loader: requirePermission(Permissions.documentsCaseFiles, Permissions.documentsDestroy),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/casefiles/pages/DestructionActsPage"))
                                                        .DestructionActsPage,
                                                }),
                                            },
                                            {
                                                path: "acts/new",
                                                loader: requirePermission(Permissions.documentsCaseFiles),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/casefiles/pages/DestructionActEditorPage"))
                                                        .DestructionActEditorPage,
                                                }),
                                            },
                                            {
                                                path: "acts/:id",
                                                loader: requirePermission(Permissions.documentsCaseFiles, Permissions.documentsDestroy),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/casefiles/pages/DestructionActPage"))
                                                        .DestructionActPage,
                                                }),
                                            },
                                            {
                                                path: ":id",
                                                loader: requirePermission(Permissions.documentsView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/casefiles/pages/CaseFilePage")).CaseFilePage,
                                                }),
                                            },
                                            {
                                                path: ":id/edit",
                                                loader: requirePermission(Permissions.documentsCaseFiles),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/casefiles/pages/CaseFileEditorPage"))
                                                        .CaseFileEditorPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "chats",
                                        loader: requirePermission(Permissions.chatsUse),
                                        children: [
                                            {
                                                // One page for the list and the open chat: switching chats keeps the list.
                                                path: ":chatId?",
                                                lazy: async () => ({
                                                    Component: (await import("@/features/chats/pages/ChatsPage")).ChatsPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        // The cabinet's own news: everyone reads them, news.manage writes them.
                                        path: "news",
                                        children: [
                                            {
                                                index: true,
                                                lazy: async () => ({
                                                    Component: (await import("@/features/news/pages/NewsPage")).NewsPage,
                                                }),
                                            },
                                            {
                                                path: "manage",
                                                loader: requirePermission(Permissions.newsManage),
                                                children: [
                                                    {
                                                        index: true,
                                                        lazy: async () => ({
                                                            Component: (await import("@/features/news/pages/NewsManagePage"))
                                                                .NewsManagePage,
                                                        }),
                                                    },
                                                    {
                                                        path: "new",
                                                        lazy: async () => ({
                                                            Component: (await import("@/features/news/pages/NewsEditorPage"))
                                                                .NewsEditorPage,
                                                        }),
                                                    },
                                                    {
                                                        path: ":id",
                                                        lazy: async () => ({
                                                            Component: (await import("@/features/news/pages/NewsEditorPage"))
                                                                .NewsEditorPage,
                                                        }),
                                                    },
                                                ],
                                            },
                                            {
                                                path: ":slug",
                                                lazy: async () => ({
                                                    Component: (await import("@/features/news/pages/ArticlePage")).ArticlePage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "signing",
                                        loader: requirePermission(Permissions.signingUse),
                                        children: [
                                            {
                                                index: true,
                                                lazy: async () => ({
                                                    Component: (await import("@/features/signing/pages/SigningPages")).SignFilesPage,
                                                }),
                                            },
                                            {
                                                path: "verify",
                                                lazy: async () => ({
                                                    Component: (await import("@/features/signing/pages/SigningPages")).VerifySignaturePage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "structure",
                                        loader: requirePermission(Permissions.structureView),
                                        children: [
                                            {
                                                index: true,
                                                lazy: async () => ({
                                                    Component: (await import("@/features/structure/pages/StructurePage")).StructurePage,
                                                }),
                                            },
                                            {
                                                path: ":id",
                                                lazy: async () => ({
                                                    Component: (await import("@/features/structure/pages/UnitPage")).UnitPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "integrations",
                                        loader: requirePermission(
                                            Permissions.integrationsUse,
                                            Permissions.integrationsManage,
                                            Permissions.usersManage,
                                        ),
                                        lazy: async () => ({
                                            Component: (await import("@/features/integrations/pages/IntegrationsPage")).IntegrationsPage,
                                        }),
                                    },
                                    {
                                        path: "requests",
                                        children: [
                                            {
                                                index: true,
                                                lazy: async () => ({
                                                    Component: (await import("@/features/tickets/pages/TicketsPage")).TicketsPage,
                                                }),
                                            },
                                            {
                                                path: "new",
                                                lazy: async () => ({
                                                    Component: (await import("@/features/tickets/pages/NewTicketPage")).NewTicketPage,
                                                }),
                                            },
                                            {
                                                path: ":id",
                                                lazy: async () => ({
                                                    Component: (await import("@/features/tickets/pages/TicketPage")).TicketPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "exchange",
                                        children: [
                                            {
                                                index: true,
                                                loader: requireMember,
                                                lazy: async () => ({
                                                    Component: (await import("@/features/exchange/pages/ExchangePage")).ExchangePage,
                                                }),
                                            },
                                            {
                                                path: ":id",
                                                loader: requireMember,
                                                lazy: async () => ({
                                                    Component: (await import("@/features/exchange/pages/JobPage")).JobPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "notifications",
                                        lazy: async () => ({
                                            Component: (await import("@/features/notifications/pages/NotificationsPage")).NotificationsPage,
                                        }),
                                    },
                                    {
                                        path: "notifications/open/:id",
                                        lazy: async () => ({
                                            Component: (await import("@/features/notifications/pages/OpenNotificationPage"))
                                                .OpenNotificationPage,
                                        }),
                                    },
                                    {
                                        path: "profile",
                                        children: [
                                            {
                                                index: true,
                                                lazy: async () => ({
                                                    Component: (await import("@/features/profile/pages/ProfilePage")).ProfilePage,
                                                }),
                                            },
                                            {
                                                path: "notifications",
                                                lazy: async () => ({
                                                    Component: (await import("@/features/profile/pages/NotificationSettingsPage"))
                                                        .NotificationSettingsPage,
                                                }),
                                            },
                                            {
                                                path: "security",
                                                lazy: async () => ({
                                                    Component: (await import("@/features/profile/pages/SecurityPage")).SecurityPage,
                                                }),
                                            },
                                        ],
                                    },
                                    {
                                        path: "admin",
                                        children: [
                                            {
                                                index: true,
                                                loader: requirePermission(...adminPermissions),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/AdminPage")).AdminPage,
                                                }),
                                            },
                                            {
                                                path: "users",
                                                loader: requirePermission(Permissions.usersView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UsersPage")).UsersPage,
                                                }),
                                            },
                                            {
                                                path: "users/new",
                                                loader: requirePermission(Permissions.usersManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UserEditorPage")).UserEditorPage,
                                                }),
                                            },
                                            {
                                                path: "users/import",
                                                loader: requirePermission(Permissions.usersImport, Permissions.usersExport),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UsersImportPage")).UsersImportPage,
                                                }),
                                            },
                                            {
                                                path: "users/:id",
                                                loader: requirePermission(Permissions.usersView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UserEditorPage")).UserEditorPage,
                                                }),
                                            },
                                            {
                                                path: "organizations",
                                                loader: requirePermission(Permissions.administrationAll),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/OrganizationsPage")).OrganizationsPage,
                                                }),
                                            },
                                            {
                                                path: "organizations/:code",
                                                loader: requirePermission(Permissions.administrationAll),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/OrganizationPage")).OrganizationPage,
                                                }),
                                            },
                                            {
                                                path: "sign-in-providers",
                                                loader: requirePermission(Permissions.administrationAll),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/SignInProvidersPage"))
                                                        .SignInProvidersPage,
                                                }),
                                            },
                                            {
                                                path: "backups",
                                                loader: requirePermission(Permissions.administrationAll),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/BackupsPage")).BackupsPage,
                                                }),
                                            },
                                            {
                                                path: "maintenance",
                                                loader: requirePermission(Permissions.administrationAll),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/MaintenancePage")).MaintenancePage,
                                                }),
                                            },
                                            {
                                                path: "roles",
                                                loader: requirePermission(Permissions.rolesManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/RolesPage")).RolesPage,
                                                }),
                                            },
                                            {
                                                path: "roles/new",
                                                loader: requirePermission(Permissions.rolesManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/RoleEditorPage")).RoleEditorPage,
                                                }),
                                            },
                                            {
                                                path: "roles/:id",
                                                loader: requirePermission(Permissions.rolesManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/RoleEditorPage")).RoleEditorPage,
                                                }),
                                            },
                                            {
                                                path: "units",
                                                loader: requirePermission(Permissions.structureManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UnitsPage")).UnitsPage,
                                                }),
                                            },
                                            {
                                                path: "units/new",
                                                loader: requirePermission(Permissions.structureManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UnitEditorPage")).UnitEditorPage,
                                                }),
                                            },
                                            {
                                                path: "units/:id",
                                                loader: requirePermission(Permissions.structureManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UnitEditorPage")).UnitEditorPage,
                                                }),
                                            },
                                            {
                                                path: "unit-types",
                                                loader: requirePermission(Permissions.structureManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UnitTypesPage")).UnitTypesPage,
                                                }),
                                            },
                                            {
                                                path: "unit-types/new",
                                                loader: requirePermission(Permissions.structureManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UnitTypeEditorPage"))
                                                        .UnitTypeEditorPage,
                                                }),
                                            },
                                            {
                                                path: "unit-types/:id",
                                                loader: requirePermission(Permissions.structureManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/UnitTypeEditorPage"))
                                                        .UnitTypeEditorPage,
                                                }),
                                            },
                                            {
                                                path: "document-types",
                                                loader: requirePermission(Permissions.documentsTypes),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentTypesPage"))
                                                        .DocumentTypesPage,
                                                }),
                                            },
                                            {
                                                path: "document-types/new",
                                                loader: requirePermission(Permissions.documentsTypes),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentTypeEditorPage"))
                                                        .DocumentTypeEditorPage,
                                                }),
                                            },
                                            {
                                                path: "document-types/packs",
                                                loader: requirePermission(Permissions.documentsTypes),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentPacksPage"))
                                                        .DocumentPacksPage,
                                                }),
                                            },
                                            {
                                                path: "document-types/letterheads",
                                                loader: requirePermission(Permissions.documentsTypes),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/LetterheadsPage")).LetterheadsPage,
                                                }),
                                            },
                                            {
                                                path: "document-types/letterheads/new",
                                                loader: requirePermission(Permissions.documentsTypes),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/LetterheadEditorPage"))
                                                        .LetterheadEditorPage,
                                                }),
                                            },
                                            {
                                                path: "document-types/letterheads/:id",
                                                loader: requirePermission(Permissions.documentsTypes),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/LetterheadEditorPage"))
                                                        .LetterheadEditorPage,
                                                }),
                                            },
                                            {
                                                path: "document-types/:id",
                                                loader: requirePermission(Permissions.documentsTypes),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/DocumentTypeEditorPage"))
                                                        .DocumentTypeEditorPage,
                                                }),
                                            },
                                            {
                                                path: "registration-journals",
                                                loader: requirePermission(Permissions.documentsJournals),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/JournalsAdminPage"))
                                                        .JournalsAdminPage,
                                                }),
                                            },
                                            {
                                                path: "registration-journals/new",
                                                loader: requirePermission(Permissions.documentsJournals),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/JournalEditorPage"))
                                                        .JournalEditorPage,
                                                }),
                                            },
                                            {
                                                path: "registration-journals/:id",
                                                loader: requirePermission(Permissions.documentsJournals),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/documents/pages/JournalEditorPage"))
                                                        .JournalEditorPage,
                                                }),
                                            },
                                            {
                                                path: "appeal-topics",
                                                loader: requirePermission(Permissions.appealsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/appeals/pages/AppealTopicsPage")).AppealTopicsPage,
                                                }),
                                            },
                                            {
                                                path: "non-working-days",
                                                loader: requirePermission(Permissions.appealsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/appeals/pages/NonWorkingDaysPage"))
                                                        .NonWorkingDaysPage,
                                                }),
                                            },
                                            {
                                                path: "requests",
                                                loader: requirePermission(Permissions.ticketsManage),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/tickets/pages/TicketsAdminPage")).TicketsAdminPage,
                                                }),
                                            },
                                            {
                                                path: "audit",
                                                loader: requirePermission(Permissions.auditView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/AuditPage")).AuditPage,
                                                }),
                                            },
                                            {
                                                path: "audit/:trail/:id",
                                                loader: requirePermission(Permissions.auditView),
                                                lazy: async () => ({
                                                    Component: (await import("@/features/admin/pages/AuditEventPage")).AuditEventPage,
                                                }),
                                            },
                                        ],
                                    },
                                    { path: "*", Component: NotFoundPage },
                                ],
                            },
                        ],
                    },
                ],
            },
            {
                Component: SignedInOutlet,
                children: [
                    {
                        // The manual: a page of the cabinet for signed-in users with a layout of its own (no menu of the cabinet).
                        path: "help",
                        loader: requireReadyUser,
                        lazy: async () => ({ Component: (await import("@/features/help/components/HelpLayout")).HelpLayout }),
                        children: [
                            {
                                index: true,
                                lazy: async () => ({ Component: (await import("@/features/help/pages/HelpHomePage")).HelpHomePage }),
                            },
                            {
                                path: ":topicId",
                                lazy: async () => ({ Component: (await import("@/features/help/pages/HelpTopicPage")).HelpTopicPage }),
                            },
                        ],
                    },
                ],
            },
        ],
    },
];

// The address bar shows only the section of a page, never an identifier (the router keeps the real address).
showSectionsOnly(routes, organizationBase);

/**
 * The router of the application. An organization's pages live under /o/{code}/ (the default organization at the root).
 */
export const router = createBrowserRouter(routes, { basename: organizationBase || "/" });
