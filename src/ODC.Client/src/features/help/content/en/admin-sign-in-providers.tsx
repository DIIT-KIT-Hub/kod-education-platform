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
                OpenID Connect or SAML 2.0 will do: Microsoft Entra ID, Google Workspace, Keycloak. The ODC authenticator code is still
                required.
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
            <h2>How to add a SAML provider</h2>
            <p>If the provider supports both protocols, choose OpenID Connect: it is easier to set up.</p>
            <Steps>
                <li>
                    On the <Ui>Sign-in providers</Ui> page, find <Ui>ODC data for a SAML provider</Ui>. At the provider, create a SAML
                    application and enter this entity ID and reply address (ACS URL), or give it the address of the ODC metadata.
                </li>
                <li>
                    Have the provider sign the assertions with RSA or ECDSA and SHA-256. Turn off the encryption of assertions and the
                    requirement of signed requests.
                </li>
                <li>
                    Set up what the provider tells about a person: a permanent identifier (a persistent NameID or a separate attribute) and
                    an attribute with the e-mail address.
                </li>
                <li>
                    In ODC, click <Ui>Add a SAML provider</Ui>, paste the provider's metadata or enter their address and click{" "}
                    <Ui>Fill in from metadata</Ui>.
                </li>
                <li>Compare the thumbprints of the certificates with those the provider shows.</li>
                <li>
                    Enter the name, the attributes and the domains, and click <Ui>Add a SAML provider</Ui> again.
                </li>
            </Steps>
            <p>
                A sign-in begins only on the ODC sign-in page, not in the provider's portal. Signing out of ODC does not end the session at
                the provider. Before the provider changes its signing certificate, add the new one in ODC beside the old one: the cabinet
                does not update the metadata by itself.
            </p>
            <Warning title="The organization must control the address">
                ODC recognizes a person by the e-mail address the provider names. If people can change this attribute themselves, they can
                sign in to somebody else's account.
            </Warning>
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
