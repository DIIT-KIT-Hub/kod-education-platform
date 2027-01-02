import { Conversation } from "@/features/chats/components/Conversation";
import { DealPage } from "@/features/deals/pages/DealPage";

/**
 * A deal with its discussion: the deals and the chats know nothing of each other, the application puts them together.
 * @returns The page.
 */
export function DealRoomPage() {
    return <DealPage discussion={(chatId) => <Conversation key={chatId} chatId={chatId} embedded />} />;
}
