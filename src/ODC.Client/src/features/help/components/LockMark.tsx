import { useLingui } from "@lingui/react/macro";
import { Lock } from "lucide-react";
import { Icon } from "@/shared/ui/Icon";
import { useManual } from "@/features/help/hooks/manualContext";

/**
 * Props of {@link LockMark}.
 */
interface LockMarkProps {
    /** Permissions of which one is needed; empty for everyone. */
    readonly permissions: readonly string[];
}

/**
 * A small lock beside a chapter or a page about something the reader has no permission for (it stays readable).
 * @param props The permissions.
 * @returns The lock, or nothing when the reader may use the feature.
 */
export function LockMark({ permissions }: LockMarkProps) {
    const { t } = useLingui();
    const { has } = useManual();
    if (permissions.length === 0 || permissions.some(has)) {
        return null;
    }

    return <Icon icon={Lock} size="sm" label={t`Потрібен дозвіл`} />;
}
