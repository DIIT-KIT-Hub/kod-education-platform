import { isApple } from "@/shared/lib/platform";
import styles from "./HelpLayout.module.css";

/**
 * The keys that open the search, as this computer names them; nothing on a phone and where fingers point. Assistive
 * technology reads them from `aria-keyshortcuts` of the button.
 * @returns The keys.
 */
export function SearchKey() {
    return (
        <kbd className={styles.searchKey} aria-hidden="true">
            {isApple() ? "⌘ K" : "Ctrl K"}
        </kbd>
    );
}
