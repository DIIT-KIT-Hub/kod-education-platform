import { Info } from "lucide-react";
import { Alert } from "@/shared/ui/Alert";
import { Code, Note, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-keys" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <h2>File keys</h2>
            <p>
                <strong>File keys</strong> from all qualified trust service providers (QTSPs) on the Central Certification Authority's list
                are supported: the State Tax Service, Diia, PrivatBank, monobank, Oschadbank, PUMB, Ukrgasbank, DepositSign, Vchasno,
                MASTERKEY, the Treasury and others — more than 30 providers.
            </p>
            <Table>
                <thead>
                    <tr>
                        <th>File type</th>
                        <th>Where it comes from</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>Key-6.dat</td>
                        <td>
                            The classic key of most providers (State Tax Service, Diia and others). Certificates are found automatically.
                        </td>
                    </tr>
                    <tr>
                        <td>*.pfx, *.p12</td>
                        <td>A PKCS#12 container (often PrivatBank and bank QTSPs).</td>
                    </tr>
                    <tr>
                        <td>*.jks</td>
                        <td>Java KeyStore (PrivatBank and others).</td>
                    </tr>
                    <tr>
                        <td>*.pk8, *.zs2</td>
                        <td>Other key container formats.</td>
                    </tr>
                </tbody>
            </Table>
            <p>
                Usually leave the <Ui>Trust service provider</Ui> field set to <Ui>Detect automatically</Ui>. Select a specific provider
                only if automatic detection didn't work.
            </p>
            <p>
                If the provider doesn't support automatic certificate download, expand{" "}
                <Ui>Add certificates manually (if the provider doesn't support automatic download)</Ui> and add the <Code>*.cer</Code>,{" "}
                <Code>*.crt</Code> or <Code>*.p7b</Code> certificate files issued to you by the provider.
            </p>
            <h2>Signing with a hardware token</h2>
            <p>
                A key on a token or a smart card (Almaz-1K, Krystal-1, SecureToken-337 and other carriers of the providers) is used by the{" "}
                <strong>IIT “CA User” web library</strong> on your computer — the same way the providers' own sites do it. The key never
                leaves the carrier: the cabinet hands the library only the data to sign, gets the finished signature back and verifies it on
                the server, like a signature made with a file key.
            </p>
            <p>Install once on the computer:</p>
            <Steps>
                <li>
                    the IIT web library for your system (Windows, macOS or Linux) from the IIT site — the signing window shows the links
                    when the library is not found;
                </li>
                <li>
                    the “IIT CA User” browser extension: for Chrome, Edge and Opera from the Chrome Web Store, for Firefox from the IIT
                    site;
                </li>
                <li>restart the browser.</li>
            </Steps>
            <p>To sign:</p>
            <Steps>
                <li>
                    on the key step choose <Ui>Key type</Ui> → <Ui>Hardware token</Ui>;
                </li>
                <li>if the extension asks whether to allow this site, allow it;</li>
                <li>
                    choose the carrier in <Ui>Key carrier</Ui> (if it is not there, connect it and click <Ui>Refresh the list</Ui>), enter
                    the <Ui>Carrier PIN</Ui> and click <Ui>Read key</Ui>;
                </li>
                <li>
                    check the key owner and click <Ui>Sign</Ui>.
                </li>
            </Steps>
            <Note title="What happens on your computer">
                Only the IIT web library on the computer gets the PIN, never the cabinet or the server. The library asks the provider for
                the certificates, the certificate status (OCSP) and time-stamps directly from the computer, so the network must allow it. On
                Linux the pcscd service must be running for tokens. You can sign with a hardware token in Chrome, Edge, Opera and Firefox on
                a computer.
            </Note>
            <Alert tone="outline" icon={Info} title="Cloud keys">
                Signing with cloud keys (the “Cloud / Diia.Signature” option) is in development, so this option is shown as disabled and
                marked “in development”.
            </Alert>
        </>
    );
}
