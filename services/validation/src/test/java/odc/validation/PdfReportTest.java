package odc.validation;

import static org.junit.jupiter.api.Assertions.assertEquals;
import static org.junit.jupiter.api.Assertions.assertThrows;
import static org.junit.jupiter.api.Assertions.assertTrue;
import static org.junit.jupiter.api.Assumptions.assumeTrue;

import eu.europa.esig.dss.simplereport.SimpleReportFacade;
import eu.europa.esig.dss.simplereport.jaxb.XmlSimpleReport;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Collections;
import java.util.Date;
import java.util.List;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.io.TempDir;

/**
 * The PDF of a report. Drawing one needs the Liberation fonts of the image, so that test runs where they are installed (the
 * build server, the image's machine) and is skipped elsewhere.
 */
class PdfReportTest {
    private static final Path FONTS = Path.of("/usr/share/fonts/truetype/liberation");

    @Test
    void drawsAReportWithItsOwnFonts() throws Exception {
        assumeTrue(Files.isReadable(FONTS.resolve("LiberationSans-Regular.ttf")), "The Liberation fonts are not installed here.");
        final XmlSimpleReport report = new XmlSimpleReport();
        report.setValidationTime(new Date(0));
        report.setSignaturesCount(0);
        report.setValidSignaturesCount(0);

        // The fonts are read through the writer's own resolver, which gives nothing else: FOP's default one knows no "font:".
        final byte[] pdf = new PdfReport(FONTS).draw(SimpleReportFacade.newFacade().marshall(report, false));

        assertEquals("%PDF-", new String(pdf, 0, 5, StandardCharsets.ISO_8859_1));
        assertTrue(new String(pdf, StandardCharsets.ISO_8859_1).contains("LiberationSans"));
    }

    @Test
    void drawsReportsAskedForAtOnceWithTheFonts() throws Exception {
        assumeTrue(Files.isReadable(FONTS.resolve("LiberationSans-Regular.ttf")), "The Liberation fonts are not installed here.");
        final XmlSimpleReport report = new XmlSimpleReport();
        report.setValidationTime(new Date(0));
        report.setSignaturesCount(0);
        report.setValidSignaturesCount(0);
        final String xml = SimpleReportFacade.newFacade().marshall(report, false);

        // Found live: two first reports at once left FOP without the fonts, and every PDF after them came in Helvetica.
        final PdfReport writer = new PdfReport(FONTS);
        final List<Callable<byte[]>> together = Collections.nCopies(6, () -> writer.draw(xml));
        final ExecutorService threads = Executors.newFixedThreadPool(6);
        try {
            for (final Future<byte[]> drawn : threads.invokeAll(together)) {
                assertTrue(new String(drawn.get(), StandardCharsets.ISO_8859_1).contains("LiberationSans"));
            }
        } finally {
            threads.shutdownNow();
        }
    }

    @Test
    void refusesAFolderWithoutTheFonts(@TempDir final Path empty) {
        assertThrows(SettingsException.class, () -> new PdfReport(empty));
    }
}
