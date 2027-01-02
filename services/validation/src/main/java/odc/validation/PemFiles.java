package odc.validation;

import java.io.ByteArrayInputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.security.GeneralSecurityException;
import java.security.KeyFactory;
import java.security.PrivateKey;
import java.security.cert.CertificateException;
import java.security.cert.CertificateFactory;
import java.security.cert.X509Certificate;
import java.security.spec.InvalidKeySpecException;
import java.security.spec.PKCS8EncodedKeySpec;
import java.util.ArrayList;
import java.util.Base64;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** Reads certificates and a private key from PEM files. Text between the blocks is ignored. */
final class PemFiles {
    private static final Pattern CERTIFICATE = Pattern.compile("-----BEGIN CERTIFICATE-----([A-Za-z0-9+/=\\s]+)-----END CERTIFICATE-----");
    private static final Pattern KEY = Pattern.compile("-----BEGIN PRIVATE KEY-----([A-Za-z0-9+/=\\s]+)-----END PRIVATE KEY-----");

    private PemFiles() {
    }

    /**
     * Reads the certificates of a file.
     *
     * @param path    the file
     * @param setting the setting that names it, for the message
     * @return the certificates, one at least
     * @throws SettingsException when there is none or one cannot be read
     */
    static List<X509Certificate> certificates(final Path path, final String setting) throws SettingsException {
        try {
            return certificates(Files.readString(path, StandardCharsets.UTF_8));
        } catch (IOException | CertificateException | IllegalArgumentException unreadable) {
            throw new SettingsException(setting + " holds no certificate that can be read.");
        }
    }

    /**
     * Reads the certificates of a text.
     *
     * @param pem the text
     * @return the certificates, one at least
     * @throws CertificateException when there is none or one cannot be read
     */
    static List<X509Certificate> certificates(final String pem) throws CertificateException {
        final CertificateFactory factory = CertificateFactory.getInstance("X.509");
        final List<X509Certificate> found = new ArrayList<>();
        final Matcher blocks = CERTIFICATE.matcher(pem);
        while (blocks.find()) {
            final byte[] der = Base64.getMimeDecoder().decode(blocks.group(1));
            found.add((X509Certificate) factory.generateCertificate(new ByteArrayInputStream(der)));
        }

        if (found.isEmpty()) {
            throw new CertificateException("No certificate.");
        }

        return List.copyOf(found);
    }

    /**
     * Reads a private key (PKCS#8, EC or RSA, without a password).
     *
     * @param path    the file
     * @param setting the setting that names it, for the message
     * @return the key
     * @throws SettingsException when there is none that can be read
     */
    static PrivateKey key(final Path path, final String setting) throws SettingsException {
        try {
            final Matcher block = KEY.matcher(Files.readString(path, StandardCharsets.UTF_8));
            if (block.find()) {
                final PKCS8EncodedKeySpec encoded = new PKCS8EncodedKeySpec(Base64.getMimeDecoder().decode(block.group(1)));
                for (final String algorithm : List.of("EC", "RSA")) {
                    try {
                        return KeyFactory.getInstance(algorithm).generatePrivate(encoded);
                    } catch (InvalidKeySpecException other) {
                        // A key of the other kind.
                        continue;
                    }
                }
            }
        } catch (IOException | GeneralSecurityException | IllegalArgumentException unreadable) {
            throw new SettingsException(setting + " holds no key that can be read.");
        }

        throw new SettingsException(setting + " holds no key that can be read (PEM, PKCS#8, EC or RSA, without a password).");
    }
}
