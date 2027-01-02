package odc.validation;

import eu.europa.esig.dss.model.tsl.LOTLInfo;
import eu.europa.esig.dss.model.tsl.TLInfo;
import eu.europa.esig.dss.model.x509.CertificateToken;
import eu.europa.esig.dss.service.http.commons.FileCacheDataLoader;
import eu.europa.esig.dss.spi.client.http.IgnoreDataLoader;
import eu.europa.esig.dss.spi.tsl.TrustedListsCertificateSource;
import eu.europa.esig.dss.spi.x509.CommonCertificateSource;
import eu.europa.esig.dss.tsl.function.OfficialJournalSchemeInformationURI;
import eu.europa.esig.dss.tsl.job.TLValidationJob;
import eu.europa.esig.dss.tsl.sha2.Sha2FileCacheDataLoader;
import eu.europa.esig.dss.tsl.source.LOTLSource;
import eu.europa.esig.dss.tsl.sync.ExpirationAndSignatureCheckStrategy;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;
import java.time.Duration;
import java.time.Instant;
import java.util.List;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledExecutorService;
import java.util.concurrent.TimeUnit;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * The trusted lists of the EU: the list of lists the European Commission publishes and the national lists it names. They are the
 * only source of trust here, and the certificates of the Official Journal the only thing believed beforehand: with them DSS
 * checks the signature of the list of lists, and with the certificates named there that of each national one. A list whose
 * signature does not verify, or whose next update is overdue, gives no trust.
 *
 * <p>The lists are kept in a folder, so a restart answers at once; the folder is the only state of the service.
 */
final class TrustedLists {
    /** The list of lists. Fixed: a setting would be a way to put another list in its place. */
    private static final String LIST_OF_LISTS = "https://ec.europa.eu/tools/lotl/eu-lotl.xml";

    /** The publication in the Official Journal the built-in certificates come from; the list of lists names it itself. */
    private static final String OFFICIAL_JOURNAL = "https://eur-lex.europa.eu/eli/C/2026/1944/oj";

    private static final String ANCHORS = "/anchors/eu-official-journal.txt";

    /** The file beside the lists with the moment of the last refresh that succeeded. */
    private static final String REFRESHED = "refreshed-at.txt";

    /** How soon a refresh that failed is tried again. */
    private static final Duration RETRY = Duration.ofMinutes(10);

    private static final Logger LOG = LoggerFactory.getLogger(TrustedLists.class);

    private final TrustedListsCertificateSource source = new TrustedListsCertificateSource();
    private final TLValidationJob job = new TLValidationJob();
    private final ScheduledExecutorService worker = Executors.newSingleThreadScheduledExecutor(work -> {
        final Thread thread = new Thread(work, "trusted-lists");
        thread.setDaemon(true);
        return thread;
    });

    private final Path folder;
    private final Duration refreshEvery;
    private final Duration longestAge;
    private volatile Instant refreshedAt;

    /**
     * Prepares the lists; nothing is read or fetched before {@link #start}.
     *
     * @param settings the settings
     * @throws SettingsException when the folder or the certificates of the Official Journal cannot be used
     */
    TrustedLists(final Settings settings) throws SettingsException {
        folder = settings.listFolder();
        refreshEvery = settings.refreshEvery();
        longestAge = settings.longestListAge();
        try {
            Files.createDirectories(folder);
        } catch (IOException unwritable) {
            throw new SettingsException("Lists:Folder cannot be created.");
        }

        if (!Files.isWritable(folder)) {
            throw new SettingsException("The service cannot write to Lists:Folder.");
        }

        final LOTLSource listOfLists = new LOTLSource();
        listOfLists.setUrl(LIST_OF_LISTS);
        listOfLists.setCertificateSource(anchors(settings.anchorsPath()));

        // A change of the certificates is announced by intermediate lists ("pivots"), each signed with what stood before; they
        // count only while the list of lists names the very publication the certificates here come from.
        listOfLists.setSigningCertificatesAnnouncementPredicate(new OfficialJournalSchemeInformationURI(OFFICIAL_JOURNAL));
        listOfLists.setPivotSupport(true);
        listOfLists.setTLVersions(List.of(5, 6));

        final FileCacheDataLoader kept = new FileCacheDataLoader(new IgnoreDataLoader());
        kept.setCacheExpirationTime(-1);
        kept.setFileCacheDirectory(folder.toFile());

        final FileCacheDataLoader fetched = new FileCacheDataLoader(new PublicDataLoader(60, 40L * 1024 * 1024));
        fetched.setCacheExpirationTime(-1);
        fetched.setFileCacheDirectory(folder.toFile());

        job.setListOfTrustedListSources(listOfLists);
        job.setTrustedListCertificateSource(source);
        job.setOfflineDataLoader(kept);

        // Asks for the small digest beside each list first, and for the list when the digest changed or a day went by.
        job.setOnlineDataLoader(Sha2FileCacheDataLoader.initSha2DailyUpdateDataLoader(fetched));
        job.setSynchronizationStrategy(new ExpirationAndSignatureCheckStrategy());
    }

