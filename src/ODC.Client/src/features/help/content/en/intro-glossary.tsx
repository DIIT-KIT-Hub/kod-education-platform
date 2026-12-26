import { Code, Ref, Table } from "@/features/help/components/Manual";

/**
 * The manual page "intro-glossary" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>The terms are in alphabetical order. The links lead to pages with a full explanation.</p>
            <Table caption="Terms of the cabinet and their meanings" columns={["Term", "What it means"]}>
                <tr>
                    <th scope="row">Advanced electronic signature (УЕП)</th>
                    <td>An electronic signature based on a qualified certificate. This is the kind a key file makes.</td>
                </tr>
                <tr>
                    <th scope="row">Audit log</th>
                    <td>The record of who changed what in the cabinet and when.</td>
                </tr>
                <tr>
                    <th scope="row">Authenticator app</th>
                    <td>
                        An app on your phone that shows 6-digit codes for signing in, such as Google Authenticator or Microsoft
                        Authenticator.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Base route</th>
                    <td>
                        A <Ref to="documents-saved-routes">saved route</Ref> the organization has prepared for everyone who creates
                        documents.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Certificate</th>
                    <td>An electronic ID of a signing key: who owns it, who issued it and until when it is valid.</td>
                </tr>
                <tr>
                    <th scope="row">Key file</th>
                    <td>
                        A file from a provider that you sign documents with, for example <Code>Key-6.dat</Code>. A{" "}
                        <Ref to="signing-keys">key password</Ref> protects it.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Organization</th>
                    <td>
                        A company, agency, institution or foundation with its own structure and documents.{" "}
                        <Ref to="intro-organizations">One cabinet</Ref> can hold several.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Passkey</th>
                    <td>
                        A way to <Ref to="account-sign-in">sign in</Ref> without a password and a code: with a fingerprint, your face or the
                        PIN of the device. It doesn't sign documents.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Permission</th>
                    <td>
                        The right to one action, such as creating documents. You get permissions <Ref to="intro-access">with a role</Ref>.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Provider</th>
                    <td>
                        The organization that issued your signing key and certificate. Its full name is a qualified trust service provider.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Qualified electronic signature (КЕП)</th>
                    <td>
                        A signature made with a key on a protected device (a token). Support for such keys will be added to the cabinet
                        later.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Recovery code</th>
                    <td>
                        A one-time code that <Ref to="account-recovery">replaces your phone</Ref> when you sign in.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Registration number</th>
                    <td>The number the cabinet gives a document. You can find the document by it in the registry.</td>
                </tr>
                <tr>
                    <th scope="row">Request to support</th>
                    <td>
                        A question, problem or suggestion you <Ref to="requests-new">send to support</Ref>.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Role</th>
                    <td>A set of permissions an administrator assigns together with a position.</td>
                </tr>
                <tr>
                    <th scope="row">Route</th>
                    <td>
                        The people who approve, sign or read a document, and the <Ref to="documents-route">stages</Ref> in which they do it.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Signature format</th>
                    <td>
                        How a signature is stored: inside the PDF, in a separate file or in an archive with the document. More on this:{" "}
                        <Ref to="signing-formats" />.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Signer</th>
                    <td>A person the author added to the route to sign the document.</td>
                </tr>
                <tr>
                    <th scope="row">Taxpayer ID</th>
                    <td>
                        The 10-digit number in the Ukrainian taxpayer register (РНОКПП). It must match the number in the certificate of your
                        key.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Trust list</th>
                    <td>
                        The official list of trust service providers. The cabinet uses it to check whether a certificate can be trusted.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Two-factor authentication</th>
                    <td>Signing in with two proofs: a password and a code from your phone. It is mandatory for everyone in the cabinet.</td>
                </tr>
                <tr>
                    <th scope="row">Unit</th>
                    <td>A part of an organization: a department, division, branch and so on.</td>
                </tr>
            </Table>
        </>
    );
}
