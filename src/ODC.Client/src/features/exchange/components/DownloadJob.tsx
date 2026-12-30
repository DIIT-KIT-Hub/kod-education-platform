import { useLingui } from "@lingui/react/macro";
import { Download } from "lucide-react";
import type { JobDto } from "@/shared/api/schema";
import { useJobActions } from "@/shared/exchange/useJobActions";
import { Button } from "@/shared/ui/Button";

/**
 * Takes the finished file of an export.
 * @param props The export.
 * @returns The button.
 */
export function DownloadJob({ job }: { readonly job: JobDto }) {
    const { t } = useLingui();
    const { running, download } = useJobActions(job);
    return (
        <Button variant="secondary" icon={Download} busy={running === "download"} onClick={() => void download()}>
            {t`Завантажити`}
        </Button>
    );
}