    /** Reads the lists of the last run and begins to keep them fresh. */
    void start() {
        worker.execute(this::restore);
        worker.execute(this::refresh);
    }

    /** Ends the work in the background. */
    void stop() {
        worker.shutdownNow();
    }

    /**
     * The certificates of the lists.
     *
     * @return the source, filled anew by every refresh
     */
    TrustedListsCertificateSource source() {
        return source;
    }

    /**
     * When the lists were last fetched and found whole.
     *
     * @return the moment, or {@code null} while there are none or they are older than allowed
     */
    Instant usableSince() {
        final Instant at = refreshedAt;
        return at != null && at.plus(longestAge).isAfter(Instant.now()) ? at : null;
    }

    private void restore() {
        try {
            final Path file = folder.resolve(REFRESHED);
            if (!Files.exists(file)) {
                return;
            }

            final Instant then = Instant.parse(Files.readString(file, StandardCharsets.UTF_8).strip());
            job.offlineRefresh();
            if (isWhole() && !then.isAfter(Instant.now())) {
                refreshedAt = then;
                LOG.atInfo().addKeyValue("RefreshedAt", then.toString()).log("The trusted lists of the last run are in use");
            }
        } catch (IOException | RuntimeException unusable) {
            LOG.warn("The trusted lists of the last run cannot be used", unusable);
        }
    }

    private void refresh() {
        boolean refreshed = false;
        try {
            job.onlineRefresh();
            refreshed = isWhole();
            if (refreshed) {
                final Instant now = Instant.now();
                final Path fresh = folder.resolve(REFRESHED + ".tmp");
                Files.writeString(fresh, now.toString(), StandardCharsets.UTF_8);
                Files.move(fresh, folder.resolve(REFRESHED), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE);
                refreshedAt = now;
            }

            tell(refreshed);
        } catch (IOException | RuntimeException failure) {
            LOG.warn("The trusted lists could not be refreshed", failure);
        } finally {
            if (!worker.isShutdown()) {
                worker.schedule(this::refresh, (refreshed ? refreshEvery : RETRY).toSeconds(), TimeUnit.SECONDS);
            }
        }
    }

    /**
     * Whether the list of lists was fetched, is signed as it should be and gave national lists that count. A national list that
     * is missing does not make the others useless: it is counted in the log, and its signers are found untrusted.
     */
    private boolean isWhole() {
        final List<LOTLInfo> lists = job.getSummary().getLOTLInfos();
        return !lists.isEmpty()
                && lists.stream().allMatch(TrustedLists::isGood)
                && lists.stream().flatMap(list -> list.getTLInfos().stream()).anyMatch(TrustedLists::isGood)
                && source.getNumberOfCertificates() > 0;
    }

    private static boolean isGood(final TLInfo list) {
        return list.getDownloadCacheInfo() != null
                && list.getDownloadCacheInfo().isResultExist()
                && !list.getDownloadCacheInfo().isError()
                && list.getValidationCacheInfo() != null
                && list.getValidationCacheInfo().isResultExist()
                && list.getValidationCacheInfo().isValid();
    }

    private void tell(final boolean refreshed) {
        final List<TLInfo> national = job.getSummary().getLOTLInfos().stream().flatMap(list -> list.getTLInfos().stream()).toList();
        final long good = national.stream().filter(TrustedLists::isGood).count();
        (refreshed && good == national.size() ? LOG.atInfo() : LOG.atWarn())
                .addKeyValue("Lists", national.size())
                .addKeyValue("Unusable", national.size() - good)
                .addKeyValue("Certificates", source.getNumberOfCertificates())
                .log(refreshed ? "The trusted lists were refreshed" : "The list of trusted lists could not be fetched or verified");
    }

    private static CommonCertificateSource anchors(final Path path) throws SettingsException {
        final CommonCertificateSource anchors = new CommonCertificateSource();
        for (final X509Certificate certificate : path == null ? builtInAnchors() : PemFiles.certificates(path, "Lists:AnchorsPath")) {
            anchors.addCertificate(new CertificateToken(certificate));
        }

        return anchors;
    }

    /**
     * Reads the certificates that come with the service.
     *
     * @return the certificates of the Official Journal
     * @throws SettingsException when the resource is damaged
     */
    static List<X509Certificate> builtInAnchors() throws SettingsException {
        try (InputStream stream = TrustedLists.class.getResourceAsStream(ANCHORS)) {
            return PemFiles.certificates(new String(stream.readAllBytes(), StandardCharsets.UTF_8));
        } catch (IOException | CertificateException damaged) {
            throw new SettingsException("The built-in certificates of the Official Journal cannot be read.");
        }
    }
}
