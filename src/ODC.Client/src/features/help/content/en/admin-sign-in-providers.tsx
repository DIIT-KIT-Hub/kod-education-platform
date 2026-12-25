import { Ref, Related, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "admin-sign-in-providers" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A sign-in provider lets people sign in to ODC with their organization's account instead of a password. Any provider with
                OpenID Connect will do: Microsoft Entra ID, Google Workspace, Keycloak. The ODC authenticator code is still required.
            </p>
            <h2>How to add a provider</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Sign-in providers</Ui> and click <Ui>Copy the address</Ui>.
                </li>
                <li>
                    At the provider, create a web application and paste this address as the redirect URI. The provider gives you a client
                    identifier and a secret.
                </li>
                <li>
                    In ODC, click <Ui>Add a provider</Ui> and fill in the fields. Copy the provider's address exactly, without any changes.
                </li>
                <li>Enter the organization's e-mail domains. A domain can have only one provider.</li>
                <li>
                    Click <Ui>Add a provider</Ui> again. The cabinet checks the address, and the sign-in page gets a{" "}
                    <Ui>Sign in through</Ui> button with the provider's name.
                </li>
            </Steps>
            <h2>How to add a directory</h2>
            <p>
                Active Directory or OpenLDAP can replace the ODC password too. People enter the directory's password in the same fields of
                the sign-in page; there is no new button. The <Ui>Add a directory</Ui> button appears once the cabinet's operator allows a
                directory server.
            </p>
            <Steps>
                <li>In the directory, create a service account that can only read.</li>
                <li>
                    Click <Ui>Add a directory</Ui>, choose the server and enter the DN and password of the service account.
                </li>
                <li>Enter where to look for people, the attribute with the email address and the domains.</li>
                <li>
                    Click <Ui>Check the connection</Ui>. If all is well, click <Ui>Add a directory</Ui> again.
                </li>
            </Steps>
            <p>
                People with addresses in these domains will sign in only with the directory's password. While the directory does not answer,
                they can sign in only with a passkey.
            </p>
            <h2>Who can sign in</h2>
            <ul>
                <li>
                    Anyone who already has an account with the same address: <Ref to="admin-users-create" />. The provider creates no new
                    accounts.
                </li>
                <li>Anyone whose address is in the domains you entered and is verified by the provider.</li>
                <li>Anyone who has not activated their account yet: the first sign-in through the provider activates it.</li>
            </ul>
            <p>An administrator of all organizations signs in only with a password or a passkey.</p>
            <h2>How to detach a person</h2>
            <p>
                On the user's card, click <Ui>Detach</Ui> next to <Ui>Sign-in through</Ui>. If the provider still lets the person in, the
                next sign-in links it again. To close access to ODC, <Ref to="admin-users-security">block the account</Ref>.
            </p>
            <h2>How to change or delete a provider</h2>
            <p>
                To hide the button for a while, clear <Ui>Turned on</Ui>. After a change of the provider's address or the client identifier,
                the links with accounts are removed and the secret must be entered again. The next sign-in links the account again.
            </p>
            <Warning title="A password is needed after deletion">
                Anyone who activated their account through the provider has no ODC password. Before you delete it, reset the password of
                these people so that they set their own.
            </Warning>
            <Related topics={["admin-users-create", "admin-users-security", "account-sign-in"]} />
        </>
    );
}
