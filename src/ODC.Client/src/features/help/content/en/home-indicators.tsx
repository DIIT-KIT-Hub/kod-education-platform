import { Table } from "@/features/help/components/Manual";

/**
 * The manual page "home-indicators" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Cards with counters. Each one counts in all your organizations together and leads to the list of what it counts — in this
                organization if there is any here, otherwise in the first organization that has some:
            </p>
            <Table>
                <thead>
                    <tr>
                        <th>Card</th>
                        <th>What it counts</th>
                        <th>Where it leads</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>Awaiting my signature</td>
                        <td>Documents where it is currently your turn. If there are more than zero, the card is highlighted in black.</td>
                        <td>The “Awaiting my signature” tab</td>
                    </tr>
                    <tr>
                        <td>My drafts</td>
                        <td>Your documents with the “Draft” status.</td>
                        <td>“Created by me” + the “Draft” status</td>
                    </tr>
                    <tr>
                        <td>My documents being signed</td>
                        <td>Your documents that others are currently signing.</td>
                        <td>“Created by me” + “Being signed”</td>
                    </tr>
                    <tr>
                        <td>Documents signed this month</td>
                        <td>Documents you have signed since the beginning of the current month.</td>
                        <td>“Signed by me” + “This month”</td>
                    </tr>
                    <tr>
                        <td>Files saved this month</td>
                        <td>
                            Copies of signatures you have saved in the cabinet on the “File signing” page since the beginning of the month,
                            after the server verified them (files signed only on your device are not counted).
                        </td>
                        <td>“My signed files” on the “File signing” page</td>
                    </tr>
                </tbody>
            </Table>
        </>
    );
}
