import { Trash2 } from "lucide-react";
import { Icon } from "@/shared/ui/Icon";
import { Table } from "@/features/help/components/Manual";

/**
 * The manual page "documents-archive" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <Table>
                <thead>
                    <tr>
                        <th>Button</th>
                        <th>Who and when</th>
                        <th>What it does</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>Archive</td>
                        <td>
                            The author or a user with the “Manage documents” permission; the document is “Signed”, “Rejected” or a draft
                            with annulled signatures.
                        </td>
                        <td>
                            After confirming “Move the document to the archive?”, the status becomes “Archived”. The document leaves the
                            other tabs of the register and stays on the “Archive” tab. Message: “Document moved to the archive”.
                        </td>
                    </tr>
                    <tr>
                        <td>Restore from the archive</td>
                        <td>The author or a user with the “Manage documents” permission; the document is “Archived”.</td>
                        <td>
                            After confirming “Restore the document from the archive?”, the document gets back the status it had before and
                            appears on its tabs again. Message: “Document restored from the archive”.
                        </td>
                    </tr>
                    <tr>
                        <td>
                            <Icon icon={Trash2} /> (delete)
                        </td>
                        <td>
                            The author or “Manage documents”; nobody has ever signed the document (no signatures, no annulled ones) and it
                            isn't archived.
                        </td>
                        <td>
                            After confirming “Delete the document permanently?”, the document is deleted together with its file. Message:
                            “Document deleted”.
                        </td>
                    </tr>
                </tbody>
            </Table>
            <p>
                A document with signatures cannot be deleted — only archived: “A document with signatures can't be deleted — it can only be
                archived.” The same goes for a draft whose signatures were annulled (its file replaced or a signer taken off the route): the
                annulled signatures and the signed versions remain the evidence of what was signed, so such a draft can only be archived.
            </p>
        </>
    );
}
