import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import {
    Archive,
    Award,
    Ban,
    BriefcaseBusiness,
    CircleCheck,
    CircleHelp,
    Eye,
    FileCheck2,
    FilePlus,
    FileUp,
    FileX2,
    Hourglass,
    Lock,
    LockOpen,
    LogOut,
    Send,
    Signature,
    ThumbsUp,
    TimerOff,
    Undo2,
    UserMinus,
    UserPlus,
    type LucideIcon,
} from "lucide-react";
import type { DealRoomEventKind, DealRoomTimelineItemDto, DocumentHistoryEventType } from "@/shared/api/schema";

/**
 * How a line of the timeline looks.
 */
export interface DealEventLook {
    /** What happened. */
    readonly title: MessageDescriptor;
    /** Its picture. */
    readonly icon: LucideIcon;
    /** Whether it is a refusal. */
    readonly isRefusal?: boolean;
}

/** What happens to the deal itself. */
const roomEvents: Record<DealRoomEventKind, DealEventLook> = {
    Created: { title: msg`Угоду створено`, icon: BriefcaseBusiness },
    MemberAdded: { title: msg`Учасника додано до угоди`, icon: UserPlus },
    MemberRemoved: { title: msg`Учасника вилучено з угоди`, icon: UserMinus },
    MemberLeft: { title: msg`Учасник вийшов з угоди`, icon: LogOut },
    DocumentAdded: { title: msg`Документ додано до угоди`, icon: FilePlus },
    DocumentRemoved: { title: msg`Документ вилучено з угоди`, icon: FileX2 },
    OfferMade: { title: msg`Запропоновано файл`, icon: FileUp },
    OfferAccepted: { title: msg`Запропонований файл прийнято`, icon: FileCheck2 },
    OfferDeclined: { title: msg`Запропонований файл відхилено`, icon: Ban, isRefusal: true },
    OfferExpired: { title: msg`Запропонований файл видалено: його не розглянули вчасно`, icon: TimerOff },
    Closed: { title: msg`Угоду закрито`, icon: Lock },
    Reopened: { title: msg`Угоду відкрито знову`, icon: LockOpen },
    Archived: { title: msg`Угоду перенесено до архіву`, icon: Archive },
};

/** What happens to the documents of the deal and is told in it. */
const documentEvents: Partial<Record<DocumentHistoryEventType, DealEventLook>> = {
    Sent: { title: msg`Документ надіслано за маршрутом`, icon: Send },
    Signed: { title: msg`Документ підписано`, icon: Signature },
    Sealed: { title: msg`На документ накладено печатку`, icon: Award },
    Approved: { title: msg`Документ погоджено`, icon: ThumbsUp },
    Acknowledged: { title: msg`Документ узято до відома`, icon: Eye },
    Refused: { title: msg`Документ відхилено`, icon: Ban, isRefusal: true },
    Completed: { title: msg`Маршрут документа завершено`, icon: CircleCheck },
    AnnulmentStarted: { title: msg`Запропоновано анулювати документ`, icon: Hourglass },
    AnnulmentDeclined: { title: msg`Анулювання документа відхилено`, icon: Undo2 },
    Annulled: { title: msg`Документ анульовано`, icon: FileX2 },
};

/** An event this version of the page does not know. */
const unknownEvent: DealEventLook = { title: msg`Подія в угоді`, icon: CircleHelp };

/**
 * How a line of the timeline looks.
 * @param item The line.
 * @returns Its words and picture.
 */
export function lookOfEvent(item: Pick<DealRoomTimelineItemDto, "kind" | "documentEvent">): DealEventLook {
    if (item.kind) {
        return roomEvents[item.kind];
    }

    return (item.documentEvent && documentEvents[item.documentEvent]) ?? unknownEvent;
}
