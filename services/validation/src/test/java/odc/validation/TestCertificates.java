package odc.validation;

import java.io.IOException;
import java.math.BigInteger;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.KeyPair;
import java.security.KeyPairGenerator;
import java.security.PrivateKey;
import java.security.cert.X509Certificate;
import java.security.spec.ECGenParameterSpec;
import java.time.Instant;
import java.time.temporal.ChronoUnit;
import java.util.Base64;
import java.util.Date;
import javax.security.auth.x500.X500Principal;
import org.bouncycastle.asn1.x509.BasicConstraints;
import org.bouncycastle.asn1.x509.ExtendedKeyUsage;
import org.bouncycastle.asn1.x509.Extension;
import org.bouncycastle.asn1.x509.GeneralName;
import org.bouncycastle.asn1.x509.GeneralNames;
import org.bouncycastle.asn1.x509.KeyPurposeId;
import org.bouncycastle.cert.jcajce.JcaX509CertificateConverter;
import org.bouncycastle.cert.jcajce.JcaX509v3CertificateBuilder;
import org.bouncycastle.operator.jcajce.JcaContentSignerBuilder;

/** An authority made in memory and the certificates it issues. */
final class TestCertificates {
    private static long serial = 1;

    /** A certificate with its key. */
    record Issued(X509Certificate certificate, PrivateKey key) {
        void write(final Path certificatePath, final Path keyPath) throws IOException {
            Files.writeString(certificatePath, pem("CERTIFICATE", encoded()), StandardCharsets.UTF_8);
            Files.writeString(keyPath, pem("PRIVATE KEY", key.getEncoded()), StandardCharsets.UTF_8);
        }

        private byte[] encoded() throws IOException {
            try {
                return certificate.getEncoded();
            } catch (java.security.cert.CertificateEncodingException impossible) {
                throw new IOException(impossible);
            }
        }
    }

    private TestCertificates() {
    }

    static Issued authority(final String name) throws Exception {
        return issue(null, "CN=" + name, null, true, Instant.now().plus(1, ChronoUnit.DAYS));
    }

    static Issued client(final Issued authority, final String subject) throws Exception {
        return issue(authority, subject, KeyPurposeId.id_kp_clientAuth, false, Instant.now().plus(1, ChronoUnit.DAYS));
    }

    static Issued server(final Issued authority) throws Exception {
        return issue(authority, "CN=validation", KeyPurposeId.id_kp_serverAuth, false, Instant.now().plus(1, ChronoUnit.DAYS));
    }

    static Issued issue(final Issued authority, final String subject, final KeyPurposeId usage, final boolean isAuthority, final Instant until)
            throws Exception {
        final KeyPairGenerator generator = KeyPairGenerator.getInstance("EC");
        generator.initialize(new ECGenParameterSpec("secp256r1"));
        final KeyPair pair = generator.generateKeyPair();
        final X500Principal name = new X500Principal(subject);
        final JcaX509v3CertificateBuilder builder = new JcaX509v3CertificateBuilder(
                authority == null ? name : authority.certificate().getSubjectX500Principal(),
                BigInteger.valueOf(serial++),
                Date.from(Instant.now().minus(2, ChronoUnit.DAYS)),
                Date.from(until),
                name,
                pair.getPublic());
        if (isAuthority) {
            builder.addExtension(Extension.basicConstraints, true, new BasicConstraints(true));
        }

        if (usage != null) {
            builder.addExtension(Extension.extendedKeyUsage, false, new ExtendedKeyUsage(usage));
            builder.addExtension(Extension.subjectAlternativeName, false, new GeneralNames(new GeneralName(GeneralName.dNSName, "localhost")));
        }

        final PrivateKey signer = authority == null ? pair.getPrivate() : authority.key();
        return new Issued(
                new JcaX509CertificateConverter().getCertificate(builder.build(new JcaContentSignerBuilder("SHA256withECDSA").build(signer))),
                pair.getPrivate());
    }

    private static String pem(final String kind, final byte[] der) {
        return "-----BEGIN " + kind + "-----\n" + Base64.getMimeEncoder(64, new byte[] {'\n'}).encodeToString(der) + "\n-----END " + kind + "-----\n";
    }
}
