import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ChevronLeft, Menu, X } from "lucide-react";
import { useEffect, useRef, useState, type FocusEvent, type MouseEvent, type TransitionEvent } from "react";
import { Link, Outlet, useLocation } from "react-router";
import { dealPlacesQuery } from "@/shared/api/dealRooms";
import { useUnseenJobs } from "@/shared/exchange/useJob";
import { rememberPage } from "@/shared/lib/lastPage";
import { toggleSidebar, useSidebarCollapsed } from "@/shared/lib/preferences";
import { ChatSync, useUnreadChats } from "@/features/chats/components/ChatSync";
import { NotificationPanel, NotificationTrigger } from "@/features/notifications/components/NotificationPanel";
import { NotificationSync } from "@/features/notifications/components/NotificationSync";
import { MaintenanceBanner } from "@/shared/maintenance";
import { MaintenanceLive } from "@/shared/maintenance/MaintenanceLive";
import { Duties, hasPermission, Permissions, useAuthContext, useCurrentUser, type CurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { BrandMark, ProductName } from "@/shared/ui/Brand";
import { Button } from "@/shared/ui/Button";
import styles from "./AppShell.module.css";
import { navigationFor } from "./navigation";
import { NavGroups } from "./NavGroups";
import { NavLinks } from "./NavLinks";
import { OrganizationSwitcher } from "./OrganizationSwitcher";
import { UserMenu } from "./UserMenu";

/**
 * A tooltip of the collapsed sidebar.
 */
interface RailTip {
    /** The name. */
    readonly text: string;
    /** The row it stands beside. */
    readonly row: HTMLElement;
    /** Its place in the viewport. */
    readonly left: number;
    /** Its middle in the viewport. */
    readonly top: number;
}

/**
 * Places a tooltip of the rail beside its row.
 * @param row The row.
 * @param text The name.
 * @returns The tooltip.
 */
function tipBeside(row: HTMLElement, text: string): RailTip {
    const box = row.getBoundingClientRect();
    return { text, row, left: box.right + 12, top: box.top + box.height / 2 };
}

/**
 * Adds the deals to the person's work once they are in a deal room: the server names no such duty, and a guest holds no
 * permission that tells of it. Whoever manages deals sees the menu entry anyway, so nothing is asked for them.
 * @param user The person.
 * @param duties The work the server names.
 * @returns The work, the deals among it.
 */
function useDealDuty(user: CurrentUser, duties: string[]): string[] {
    const hasRooms = useQuery({
        ...dealPlacesQuery,
        enabled: !hasPermission(user, Permissions.dealsManage),
        select: (rooms) => rooms.length > 0,
        // Only the menu asks: a failure leaves the entry out and is no news to the person.
        meta: { loadErrors: "quiet" },
    });
    return hasRooms.data ? [...duties, Duties.deals] : duties;
}

/**
 * The layout of the signed-in pages. Mobile-first: phones and tablets get a top bar whose burger opens the menu as a
 * drawer (there is no bar at the bottom), desktops (1024px+) a sidebar that collapses to an icon rail. The menu is the
 * same everywhere and folds into sections (one open at a time); the bell opens the notification panel.
 * @returns The layout.
 */
export function AppShell() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const { duties, organization } = useAuthContext();
    const navigation = navigationFor(user, useDealDuty(user, duties), organization?.access === "Guest");
    const canChat = hasPermission(user, Permissions.chatsUse);
    const hasFiles = navigation.groups.some((group) => group.items.some((item) => item.to === "/exchange"));
    const counts = { "/chats": useUnreadChats(canChat), "/exchange": useUnseenJobs(hasFiles) };
    const collapsed = useSidebarCollapsed();
    const drawer = useRef<HTMLDivElement>(null);
    const [tip, setTip] = useState<RailTip | null>(null);
    const location = useLocation();
    const main = useRef<HTMLElement>(null);
    const shownPath = useRef(location.pathname);

    // The manual has its own layout; its "back to the cabinet" button returns to the page the user left (with the
    // filters of a list, which live in the history state).
    useEffect(() => {
        rememberPage({ path: location.pathname + location.search + location.hash, state: location.state });
    }, [location]);

    // A new page takes the focus to its content (WCAG 2.4.3), so a keyboard or screen reader user goes on from the
    // page's start instead of the menu link they used; a field the page focused itself keeps it. A change of the view
    // of a list (search, filters, paging: the history state) is no new page.
    useEffect(() => {
        if (shownPath.current === location.pathname) {
            return;
        }

        shownPath.current = location.pathname;
        const content = main.current;
        if (content && !content.contains(document.activeElement)) {
            content.focus({ preventScroll: true });
        }
    }, [location.pathname]);

    /**
     * Shows the name of a menu entry next to its icon while the sidebar is a rail. The tooltip is fixed to the viewport,
     * so the scrollable sidebar never clips it.
     * @param event The pointer or focus event of the link.
     * @param text The name.
     */
    function hint(event: MouseEvent<HTMLElement> | FocusEvent<HTMLElement>, text: string): void {
        if (!collapsed || !window.matchMedia("(min-width: 1024px)").matches) {
            return;
        }

        setTip(tipBeside(event.currentTarget, text));
    }

    /**
     * Puts the tooltip beside its row again once a section finished folding: the rows below it have moved under the pointer.
     * @param event The end of a transition in the sidebar.
     */
    function follow(event: TransitionEvent<HTMLElement>): void {
        if (event.propertyName === "grid-template-rows") {
            setTip((shown) => shown && tipBeside(shown.row, shown.text));
        }
    }

    return (
        <>
            <a
                className={styles.skip}
                href="#main"
                onClick={(event) => {
                    // Followed as a link, it would add a history entry without a state: a list would lose its filters.
                    event.preventDefault();
                    main.current?.focus();
                }}
            >
                {t`Перейти до змісту`}
            </a>

            <div className={styles.shell}>
                <aside
                    id="app-sidebar"
                    className={styles.sidebar}
                    aria-label={t`Головне меню`}
                    onMouseLeave={() => setTip(null)}
                    onBlur={() => setTip(null)}
                    onScroll={() => setTip(null)}
                    onTransitionEnd={follow}
                >
                    <div className={styles.sidebarInner}>
                        <Link className={styles.brand} to="/">
                            <BrandMark className={styles.brandMark} />
                            <span className={styles.brandText}>
                                <strong>{t`КОД`}</strong>
                                <small>
                                    <ProductName />
                                </small>
                            </span>
                        </Link>
                        <nav className={styles.nav}>
                            <NavLinks
                                items={[navigation.home]}
                                linkClassName={styles.navLink}
                                activeClassName={styles.active}
                                onHint={hint}
                                onNavigate={() => setTip(null)}
                            />
                            <NotificationTrigger
                                variant="menu"
                                className={[styles.navLink, location.pathname === "/notifications" && styles.active]
                                    .filter(Boolean)
                                    .join(" ")}
                                countClassName={styles.count}
                                onHint={hint}
                            />
                            <NavGroups groups={navigation.groups} counts={counts} onHint={hint} onNavigate={() => setTip(null)} />
                        </nav>
                        <div className={styles.sidebarFooter}>
                            <UserMenu />
                        </div>
                    </div>
                </aside>

                {/* Collapses the desktop sidebar to an icon rail; outside the aside so its scroll area does not clip the button. */}
                <button
                    type="button"
                    className={styles.sidebarToggle}
                    aria-controls="app-sidebar"
                    aria-expanded={!collapsed}
                    aria-label={collapsed ? t`Розгорнути меню` : t`Згорнути меню`}
                    title={collapsed ? t`Розгорнути меню` : t`Згорнути меню`}
                    onClick={() => {
                        setTip(null);
                        toggleSidebar();
                    }}
                >
                    <ChevronLeft aria-hidden="true" />
                </button>

                <header className={styles.topbar}>
                    <div className={styles.topbarStart}>
                        {/* The burger: the only way to the menu below 1024 px. The dot tells of unread chats and of new
                            files, which the folded menu would hide. */}
                        <span className={styles.menuButton} data-unread={Object.values(counts).some((count) => count > 0) ? "" : undefined}>
                            <Button variant="ghost" iconOnly icon={Menu} popoverTarget="app-drawer">
                                {t`Меню`}
                            </Button>
                        </span>
                        <Link className={styles.brand} to="/">
                            <BrandMark compact className={styles.brandMark} />
                            <strong>{t`КОД`}</strong>
                        </Link>
                    </div>
                    <NotificationTrigger variant="icon" />
                </header>

                <div id="app-drawer" ref={drawer} className={styles.drawer} popover="auto" data-drawer="">
                    <div className={styles.drawerHeader}>
                        <span className={layout.strong}>{t`Меню`}</span>
                        <Button variant="ghost" iconOnly icon={X} popoverTarget="app-drawer" popoverTargetAction="hide">
                            {t`Закрити меню`}
                        </Button>
                    </div>
                    <nav className={styles.nav} aria-label={t`Меню`}>
                        <NavLinks
                            items={[navigation.home]}
                            linkClassName={styles.navLink}
                            activeClassName={styles.active}
                            onNavigate={() => drawer.current?.hidePopover()}
                        />
                        <NavGroups groups={navigation.groups} counts={counts} onNavigate={() => drawer.current?.hidePopover()} />
                    </nav>
                    <div className={styles.drawerFooter}>
                        <UserMenu onNavigate={() => drawer.current?.hidePopover()} />
                    </div>
                </div>

                {/* Inside the shell: next to the sidebar it reads the sidebar's current width. */}
                <NotificationPanel />

                <main id="main" ref={main} className={styles.main} tabIndex={-1}>
                    <div className={styles.page}>
                        <MaintenanceBanner />
                        <OrganizationSwitcher />
                        <Outlet />
                    </div>
                </main>
            </div>

            <MaintenanceLive />
            {canChat && <ChatSync />}
            <NotificationSync />

            {tip && (
                <div className={styles.railTip} data-screen-only="" style={{ left: tip.left, top: tip.top }} aria-hidden="true">
                    {tip.text}
                </div>
            )}
        </>
    );
}
