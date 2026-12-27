import { useLingui } from "@lingui/react/macro";
import type { CounterpartyRefDto } from "@/shared/api/schema";
import type { CaptureReading } from "@/features/documents/hooks/useCapture";
import { valuesOf } from "@/features/documents/lib/capture";
import { CaptureProposal } from "./CaptureProposal";
import { CounterpartyCodeNote } from "./CounterpartyCodeNote";
import styles from "./Capture.module.css";

/**
 * Props of {@link CounterpartyProposal}.
 */
export interface CounterpartyProposalProps {
    /** What was read from the file. */
    readonly reading: CaptureReading;
    /** The counterparties the document has. */
    readonly counterparties: readonly CounterpartyRefDto[];
    /** Adds a counterparty of the directory. */
    readonly onTake: (counterparty: CounterpartyRefDto) => void;
}

/**
 * The counterparty the file names. A document takes only one of the directory, so a name the directory does not have is
 * told and cannot be taken.
 * @param props The props.
 * @returns The proposal, or nothing.
 */
export function CounterpartyProposal({ reading, counterparties, onTake }: CounterpartyProposalProps) {
    const { t } = useLingui();
    const found = valuesOf(reading.capture, "Counterparty");
    const best = found[0];
    const added = found.find((value) => counterparties.some((item) => item.id === value.counterpartyId));
    if (added) {
        return null;
    }

    const isEmpty = counterparties.length === 0;
    if (best && best.counterpartyId === null && isEmpty) {
        const name = best.display;
        return <p className={styles.note}>{t`У файлі: ${name}. У довіднику контрагентів такої назви не знайдено.`}</p>;
    }

    return (
        <>
            <CaptureProposal
                reading={reading}
                slot="counterparty"
                field="Counterparty"
                label={t`Контрагент`}
                current={counterparties[0]?.name ?? ""}
                textOf={(value) => (value.counterpartyId === null ? null : value.value)}
                onTake={(name, { counterpartyId }) => {
                    if (counterpartyId !== null) {
                        onTake({ id: counterpartyId, name });
                    }
                }}
            />
            {isEmpty && <CounterpartyCodeNote reading={reading} />}
        </>
    );
}
