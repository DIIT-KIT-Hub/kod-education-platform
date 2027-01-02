package odc.validation;

import eu.europa.esig.dss.diagnostic.CertificateWrapper;
import eu.europa.esig.dss.diagnostic.DiagnosticData;
import eu.europa.esig.dss.diagnostic.SignatureWrapper;
import eu.europa.esig.dss.diagnostic.TimestampWrapper;
import eu.europa.esig.dss.diagnostic.jaxb.XmlDigestAlgoAndValue;
import eu.europa.esig.dss.enumerations.DigestAlgorithm;
import eu.europa.esig.dss.enumerations.Indication;
import eu.europa.esig.dss.enumerations.SignatureLevel;
import eu.europa.esig.dss.enumerations.SignatureQualification;
import eu.europa.esig.dss.enumerations.SubIndication;
import eu.europa.esig.dss.enumerations.TimestampQualification;
import eu.europa.esig.dss.enumerations.TokenExtractionStrategy;
import eu.europa.esig.dss.model.InMemoryDocument;
import eu.europa.esig.dss.service.crl.OnlineCRLSource;
import eu.europa.esig.dss.service.ocsp.OnlineOCSPSource;
import eu.europa.esig.dss.simplereport.SimpleReport;
import eu.europa.esig.dss.spi.policy.SignaturePolicyProvider;
import eu.europa.esig.dss.spi.validation.CommonCertificateVerifier;
import eu.europa.esig.dss.spi.x509.aia.DefaultAIASource;
import eu.europa.esig.dss.validation.SignedDocumentValidator;
import eu.europa.esig.dss.validation.reports.Reports;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.time.Instant;
import java.util.ArrayList;
import java.util.Date;
import java.util.HexFormat;
import java.util.List;
import java.util.Locale;
import javax.xml.transform.TransformerException;

/**
 * Validates a signed file with EU DSS: its default policy (the ETSI algorithm of EN 319 102-1 with the rules of the EU about
 * qualification), the trusted lists as the only source of trust, and revocation asked of the authorities themselves.
 *
 * <p>It decides nothing by itself: every conclusion is DSS's, passed on with its name.
 */
final class DocumentValidation implements FileValidation {
    /** The largest certificate, revocation list or answer that is fetched for a signature. */
    private static final long MAX_FETCHED = 20L * 1024 * 1024;

    /** How long one of them may take, in seconds. */
    private static final int FETCH_SECONDS = 10;

    /** The name the reports give the signed file: its own never leaves the cabinet. */
    private static final String NAME = "signed-document";

    private final TrustedLists lists;
    private final PdfReport pdf;

    /**
     * Creates the validation.
     *
     * @param lists the trusted lists
     * @param pdf   the writer of the PDF report
     */
    DocumentValidation(final TrustedLists lists, final PdfReport pdf) {
        this.lists = lists;
        this.pdf = pdf;
    }

    @Override
    public ValidationResult validate(final byte[] signed, final byte[] original) throws Refusal {
        final Instant listsAt = lists.usableSince();
        if (listsAt == null) {
            throw new Refusal(Protocol.LISTS_UNAVAILABLE);
        }

        final SignedDocumentValidator validator = open(signed);
        try {
            validator.setCertificateVerifier(verifier());
            final SignaturePolicyProvider policies = new SignaturePolicyProvider();
            policies.setDataLoader(loader());
            validator.setSignaturePolicyProvider(policies);
            validator.setTokenExtractionStrategy(TokenExtractionStrategy.NONE);
            validator.setEnableEtsiValidationReport(true);
            validator.setLocale(Locale.ENGLISH);
            if (original != null) {
                // Without a name: of one detached document DSS then asks only whether its digest is the signed one.
                validator.setDetachedContents(List.of(new InMemoryDocument(original)));
            }

            final Reports reports = validator.validateDocument();
            final List<SignatureFinding> found = findings(reports);
            if (found.isEmpty()) {
                throw new Refusal(Protocol.NOT_SIGNED);
            }

            return new ValidationResult(
                    found,
                    listsAt,
                    reports.getXmlValidationReport().getBytes(StandardCharsets.UTF_8),
                    pdf.draw(reports.getXmlSimpleReport()));
        } catch (IOException | TransformerException | RuntimeException failure) {
            throw new Refusal(Protocol.FAILED, failure);
        }
    }

    private static SignedDocumentValidator open(final byte[] signed) throws Refusal {
        try {
            return SignedDocumentValidator.fromDocument(new InMemoryDocument(signed, NAME));
        } catch (RuntimeException unknown) {
            // UnsupportedOperationException for a format none of the modules knows, another one for a broken file.
            throw new Refusal(Protocol.NOT_SIGNED, unknown);
        }
    }

