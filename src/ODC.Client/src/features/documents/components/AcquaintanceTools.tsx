import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { BellRing, Download, Lock, UserPlus } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { AcquaintanceSheetDto, RegisterFormat } from "@/shared/api/schema";
import { formatNumber } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { toast } from "@/shared/ui/Toast";
import { acquaintanceApi, type SheetFilters } from "@/features/documents/api/acquaintanceApi";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { stateOf } from "@/features/documents/lib/recipients";
import { AcquaintanceBar } from "./AcquaintanceBar";
import styles from "./AcquaintanceTools.module.css";
import { RoundBadges } from "./RoundBadges";

/** What is under way: its button is busy and the others wait. */
type Running = "remind" | "add" | "close" | RegisterFormat;

/** The formats, in the order of the buttons. */
const formats: readonly RegisterFormat[] = ["Xlsx", "Csv"];

/**
 * Props of {@link AcquaintanceTools}.
 */
export interface AcquaintanceToolsProps {
    /** The document. */
    readonly documentId: string;
    /** The sheet. */
    readonly sheet: AcquaintanceSheetDto;
    /** What the sheet shows. */
    readonly filters: SheetFilters;
    /** Called with other filters. */
    readonly onFilter: (filters: SheetFilters) => void;
}

/**
 * What stands above the sheet of a round on the screen: the numbers, the reminder, the new employees, the closing, the
 * filters and the export.
 * @param props The props.
 * @returns The card.
 */
export function AcquaintanceTools({ documentId, sheet, filters, onFilter }: AcquaintanceToolsProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [running, setRunning] = useState<Running | null>(null);
    const { round, units, remindedToday } = sheet;
    const open = round.state === "Open";
    const waiting = round.recipients - round.acknowledged;
    const newcomers = formatNumber(sheet.newEmployees);

    /**
     * Runs one action and tells how it ended.
     * @param action The action.
     * @param work What it does; it resolves with the words for the person.
     * @param problem The words for a failure without its own.
     */
    async function run(action: Running, work: () => Promise<string>, problem: string): Promise<void> {
        setRunning(action);
        try {
            toast(await work());
        } catch (failure) {
            toast(describeError(failure, problem), { tone: "error" });
        } finally {
            setRunning(null);
        }
    }

    /**
     * Changes the round, then reads the sheet again (after a refusal too: the round may have changed meanwhile). The buttons
     * wait until the sheet is up to date.
     * @param action The action.
     * @param call The change.
     * @param done The words once it is done.
     */
    async function change(action: Running, call: () => Promise<unknown>, done: string): Promise<void> {
        await run(
            action,
            async () => {
                try {
                    await call();
                } finally {
                    await refreshDocuments(queryClient);
                }

                return done;
            },
            t`Не вдалося виконати дію. Спробуйте ще раз.`,
        );
    }

    /**
     * Closes the round after a question.
     */
    async function close(): Promise<void> {
        const agreed = await confirm({
            title: t`Закрити ознайомлення?`,
            text: t`Хто ще не ознайомився, більше не матиме доступу до документа через це ознайомлення. Відкрити його знову не можна.`,
            confirmText: t`Закрити ознайомлення`,
            danger: true,
        });
        if (agreed) {
            await change("close", () => acquaintanceApi.close(documentId, round.id), t`Ознайомлення закрито`);
        }
    }

    return (
        <Card title={t`Хід ознайомлення`}>
            <div className={layout.stack}>
                <AcquaintanceBar acknowledged={round.acknowledged} recipients={round.recipients} />
                <div className={layout.cluster}>
                    <RoundBadges round={round} />
                </div>
                {open && (
                    <div className={layout.cluster}>
                        {waiting > 0 && (
                            <Button
                                variant="secondary"
                                size="sm"
                                icon={BellRing}
                                busy={running === "remind"}
                                disabled={running !== null || remindedToday}
                                onClick={() =>
                                    void change("remind", () => acquaintanceApi.remind(documentId, round.id), t`Нагадування надіслано`)
                                }
                            >
                                {t`Нагадати тим, хто не ознайомився`}
                            </Button>
                        )}
                        {sheet.newEmployees > 0 && (
                            <Button
                                variant="secondary"
                                size="sm"
                                icon={UserPlus}
                                busy={running === "add"}
                                disabled={running !== null}
                                onClick={() =>
                                    void change(
                                        "add",
                                        () => acquaintanceApi.addNewEmployees(documentId, round.id),
                                        t`Нових працівників додано до ознайомлення`,
                                    )
                                }
                            >
                                {t`Додати нових працівників: ${newcomers}`}
                            </Button>
                        )}
                        <Button
                            variant="dangerQuiet"
                            size="sm"
                            icon={Lock}
                            busy={running === "close"}
                            disabled={running !== null}
                            onClick={() => void close()}
                        >
                            {t`Закрити ознайомлення`}
                        </Button>
                    </div>
                )}
                {open && waiting > 0 && remindedToday && (
                    <p
                        className={[layout.textSm, layout.muted].join(" ")}
                    >{t`Сьогодні нагадування вже надіслано. Наступне можна надіслати завтра.`}</p>
                )}
                <div className={styles.filters}>
                    <Field label={t`Підрозділ`}>
                        {(control) => (
                            <Select
                                {...control}
                                value={filters.unitId ?? ""}
                                onChange={(unitId) => onFilter({ ...filters, unitId: unitId || undefined })}
                                options={[
                                    { value: "", label: t`Усі підрозділи` },
                                    ...units.map((unit) => ({
                                        value: unit.id,
                                        label: `${unit.name} (${formatNumber(unit.acknowledged)} / ${formatNumber(unit.recipients)})`,
                                    })),
                                ]}
                            />
                        )}
                    </Field>
                    <Field label={t`Статус`}>
                        {(control) => (
                            <Select
                                {...control}
                                value={filters.state ?? ""}
                                onChange={(state) => onFilter({ ...filters, state: stateOf(state) })}
                                options={[
                                    { value: "", label: t`Усі працівники` },
                                    { value: "Pending", label: t`Ще не ознайомилися` },
                                    { value: "Acknowledged", label: t`Ознайомилися` },
                                ]}
                            />
                        )}
                    </Field>
                </div>
                <div className={layout.cluster}>
                    {formats.map((format) => {
                        const name = format.toUpperCase();
                        return (
                            <Button
                                key={format}
                                variant="secondary"
                                size="sm"
                                icon={Download}
                                busy={running === format}
                                disabled={running !== null}
                                onClick={() =>
                                    void run(
                                        format,
                                        async () => {
                                            const fileName = await acquaintanceApi.exportSheet(documentId, round.id, filters, format);
                                            return t`Експорт завершено: файл ${fileName} завантажено.`;
                                        },
                                        t`Не вдалося експортувати лист ознайомлення. Спробуйте ще раз.`,
                                    )
                                }
                            >
                                {t`Експорт ${name}`}
                            </Button>
                        );
                    })}
                </div>
            </div>
        </Card>
    );
}
