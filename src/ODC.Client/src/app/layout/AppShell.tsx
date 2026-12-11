import { useLingui } from "@lingui/react/macro";
import { ChevronLeft, Menu, X } from "lucide-react";
import { useEffect, useRef, useState, type FocusEvent, type MouseEvent } from "react";
import { Link, Outlet, useLocation } from "react-router";
import { rememberPage } from "@/shared/lib/lastPage";
import { toggleSidebar, useSidebarCollapsed } from "@/shared/lib/preferences";
import { ChatSync, useUnreadChats } from "@/features/chats/components/ChatSync";
import { NotificationPanel, NotificationTrigger } from "@/features/notifications/components/NotificationPanel";
import { NotificationSync } from "@/features/notifications/components/NotificationSync";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { BrandMark, ProductName } from "@/shared/ui/Brand";
import { Button } from "@/shared/ui/Button";
import { ThemeToggle } from "@/shared/ui/ThemeToggle";
import styles from "./AppShell.module.css";
import { navigationFor } from "./navigation";
import { NavGroups } from "./NavGroups";
import { NavLinks } from "./NavLinks";
import { OrganizationSwitcher } from "./OrganizationSwitcher";
import { UserMenu } from "./UserMenu";

/**
 * How long the sidebar moves (`--_sidebar-transition` in the module).
 */
const sidebarMove = 320;

/**
 * The easing of the move (`--ds-ease-in-out`).
 */
const sidebarEase = "cubic-bezier(0.65, 0, 0.35, 1)";

/**
 * Collapses or expands the desktop sidebar with transforms only (FLIP): the panel slides (CSS, `translate`), the page
 * takes its new width at once — one layout — and slides from where it was to where it is (Web Animations, on the
 * compositor). The rail's layout switches while the panel is narrow: after a collapse, before an expansion.
 *
 * The end is the end of the moves themselves, never a timer of their length: a transition and an animation begin at the
 * next frame, and the first frame after the click carries the page's new layout, which on a full page takes tens of
 * milliseconds. A timer of 320 ms switched the rail's layout while the panel still had a fifth of its way to go — the
 * entries jumped to the rail's column and the labels vanished in a panel some 20 px too wide, which then closed.
 * @param page The page inside the main area (null on a first render: it simply switches).
 */
function moveSidebar(page: HTMLElement | null): void {
    const root = document.documentElement;
    if (!page || !window.matchMedia("(min-width: 1024px)").matches) {
        toggleSidebar();
        return;
    }

    if (root.hasAttribute("data-sidebar-moving")) {
        return;
    }

    const collapsing = root.getAttribute("data-sidebar") !== "collapsed";
    const before = page.getBoundingClientRect().left;
    root.setAttribute("data-sidebar-moving", collapsing ? "collapse" : "expand");
    if (!collapsing) {
        toggleSidebar();
    }

    const after = page.getBoundingClientRect().left;
    const slide = page.animate([{ transform: `translateX(${before - after}px)` }, { transform: "none" }], {
        duration: sidebarMove,
        easing: sidebarEase,
    });
    // The style was computed above, so the panel's, its content's and the toggle's transitions exist by now.
    const moves = [slide, ...("getAnimations" in document ? document.getAnimations().filter(isSidebarSlide) : [])];
    void Promise.race([Promise.allSettled(moves.map((move) => move.finished)), stalled(sidebarMove * 4)]).then(() => {
        if (collapsing) {
            toggleSidebar();
        }

        // The move ends two frames later: the rail's layout and React's render of it (a microtask later) land while
        // the sections' transitions are still off, so no list slides open under the finished rail.
        requestAnimationFrame(() => requestAnimationFrame(() => root.removeAttribute("data-sidebar-moving")));
    });
}

/**
 * Tells whether an animation is one of the sidebar's slides: a CSS transition of `translate` (the panel, its content
 * and the toggle move by it; nothing else on the page transitions that property).
 * @param animation An animation of the document.
 * @returns Whether it moves the sidebar.
 */
function isSidebarSlide(animation: Animation): boolean {
    return typeof CSSTransition === "function" && animation instanceof CSSTransition && animation.transitionProperty === "translate";
}