    private CommonCertificateVerifier verifier() {
        // "true" leaves DSS's own source of missing certificates out, which would fetch from any address.
        final CommonCertificateVerifier verifier = new CommonCertificateVerifier(true);
        verifier.setTrustedCertSources(lists.source());
        verifier.setAIASource(new DefaultAIASource(loader()));
        verifier.setOcspSource(new OnlineOCSPSource(ocspLoader()));
        verifier.setCrlSource(new OnlineCRLSource(loader()));

        // A certificate no list leads to gets no request: its authority could name any address.
        verifier.setCheckRevocationForUntrustedChains(false);
        return verifier;
    }

    private static PublicDataLoader loader() {
        return new PublicDataLoader(FETCH_SECONDS, MAX_FETCHED);
    }

    private static PublicDataLoader ocspLoader() {
        final PublicDataLoader loader = loader();
        loader.setContentType("application/ocsp-request");
        return loader;
    }

    private static List<SignatureFinding> findings(final Reports reports) {
        final SimpleReport simple = reports.getSimpleReport();
        final DiagnosticData data = reports.getDiagnosticData();
        final List<SignatureFinding> found = new ArrayList<>();
        for (final String id : simple.getSignatureIdList()) {
            final SignatureWrapper signature = data.getSignatureById(id);
            if (signature == null || signature.getSignatureValue() == null) {
                continue;
            }

            final CertificateWrapper certificate = signature.getSigningCertificate();
            final SubIndication subIndication = simple.getSubIndication(id);
            final SignatureQualification qualification = simple.getSignatureQualification(id);
            final SignatureLevel level = simple.getSignatureFormat(id);
            final Date proven = simple.getBestSignatureTime(id);
            final boolean isStamped = proven != null
                    && signature.getSignatureTimestamps().stream().anyMatch(stamp -> proven.equals(stamp.getProductionTime()));
            final Date time = isStamped ? proven : simple.getSigningTime(id);
            found.add(new SignatureFinding(
                    sha256(signature.getSignatureValue()),
                    digestOf(certificate),
                    simple.getIndication(id).name(),
                    subIndication == null ? null : subIndication.name(),
                    qualification == null ? null : qualification.getReadable(),
                    certificate == null ? null : certificate.getCertificateDN(),
                    certificate == null ? null : certificate.getCertificateIssuerDN(),
                    certificate == null ? null : certificate.getSerialNumber(),
                    time == null ? null : time.toInstant(),
                    timeSource(isStamped, time),
                    level == null ? null : level.toString(),
                    timestamps(simple, signature)));
        }

        return found;
    }

    private static List<TimestampFinding> timestamps(final SimpleReport simple, final SignatureWrapper signature) {
        final List<TimestampFinding> found = new ArrayList<>();
        for (final TimestampWrapper stamp : signature.getTimestampList()) {
            final Indication indication = simple.getIndication(stamp.getId());
            final TimestampQualification qualification = simple.getTimestampQualification(stamp.getId());
            final Date time = stamp.getProductionTime();
            found.add(new TimestampFinding(
                    digestOf(stamp.getSigningCertificate()),
                    indication == null ? Indication.INDETERMINATE.name() : indication.name(),
                    qualification == null ? null : qualification.getReadable(),
                    time == null ? null : time.toInstant()));
        }

        return found;
    }

    /**
     * The SHA-256 of a certificate as the diagnostic data names it (the tokens themselves are not kept: the digest is).
     *
     * @param certificate the certificate, or {@code null}
     * @return the digest in lower-case hexadecimal digits, or {@code null} when the data gives none of SHA-256
     */
    private static String digestOf(final CertificateWrapper certificate) {
        if (certificate == null) {
            return null;
        }

        final byte[] binaries = certificate.getBinaries();
        if (binaries != null) {
            return sha256(binaries);
        }

        final XmlDigestAlgoAndValue digest = certificate.getDigestAlgoAndValue();
        return digest == null || digest.getDigestMethod() != DigestAlgorithm.SHA256 || digest.getDigestValue() == null
                ? null
                : HexFormat.of().formatHex(digest.getDigestValue());
    }

    private static SignatureFinding.TimeSource timeSource(final boolean isStamped, final Date time) {
        if (isStamped) {
            return SignatureFinding.TimeSource.TIME_STAMP;
        }

        return time == null ? SignatureFinding.TimeSource.NONE : SignatureFinding.TimeSource.CLAIMED;
    }

    private static String sha256(final byte[] value) {
        try {
            return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(value));
        } catch (NoSuchAlgorithmException impossible) {
            throw new IllegalStateException(impossible);
        }
    }
}
