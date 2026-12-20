import { Info } from "lucide-react";
import { Alert } from "@/shared/ui/Alert";
import { Code, Note, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-keys" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <h2>File keys</h2>
            <p>
                <strong>File keys</strong> from all qualified trust service providers (QTSPs) on the Trusted List are supported: Diia, the
                State Tax Service, PrivatBank, monobank, Vchasno, DepositSign and others.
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
                            The most common kind of key: the State Tax Service and many other providers name the file this way. The cabinet
                            finds the certificates itself.
                        </td>
                    </tr>
                    <tr>
                        <td>*.pfx, *.p12</td>
                        <td>A PKCS#12 container: the key and its certificates can be in one file.</td>
                    </tr>
                    <tr>
                        <td>*.jks</td>
                        <td>A Java key store. PrivatBank, among others, issues keys in this kind of file.</td>
                    </tr>
                    <tr>
                        <td>*.pk8</td>
                        <td>A PKCS#8 container: the key only, without a certificate.</td>
                    </tr>
                    <tr>
                        <td>*.zs2</td>
                        <td>A key format of certain providers, including ЦСК «Україна».</td>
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
            <Note title="Qualified or advanced?">
                By Ukrainian law a signature made with a file key is an advanced one (УЕП) based on a qualified certificate. A qualified one
                (КЕП) is made with a key on a secure device. If the recipient requires КЕП specifically, ask whether they accept a signature
                made with a file key.
            </Note>
            <Note title="Keys on tokens and smart cards">
                The cabinet signs with file keys only. Keys on hardware carriers (tokens, smart cards) are not supported: get a file key
                from your provider — most of them, including Diia and the State Tax Service, issue it free of charge.
            </Note>
            <Alert tone="outline" icon={Info} title="Cloud keys">
                Signing with cloud keys (the “Cloud / Diia.Signature” option) is in development, so this option is shown as disabled and
                marked “in development”.
            </Alert>
        </>
    );
}
