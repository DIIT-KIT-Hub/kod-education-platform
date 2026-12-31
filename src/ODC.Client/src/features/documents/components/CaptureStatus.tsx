import { useLingui } from "@lingui/react/macro";
import { FileSearch, LoaderCircle, RotateCw, ScanText } from "lucide-react";
import { ApiError, describeError } from "@/shared/api/problem";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import type { CaptureReading } from "@/features/documents/hooks/useCapture";
import { foundAnything } from "@/features/documents/lib/capture";
import styles from "./Capture.module.css";

/** The refusals about the file itself: the same file will be refused again, so nothing is offered to repeat. */
const aboutFile = new Set(["validation", "file_content_mismatch", "file_infected", "file_not_scannable"]);

/**
 * What became of the reading of the form's file, in a short line under it. It never stands in the way: the form is filled
 * by hand as before. The line is announced once when it changes, so the proposals under the fields say nothing themselves.
 * @param props The reading.
 * @returns The line with its button.
 */
export function CaptureStatus({ reading }: { readonly reading: CaptureReading }) {
    const { t } = useLingui();
    const { busy, capture, error } = reading;
    const code = error instanceof ApiError ? error.code : undefined;

    /**
     * Tells of a text that was read.
     * @param isTruncated Whether only its beginning was.
     * @returns The text.
     */
    function found(isTruncated: boolean): string {
        const told =
            capture && foundAnything(capture)
                ? t`У файлі знайдено дані для картки. Кабінет лише пропонує: перевірте значення під полями й візьміть потрібні.`
                : t`Даних для картки в тексті файлу не знайдено.`;
        return isTruncated ? `${told} ${t`Прочитано лише початок файлу.`}` : told;
    }

    /**
     * Tells of a reading that failed.
     * @param reason Why.
     * @returns The text; null when the reading is off in this cabinet.
     */
    function failure(reason: Error): string | null {
        if (code === "capture_off") {
            return null;
        }

        return aboutFile.has(code ?? "")
            ? describeError(reason, t`Не вдалося прочитати текст файлу. Заповніть поля вручну.`)
            : t`Зараз не вдалося прочитати дані з файлу. Заповніть поля вручну або спробуйте ще раз.`;
    }

    /**
     * The words of the line.
     * @returns The text, or null when there is nothing to say.
     */
    function line(): string | null {
        if (busy) {
            return busy === "reading"
                ? t`Читаємо файл… Можете заповнювати поля далі.`
                : t`Розпізнаємо скан… Це довше, ніж прочитати текст. Можете заповнювати поля далі.`;
        }

        if (error) {
            return failure(error);
        }

        if (!capture) {
            return null;
        }

        switch (capture.state) {
            case "NoText":
                return t`У файлі не знайдено тексту. Заповніть поля вручну.`;
            case "NeedsRecognition":
                return foundAnything(capture)
                    ? t`Це скан. Дещо знайдено без розпізнавання — дивіться під полями. Решту можна розпізнати.`
                    : t`Це скан: щоб знайти в ньому дані, його треба розпізнати.`;
            case "Unsupported":
                return t`Дані з файлів такого типу кабінет не читає. Заповніть поля вручну.`;
            case "Failed":
                return t`Не вдалося прочитати текст файлу. Заповніть поля вручну.`;
            default:
                return found(capture.isTruncated);
        }
    }

    const text = line();
    const canRetry = error !== null && code !== "capture_off" && !aboutFile.has(code ?? "");
    const canRecognize = busy === null && error === null && capture?.state === "NeedsRecognition";
    return (
        <div className={text ? styles.status : layout.visuallyHidden}>
            <div role="status" className={text ? styles.line : undefined}>
                {text && (
                    <>
                        <Icon icon={busy ? LoaderCircle : FileSearch} size="sm" spin={busy !== null} />
                        <span>{text}</span>
                    </>
                )}
            </div>
            {canRecognize && (
                <Button variant="secondary" icon={ScanText} onClick={reading.recognize}>
                    {t`Розпізнати скан`}
                </Button>
            )}
            {canRetry && (
                <Button variant="ghost" icon={RotateCw} onClick={reading.retry}>
                    {t`Спробувати ще раз`}
                </Button>
            )}
        </div>
    );
}
