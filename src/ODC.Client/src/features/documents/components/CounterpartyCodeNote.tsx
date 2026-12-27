import { useLingui } from "@lingui/react/macro";
import type { CaptureReading } from "@/features/documents/hooks/useCapture";
import { valuesOf } from "@/features/documents/lib/capture";
import styles from "./Capture.module.css";

/**
 * Tells the code of a counterparty the file names and the directory does not have. A code fills no field, so there is
 * nothing to take.
 * @param props The reading.
 * @returns The line, or nothing.
 */
export function CounterpartyCodeNote({ reading }: { readonly reading: CaptureReading }) {
    const { t } = useLingui();
    const code = valuesOf(reading.capture, "CounterpartyCode")[0]?.display;
    return code ? <p className={styles.note}>{t`У файлі є код ${code}. У довіднику контрагентів його не знайдено.`}</p> : null;
}
