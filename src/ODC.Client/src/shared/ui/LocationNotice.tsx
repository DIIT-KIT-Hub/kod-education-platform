import { useLingui } from "@lingui/react/macro";
import { mayTellLocation } from "@/shared/lib/attachments";
import layout from "@/shared/styles/layout.module.css";

/**
 * Warns that some of the chosen files may tell where they were taken; nothing for files that cannot.
 * @param props The chosen files.
 * @returns The warning.
 */
export function LocationNotice({ files }: { readonly files: readonly File[] }) {
    const { t } = useLingui();
    if (!files.some(mayTellLocation)) {
        return null;
    }

    return (
        <p className={[layout.textSm, layout.muted].join(" ")} role="status">
            {t`Фото HEIC і відео надсилаються без змін: у них може бути записано місце зйомки.`}
        </p>
    );
}
