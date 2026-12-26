import { Note, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-annexes" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A contract often has an estimate, a schedule or other files. Add them to the document, and all of them go along one route.
                Each annex has its own number, file and signatures.
            </p>

            <h2>Add files</h2>
            <Steps>
                <li>
                    Create a document, or open a draft and press <Ui>Edit</Ui>.
                </li>
                <li>
                    In the section <Ui>Annexes</Ui> press <Ui>Add annexes</Ui> and choose the files.
                </li>
                <li>Check the titles of the annexes. Change their order with the arrow buttons if you need to.</li>
                <li>Send the document along its route. The annexes are sent with it.</li>
            </Steps>
            <p>
                A document may have up to 20 annexes. In a saved document, changes to annexes take effect at once, even if you have not
                pressed <Ui>Save changes</Ui>.
            </p>

            <h2>Sign or approve</h2>
            <p>
                Open the main document and press <Ui>Sign</Ui>. The window already holds the document and all its annexes. The key is read
                only once.
            </p>
            <p>
                An approval, an acknowledgement and a decision to decline also apply to all the files. You cannot decide on one annex alone.
            </p>
            <Note title="If not everything is signed">
                The route does not go on until you have signed every file. Open the document and press <Ui>Sign the rest</Ui>.
            </Note>

            <h2>Find an annex</h2>
            <p>
                In the register, the number of annexes is shown by the title of the document. To see them as separate rows, click{" "}
                <Ui>Filters</Ui> and tick <Ui>Show annexes separately</Ui>. The card of an annex has a link to the main document.
            </p>
            <p>
                The signature sheet and the verification protocol list the annexes too. See <Ref to="documents-sheet" />.
            </p>

            <Related topics={["documents-create", "documents-several", "documents-sheet"]} />
        </>
    );
}
