import { useLingui } from "@lingui/react/macro";
import type { SpreadsheetFormat } from "@/shared/api/schema";
import type { ButtonProps } from "@/shared/ui/Button";
import { exportUsers, type UserFilters } from "@/features/admin/api/adminApi";
import { DownloadButton, type DownloadMessages } from "./DownloadButton";

/** The formats of the export, in the order of the buttons. */
const formats: readonly SpreadsheetFormat[] = ["Xlsx", "Csv"];

/**
 * Props of {@link UserExportButtons}.
 */
export interface UserExportButtonsProps {
    /** The filters of the list, or nothing to export everyone. */
    readonly filters?: UserFilters | undefined;
    /** The size of the buttons. */
    readonly size?: ButtonProps["size"];
    /** Whether the buttons say that they export (outside a card about the export). */
    readonly named?: boolean;
}

/**
 * The XLSX and CSV export buttons of the user list: each reports the start and the end of the export with toasts.
 * @param props The props.
 * @returns The buttons.
 */
export function UserExportButtons({ filters, size, named = false }: UserExportButtonsProps) {
    const { t } = useLingui();
    const messages: DownloadMessages = {
        started: t`Експорт користувачів розпочато. Файл завантажиться, щойно буде готовий.`,
        done: (fileName) => t`Експорт завершено: файл ${fileName} завантажено.`,
        failed: t`Не вдалося експортувати користувачів. Спробуйте ще раз.`,
    };

    return formats.map((format) => (
        <DownloadButton
            key={format}
            download={(fileName) => exportUsers(filters, format, fileName)}
            fileName={`users.${format.toLowerCase()}`}
            messages={messages}
            variant="secondary"
            size={size}
        >
            {named ? t`Експорт ${format.toUpperCase()}` : format.toUpperCase()}
        </DownloadButton>
    ));
}
