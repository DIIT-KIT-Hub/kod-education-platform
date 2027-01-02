package odc.validation;

import java.security.GeneralSecurityException;
import java.security.cert.X509Certificate;
import java.util.Date;
import java.util.List;
import java.util.Set;
import javax.naming.InvalidNameException;
import javax.naming.ldap.LdapName;
import javax.naming.ldap.Rdn;

/**
 * Decides who may ask: a client whose certificate the configured authority issued itself, for clients, in force now, with
 * exactly one common name that is one of the allowed. What {@code ClientGate} and {@code PinnedAuthority} of
 * {@code ODC.Processing.Core} decide for the services in .NET; the authorities of the system count for nothing.
 */
final class ClientGate {
    /** The usage a client's certificate must name (id-kp-clientAuth). */
    private static final String CLIENT_USAGE = "1.3.6.1.5.5.7.3.2";

    private final X509Certificate authority;
    private final Set<String> allowed;

    /**
     * Creates the gate.
     *
     * @param authority the authority
     * @param allowed   the common names, compared exactly
     */
    ClientGate(final X509Certificate authority, final Set<String> allowed) {
        this.authority = authority;
        this.allowed = Set.copyOf(allowed);
    }

    /**
     * Finds the client a certificate belongs to.
     *
     * @param certificate the certificate shown, or {@code null}
     * @param now         the moment
     * @return its name, or {@code null} when it is not let in
     */
    String admit(final X509Certificate certificate, final Date now) {
        if (certificate == null || !isIssuedForClients(certificate, now)) {
            return null;
        }

        final String name = commonNameOf(certificate);
        return name != null && allowed.contains(name) ? name : null;
    }

    private boolean isIssuedForClients(final X509Certificate certificate, final Date now) {
        try {
            certificate.checkValidity(now);
            authority.checkValidity(now);
            if (!certificate.getIssuerX500Principal().equals(authority.getSubjectX500Principal())) {
                return false;
            }

            certificate.verify(authority.getPublicKey());
            final List<String> usages = certificate.getExtendedKeyUsage();

            // An authority is no client, were it issued by this very one.
            return usages != null && usages.contains(CLIENT_USAGE) && certificate.getBasicConstraints() < 0;
        } catch (GeneralSecurityException refused) {
            return false;
        }
    }

    /**
     * Reads the common name.
     *
     * @param certificate the certificate
     * @return the name, or {@code null} when there is none or more than one
     */
    static String commonNameOf(final X509Certificate certificate) {
        String found = null;
        try {
            for (final Rdn part : new LdapName(certificate.getSubjectX500Principal().getName()).getRdns()) {
                // Of a part with several values the name would be read as one of them only.
                if (part.size() > 1) {
                    return null;
                }

                if ("CN".equalsIgnoreCase(part.getType())) {
                    if (found != null || !(part.getValue() instanceof String)) {
                        return null;
                    }

                    found = (String) part.getValue();
                }
            }
        } catch (InvalidNameException unreadable) {
            return null;
        }

        return found;
    }
}
