import { Plural, useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { DocumentPackDto } from "@/shared/api/schema";
import { formatDate } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonCards } from "@/shared/ui/Skeleton";
import { documentPacksQuery } from "@/features/documents/api/documentPacksApi";
import { DocumentPackDialog } from "@/features/documents/components/DocumentPackDialog";

/**
 * What the dialog is open for. The number begins a fresh choice every time.
 */
interface Opened {
    /** The pack. */
    readonly pack: DocumentPackDto;
    /** Which opening it is. */
    readonly turn: number;
}

/**
 * The ready-made packs of document types: what each holds, whether it was added, and the way to add it.
 * @returns The page.
 */
export function DocumentPacksPage() {
    const { t } = useLingui();
    const hub = useAdminCrumbs();
    const packs = useQuery(documentPacksQuery);
    const [open, setOpen] = useState(false);
    const [opened, setOpened] = useState<Opened | null>(null);

    /**
     * Opens the preview of a pack.
     * @param pack The pack.
     */
    function show(pack: DocumentPackDto): void {
        setOpened({ pack, turn: (opened?.turn ?? 0) + 1 });
        setOpen(true);
    }

    return (
        <>
            <PageHeader
                title={t`Готові набори`}
                subtitle={t`Види документів із полями, нумерацією та маршрутом, з яких зручно почати. Це не державні форми: після додавання змініть їх під свою організацію.`}
                breadcrumbs={[...hub, { text: t`Види документів`, to: "/admin/document-types" }, { text: t`Готові набори` }]}
            />
            {packs.isPending && <SkeletonCards count={2} variant="stats" />}
            {packs.data && (
                <div className={layout.stackLg}>
                    <div className={layout.cols}>
                        {packs.data.map((pack) => (
                            <PackCard key={pack.id} pack={pack} onOpen={() => show(pack)} />
                        ))}
                    </div>
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {t`Скасувати додавання набору одним кроком не можна. Непотрібний вид видаліть або зробіть неактивним на сторінці «Види документів».`}
                    </p>
                </div>
            )}
            {opened && <DocumentPackDialog key={opened.turn} pack={opened.pack} open={open} onClose={() => setOpen(false)} />}
        </>
    );
}

/**
 * Props of {@link PackCard}.
 */
interface PackCardProps {
    /** The pack. */
    readonly pack: DocumentPackDto;
    /** Opens its preview. */
    readonly onOpen: () => void;
}

/**
 * A pack: what it holds and when it was added.
 * @param props The props.
 * @returns The card.
 */
function PackCard({ pack, onOpen }: PackCardProps) {
    const { t } = useLingui();
    const { installation } = pack;
    const name = insideQuotes(pack.name);
    const count = pack.types.length;
    return (
        <Card title={pack.name} subtitle={pack.description}>
            <div className={layout.stack}>
                <div className={layout.cluster}>
                    <Badge tone="outline">
                        <Plural value={count} one="# вид" few="# види" many="# видів" other="# виду" />
                    </Badge>
                    {installation && <Badge>{t`Додано ${formatDate(installation.installedAt)}`}</Badge>}
                </div>
                <p className={layout.textSm}>{pack.types.join(", ")}</p>
                {installation && (
                    <p className={[layout.textSm, layout.muted].join(" ")}>{t`Хто додав: ${installation.installedBy}`}</p>
                )}
                <div>
                    <Button variant={installation ? "secondary" : "primary"} onClick={onOpen}>
                        {t`Переглянути набір «${name}»`}
                    </Button>
                </div>
            </div>
        </Card>
    );
}