/**
 * Resolves after a time: the last resort of a move whose animations never finish (a tab hidden meanwhile pauses
 * nothing, but a browser may drop them), so the sidebar never stays half switched.
 * @param milliseconds How long.
 * @returns The promise.
 */
function stalled(milliseconds: number): Promise<void> {
    return new Promise((resolve) => setTimeout(resolve, milliseconds));
}

/**
 * A tooltip of the collapsed sidebar.
 */
interface RailTip {
    readonly text: string;
    readonly left: number;
    readonly top: number;
}

/**
 * The layout of the signed-in pages. Mobile-first: phones get a top bar and a bottom tab bar, tablets a top bar and a
 * drawer, desktops (1024px+) a sidebar that collapses to an icon rail. The menu folds into sections (one open at a
 * time); the bell opens the notification panel.
 * @returns The layout.
 */
export function AppShell() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const navigation = navigationFor(user);
    const canChat = hasPermission(user, Permissions.chatsUse);
    const counts = { "/chats": useUnreadChats(canChat) };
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

        const box = event.currentTarget.getBoundingClientRect();
        setTip({ text, left: box.right + 12, top: box.top + box.height / 2 });
    }

    return (
        <>
            <a className={styles.skip} href="#main">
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
                            <NotificationTrigger variant="menu" className={styles.navLink} countClassName={styles.count} onHint={hint} />
                            <NavGroups
                                groups={navigation.groups}
                                counts={counts}
                                rail={collapsed}
                                onHint={hint}
                                onNavigate={() => setTip(null)}
                            />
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
                    onClick={() => moveSidebar(main.current?.querySelector<HTMLElement>(`.${styles.page}`) ?? null)}
                >
                    <ChevronLeft aria-hidden="true" />
                </button>

                <header className={styles.topbar}>
                    <Link className={styles.brand} to="/">
                        <BrandMark compact className={styles.brandMark} />
                        <strong>{t`КОД`}</strong>
                    </Link>
                    <div className={layout.row}>
                        <NotificationTrigger variant="icon" />
                        <ThemeToggle />
                        <Button variant="ghost" size="sm" iconOnly icon={Menu} popoverTarget="app-drawer">
                            {t`Меню`}
                        </Button>
                    </div>
                </header>

                <div id="app-drawer" ref={drawer} className={styles.drawer} popover="auto">
                    <div className={styles.drawerHeader}>
                        <span className={layout.strong}>{t`Меню`}</span>
                        <Button variant="ghost" size="sm" iconOnly icon={X} popoverTarget="app-drawer" popoverTargetAction="hide">
                            {t`Закрити меню`}
                        </Button>
                    </div>
                    <nav className={styles.nav}>
                        <NavLinks
                            items={[navigation.home]}
                            linkClassName={styles.navLink}
                            activeClassName={styles.active}
                            onNavigate={() => drawer.current?.hidePopover()}
                        />
                        <NavGroups groups={navigation.groups} counts={counts} onNavigate={() => drawer.current?.hidePopover()} />
                    </nav>
                    <div className={styles.drawerFooter}>
                        <UserMenu />
                    </div>
                </div>

                {/* Inside the shell: next to the sidebar it reads the sidebar's current width. */}
                <NotificationPanel />

                <main id="main" ref={main} className={styles.main} tabIndex={-1}>
                    <div className={styles.page}>
                        <OrganizationSwitcher />
                        <Outlet />
                    </div>
                </main>

                <nav className={styles.tabbar} aria-label={t`Швидка навігація`}>
                    <NavLinks
                        items={navigation.items.filter((item) => item.tabBar)}
                        limit={5}
                        counts={counts}
                        linkClassName={styles.tab}
                        activeClassName={styles.active}
                    />
                </nav>
            </div>

            {canChat && <ChatSync />}
            <NotificationSync />

            {tip && (
                <div className={styles.railTip} style={{ left: tip.left, top: tip.top }} aria-hidden="true">
                    {tip.text}
                </div>
            )}
        </>
    );
}
