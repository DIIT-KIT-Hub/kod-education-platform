import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft, BookOpen, Menu, Search } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { Link, Outlet, useLocation, useNavigate } from "react-router";
import { lastPage } from "@/shared/lib/lastPage";
import { hasPermission, useCurrentUser } from "@/shared/session/session";
import { BrandMark } from "@/shared/ui/Brand";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { helpPermissionsQuery } from "@/features/help/api/helpApi";
import { HelpDrawer } from "./HelpDrawer";
import styles from "./HelpLayout.module.css";
import { HelpNav } from "./HelpNav";
import { HelpSearch } from "./HelpSearch";
import { SearchKey } from "./SearchKey";
import { ManualContext } from "@/features/help/hooks/manualContext";

/**
 * The manual as a site of its own inside the cabinet: its own header (search, back to the cabinet), the chapters on the
 * left (in a drawer below 1024px) and one page at a time. Only signed-in users reach it (the route guard), and the locks
 * tell what the reader may not use.
 * @returns The layout.
 */
export function HelpLayout() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const navigate = useNavigate();
    const location = useLocation();
    const permissions = useQuery(helpPermissionsQuery);
    // The page the drawer was opened on: any navigation closes it.
    const [menu, setMenu] = useState<string | null>(null);
    const [searching, setSearching] = useState(false);
    const opener = useRef<HTMLButtonElement | null>(null);
    const main = useRef<HTMLElement>(null);
    const shownPath = useRef(location.pathname);
    const menuOpen = menu === location.pathname;

    const permissionTitles = new Map((permissions.data ?? []).map((permission) => [permission.code, permission.title || permission.code]));
    const manual = { permissionTitles, has: (permission: string) => hasPermission(user, permission) };

    // Ctrl + K (⌘ + K) opens the search from anywhere in the manual. A single character would get in the way of speech
    // input and of the browser's own keys (WCAG 2.1.4). A layout without Latin letters gives a letter of its own («л» in the
    // Ukrainian one), so there the place of the key decides.
    useEffect(() => {
        function onKey(event: KeyboardEvent): void {
            const key = event.key.toLowerCase();
            const isK = key === "k" || (event.code === "KeyK" && !/^[a-z]$/.test(key));
            if (isK && (event.ctrlKey || event.metaKey)) {
                event.preventDefault();
                setSearching(true);
            }
        }

        window.addEventListener("keydown", onKey);
        return () => window.removeEventListener("keydown", onKey);
    }, []);

    // Another page takes the focus to its title (WCAG 2.4.3), as in the cabinet's own layout; a link to a section moves it
    // on to that section once the text is there (HelpTopicPage).
    useEffect(() => {
        if (shownPath.current !== location.pathname) {
            shownPath.current = location.pathname;
            (main.current?.querySelector<HTMLElement>("h1[tabindex]") ?? main.current)?.focus({ preventScroll: true });
        }
    }, [location.pathname]);

    /**
     * Leaves the manual for the page of the cabinet the user came from.
     */
    function backToCabinet(): void {
        const page = lastPage();
        void navigate(page.path, { state: page.state });
    }

    /**
     * Forgets the closed drawer and gives the focus back to its button (Safari does not focus a clicked button, so the
     * dialog alone would not).
     */
    function closeMenu(): void {
        setMenu(null);
        opener.current?.focus();
        // The dialog reports its closing once more by its event: by then the focus may be on the next page.
        opener.current = null;
    }

    return (
        <ManualContext.Provider value={manual}>
            <div className={styles.layout}>
                <a className={styles.skip} href="#help-content">
                    {t`Перейти до тексту`}
                </a>
                <header className={styles.header}>
                    <div className={styles.headerStart}>
                        <Button
                            variant="ghost"
                            size="sm"
                            iconOnly
                            icon={Menu}
                            className={styles.menuButton}
                            onClick={(event) => {
                                opener.current = event.currentTarget;
                                setMenu(location.pathname);
                            }}
                            aria-haspopup="dialog"
                            aria-expanded={menuOpen}
                        >
                            {t`Зміст довідки`}
                        </Button>
                        <Link to="/help" className={styles.brand}>
                            <BrandMark compact />
                            <span className={styles.brandText}>
                                <strong>{t`КОД`}</strong>
                                <span>
                                    <Icon icon={BookOpen} size="sm" />
                                    {t`Довідка`}
                                </span>
                            </span>
                        </Link>
                    </div>
                    <button
                        type="button"
                        className={styles.searchButton}
                        aria-keyshortcuts="Control+K Meta+K"
                        onClick={() => setSearching(true)}
                    >
                        <Icon icon={Search} />
                        <span className={styles.searchText}>{t`Пошук у довідці…`}</span>
                        <SearchKey />
                    </button>
                    <div className={styles.headerEnd}>
                        <Button variant="secondary" size="sm" icon={ArrowLeft} onClick={backToCabinet}>
                            <span className={styles.backText}>{t`Повернутися до кабінету`}</span>
                        </Button>
                    </div>
                </header>
                <div className={styles.body}>
                    <div className={styles.column}>
                        <HelpNav />
                    </div>
                    <main id="help-content" ref={main} className={styles.main} tabIndex={-1}>
                        <Outlet context={{ openSearch: () => setSearching(true) }} />
                    </main>
                </div>
            </div>
            {menuOpen && <HelpDrawer onClose={closeMenu} />}
            <HelpSearch open={searching} onClose={() => setSearching(false)} />
        </ManualContext.Provider>
    );
}
