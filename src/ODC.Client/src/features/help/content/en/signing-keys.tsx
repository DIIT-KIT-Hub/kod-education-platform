import { Code, Note, Ref, Related, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "signing-keys" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                To sign you need a key file and its password. A key from any qualified provider on the Ukrainian trust list will do, for
                example the State Tax Service, PrivatBank, monobank or Vchasno.
            </p>

            <h2>Which files work</h2>
            <Table caption="Kinds of key files" columns={["File", "What kind of key it is"]}>
                <tr>
                    <th scope="row">
                        <Code>Key-6.dat</Code>
                    </th>
                    <td>The most common kind: the State Tax Service and other providers issue such files.</td>
                </tr>
                <tr>
                    <th scope="row">
                        <Code>.pfx</Code>, <Code>.p12</Code>
                    </th>
                    <td>The key and its certificates can be in one file.</td>
                </tr>
                <tr>
                    <th scope="row">
                        <Code>.jks</Code>
                    </th>
                    <td>PrivatBank, among others, issues such keys.</td>
                </tr>
                <tr>
                    <th scope="row">
                        <Code>.pk8</Code>
                    </th>
                    <td>The key only. The cabinet finds the certificate itself, or you add it separately.</td>
                </tr>
                <tr>
                    <th scope="row">
                        <Code>.zs2</Code>
                    </th>
                    <td>A format of certain providers.</td>
                </tr>
            </Table>
            <Note title="Tokens and cloud keys">
                Signing with keys on tokens, on smart cards and in the cloud will be added later. For now, get a key file from your
                provider.
            </Note>

            <h2>If the key can't be read</h2>
            <p>
                The cabinet usually detects the provider and finds the certificate itself. If it couldn't,{" "}
                <Ui>Provider and certificates</Ui> unfolds under the password. Choose your provider there and read the key again.
            </p>
            <p>
                If that doesn't help, add the <Ui>Certificate files</Ui> you received with the key or from the provider's site. They end in{" "}
                <Code>.cer</Code>, <Code>.crt</Code> or <Code>.p7b</Code>.
            </p>

            <h2>Advanced or qualified signature</h2>
            <p>
                With a key file you make an advanced electronic signature (УЕП) based on a qualified certificate. For a qualified one (КЕП)
                the key must be kept on a secure device. If the recipient insists on a qualified signature, first ask whether they accept an
                advanced one.
            </p>

            <h2>How to keep the key safe</h2>
            <p>Anyone who has the key file and its password can sign in your name. To prevent that:</p>
            <ul>
                <li>keep the key file on your own storage device, not on a shared computer;</li>
                <li>don't send the key or the password by email or in a chat;</li>
                <li>don't tell anyone the password, not even an administrator or support;</li>
                <li>watch the certificate's expiry date and get a new one in advance.</li>
            </ul>
            <Warning title="If the key is lost or stolen">
                Contact the provider at once to have the certificate blocked. The cabinet can neither block it nor restore the key or its
                password.
            </Warning>

            <p>
                The cabinet accepts a document's signature only from a key with your taxpayer ID. Here is why: <Ref to="signing-how" />.
            </p>

            <Related topics={["signing-how", "documents-sign", "signing-problems"]} />
        </>
    );
}
