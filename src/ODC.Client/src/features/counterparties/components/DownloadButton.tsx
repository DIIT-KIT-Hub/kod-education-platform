import { useLingui } from "@lingui/react/macro";
import { Download } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import { downloadFile } from "@/shared/lib/download";
import { Button } from "@/shared/ui/Button";
import { toast } from "@/shared/ui/Toast";

/**
 * Props of {@link DownloadButton}.
 */
export interface DownloadButtonProps {
    /** The address of the file. */
    readonly url: string;
    /** The name to save under when the server gives none. */
    readonly fileName: string;
    /** The label. */
    readonly children: string;
}

/**
 * A button that downloads a file the server prepares: busy until it is saved, and a toast says how it ended.
 * @param props The props.
 * @returns The button.
 */
export function DownloadButton({ url, fileName, children }: DownloadButtonProps) {
    const { t } = useLingui();
    const [busy, setBusy] = useState(false);

    /**
     * Downloads the file.
     */
    async function run(): Promise<void> {
        setBusy(true);
        try {
            const name = await downloadFile(url, fileName);
            toast(t`Файл ${name} завантажено.`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося завантажити файл. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <Button variant="secondary" size="sm" icon={Download} busy={busy} onClick={() => void run()}>
            {children}
        </Button>
    );
}
