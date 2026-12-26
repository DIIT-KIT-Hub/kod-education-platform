import { useLingui } from "@lingui/react/macro";
import type { AppealDto } from "@/shared/api/schema";
import { appealKindNames, appealOutcomeNames, appealWayNames } from "@/shared/i18n/display";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { PersonName } from "@/shared/ui/PersonName";
import { ApplicantLabel } from "./ApplicantLabel";
import styles from "./appeals.module.css";

/**
 * Props of the cards of an appeal.
 */
export interface AppealCardProps {
    /** The appeal. */
    readonly appeal: AppealDto;
}

/**
 * What an appeal is: how it came, who works on it and how the work ended.
 * @param props The props.
 * @returns The card.
 */
export function AppealFacts({ appeal }: AppealCardProps) {
    const { t } = useLingui();
    const { executor, forwardedNumber, isInTime } = appeal;
    const inTime = isInTime ? t`Вчасно` : t`Із запізненням`;
    const received = appeal.receivedAt ? formatDateTime(appeal.receivedAt) : formatDay(appeal.receivedOn);
    const letter = forwardedNumber ? t`№ ${forwardedNumber}` : null;
    return (
        <Card title={t`Відомості`}>
            <DescriptionList
                items={[
                    [t`Індекс`, <span className={layout.mono}>{appeal.index}</span>],
                    [t`Вид звернення`, t(appealKindNames[appeal.kind])],
                    [t({ message: "Тема", context: "appeal" }), appeal.topic?.name],
                    [t`Спосіб надходження`, t(appealWayNames[appeal.way])],
                    [t`Хто переслав`, appeal.forwardedBy && [appeal.forwardedBy, letter].filter(Boolean).join(", ")],
                    [t`Надійшло`, received],
                    [t`Зареєстровано`, [formatDay(appeal.registeredOn), appeal.registeredBy.fullName].filter(Boolean).join(", ")],
                    [t`Підрозділ реєстрації`, appeal.registrationUnit.name],
                    [t`Відповідальний підрозділ`, appeal.responsibleUnit.name],
                    [t`Виконавець`, executor && <PersonName name={executor.fullName} photoId={executor.photoId} />],
                    [t`Строк розгляду`, appeal.isUrgent ? formatDateTime(appeal.dueAt) : formatDay(appeal.dueOn)],
                    [t`Заявника повідомлено про продовження`, appeal.informedOn && formatDay(appeal.informedOn)],
                    [
                        t`Переслано`,
                        appeal.redirectedTo &&
                            [appeal.redirectedTo, appeal.redirectedOn && formatDay(appeal.redirectedOn)].filter(Boolean).join(", "),
                    ],
                    [t`Відповідь надано`, appeal.answeredOn && formatDay(appeal.answeredOn)],
                    [t`Дотримання строку`, isInTime === null ? null : inTime],
                    [t`Підсумок розгляду`, appeal.outcome && t(appealOutcomeNames[appeal.outcome])],
                    [t`Закрито`, appeal.closedAt && formatDateTime(appeal.closedAt)],
                ]}
            />
        </Card>
    );
}

/**
 * Who appealed and what about. Whoever may not see the applicant is told so; erased data are named as erased.
 * @param props The props.
 * @returns The card.
 */
export function AppealApplicant({ appeal }: AppealCardProps) {
    const { t } = useLingui();
    const { applicant, erasedAt } = appeal;
    const erased = erasedAt ? formatDateTime(erasedAt) : null;
    return (
        <Card
            title={t`Заявник`}
            subtitle={
                appeal.isApplicantHidden
                    ? t`Дані заявника бачать лише ті, хто працює зі зверненням, і відповідальний підрозділ.`
                    : undefined
            }
        >
            <div className={layout.stack}>
                <DescriptionList
                    items={[
                        [
                            t`ПІБ`,
                            <ApplicantLabel
                                name={applicant?.name ?? null}
                                isAnonymous={appeal.isAnonymous}
                                isErased={erasedAt !== null}
                                isHidden={appeal.isApplicantHidden}
                            />,
                        ],
                        [t`Адреса`, applicant?.address],
                        [t`Телефон`, applicant?.phone],
                        [t`Електронна пошта`, applicant?.email],
                        [t`Соціальна категорія`, applicant?.socialCategory],
                        [t`Дані видалено`, erased],
                    ]}
                />
                {appeal.summary && (
                    <section className={layout.stackSm}>
                        <h3 className={layout.strong}>{t`Зміст звернення`}</h3>
                        <p className={styles.text}>{appeal.summary}</p>
                    </section>
                )}
            </div>
        </Card>
    );
}
