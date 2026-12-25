import { Plural, useLingui } from "@lingui/react/macro";
import type { ContractTotalDto } from "@/shared/api/schema";
import { formatMoney } from "@/shared/contracts/contractTerms";
import styles from "./ContractTotals.module.css";

/**
 * The sums of every contract the filters leave, not of the shown page alone; each currency by itself, never converted.
 * @param props The totals.
 * @returns The line; nothing when no contract has an amount.
 */
export function ContractTotals({ totals }: { readonly totals: readonly ContractTotalDto[] }) {
    const { t } = useLingui();
    if (totals.length === 0) {
        return null;
    }

    return (
        <dl className={styles.totals} aria-label={t`Разом за валютами`}>
            {totals.map(({ currency, amount, count }) => (
                <div key={currency}>
                    <dt>
                        {currency} · <Plural value={count} one="# договір" few="# договори" many="# договорів" other="# договору" />
                    </dt>
                    <dd>{formatMoney(amount, currency)}</dd>
                </div>
            ))}
        </dl>
    );
}
