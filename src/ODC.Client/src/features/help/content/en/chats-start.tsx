import { Figure, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "chats-start" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                In the menu, open <Ui>Communication</Ui> → <Ui>Chats</Ui>. Chats with the newest messages are at the top, and the number
                beside a chat shows how many messages you have not read yet.
            </p>
            <Figure
                name="chats"
                alt="The chats page: the list of conversations with their latest messages and an open conversation with the message field"
                caption="The chosen conversation opens beside the list, or full screen on a phone."
            />
            <p>
                <Ui>Search chats</Ui> finds a conversation by its name or by the person's name. If you work in several organizations, one
                list holds the chats of all of them. A chat from another organization shows its name and opens there.
            </p>
            <h2>Start a conversation</h2>
            <Steps>
                <li>
                    Click <Ui>New chat</Ui> beside the page title.
                </li>
                <li>
                    In the <Ui>Name or email</Ui> field, type at least two characters.
                </li>
                <li>Choose a person from the list. The position under the name helps to tell namesakes apart.</li>
                <li>
                    Click <Ui>Start the chat</Ui>.
                </li>
            </Steps>
            <p>
                If you have already written to this person, the earlier conversation opens. The other person sees a new chat once you send
                the first message.
            </p>
            <p>
                To create a group chat, choose several people. Then enter a name if you want one and click <Ui>Create a group chat</Ui>. A
                group without a name is called by the names of its members.
            </p>
            <p>
                You can also start a conversation from <Ref to="structure-unit">the page of a colleague's unit</Ref>: click <Ui>Message</Ui>{" "}
                beside their name.
            </p>
            <h2>If you cannot find a person</h2>
            <p>Check whether one of these is the reason:</p>
            <ul>
                <li>
                    The person works in another organization. Type their whole email address: only colleagues from your organization are
                    found by name.
                </li>
                <li>The person's account is blocked.</li>
                <li>The person does not have the “Chats” permission.</li>
            </ul>
            <h2>If the other person has left the organization</h2>
            <p>
                The conversation is kept, but you can no longer write in it. “No longer works in this organization” appears under the name.
            </p>
            <Related topics={["chats-write", "chats-groups", "chats-privacy"]} />
        </>
    );
}
