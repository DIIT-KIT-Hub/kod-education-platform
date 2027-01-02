package odc.validation;

import eu.europa.esig.dss.simplereport.SimpleReportFacade;
import eu.europa.esig.dss.simplereport.jaxb.XmlSimpleReport;
import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.FileNotFoundException;
import java.io.IOException;
import java.io.OutputStream;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Date;
import java.util.Map;
import jakarta.xml.bind.JAXBException;
import javax.xml.transform.TransformerException;
import javax.xml.transform.sax.SAXResult;
import org.apache.fop.apps.FOPException;
import org.apache.fop.apps.FOUserAgent;
import org.apache.fop.apps.FopConfParser;
import org.apache.fop.apps.FopFactory;
import org.apache.fop.apps.MimeConstants;
import org.apache.xmlgraphics.io.Resource;
import org.apache.xmlgraphics.io.ResourceResolver;
import org.xml.sax.SAXException;

/**
 * Draws DSS's simple report as a PDF, by the stylesheet of DSS and Apache FOP. Nothing is fetched meanwhile: FOP is given two
 * fonts by their names and no other file or address.
 *
 * <p>One report at a time, and the first one as the service starts. FOP reads its configuration at the first report, and two
 * first reports at once left it without the fonts for good: every later PDF was drawn in Helvetica, which has no Cyrillic or
 * Greek letter (found live). A PDF that does not hold the fonts is therefore never given out.
 */
final class PdfReport {
    private static final String CONFIGURATION = """
            <fop version="1.0">
              <use-cache>false</use-cache>
              <renderers>
                <renderer mime="application/pdf">
                  <fonts>
                    <font kerning="yes" embed-url="font:/regular.ttf">
                      <font-triplet name="sans-serif" style="normal" weight="normal"/>
                    </font>
                    <font kerning="yes" embed-url="font:/bold.ttf">
                      <font-triplet name="sans-serif" style="normal" weight="bold"/>
                    </font>
                  </fonts>
                </renderer>
              </renderers>
            </fop>
            """;

    /** The name every PDF drawn with the fonts of this service holds. */
    private static final String FONT = "LiberationSans";

    private final FopFactory factory;

    /**
     * Prepares the writer.
     *
     * @param fontFolder the folder with the Liberation fonts, which know Cyrillic and Greek names
     * @throws SettingsException when a font is missing
     */
    PdfReport(final Path fontFolder) throws SettingsException {
        final Map<String, Path> fonts = Map.of(
                "font:/regular.ttf", fontFolder.resolve("LiberationSans-Regular.ttf"),
                "font:/bold.ttf", fontFolder.resolve("LiberationSans-Bold.ttf"));
        for (final Path font : fonts.values()) {
            if (!Files.isReadable(font)) {
                throw new SettingsException("Reports:FontFolder holds no " + font.getFileName() + ".");
            }
        }

        try {
            // FOP's own reader of the configuration: a configuration handed to the factory's builder directly leaves the fonts
            // with FOP's default resolver, which opens addresses itself and knows no "font:".
            factory = new FopConfParser(
                    new ByteArrayInputStream(CONFIGURATION.getBytes(StandardCharsets.UTF_8)), URI.create("none:/"), new FontsAlone(fonts))
                    .getFopFactoryBuilder()
                    .build();
        } catch (SAXException | IOException broken) {
            throw new SettingsException("The report writer cannot be set up.");
        }

        try {
            final XmlSimpleReport nothing = new XmlSimpleReport();
            nothing.setValidationTime(new Date(0));
            nothing.setSignaturesCount(0);
            nothing.setValidSignaturesCount(0);
            draw(SimpleReportFacade.newFacade().marshall(nothing, false));
        } catch (JAXBException | SAXException | IOException | TransformerException | RuntimeException broken) {
            throw new SettingsException("The report writer cannot draw a report with the fonts of Reports:FontFolder.");
        }
    }

    /**
     * Draws a report.
     *
     * @param simpleReport the XML of the simple report
     * @return the PDF
     * @throws IOException          when it could not be written, or was written without the fonts
     * @throws TransformerException when the report could not be read
     */
    synchronized byte[] draw(final String simpleReport) throws IOException, TransformerException {
        final ByteArrayOutputStream out = new ByteArrayOutputStream();
        final FOUserAgent agent = factory.newFOUserAgent();
        agent.setProducer("EU DSS");
        agent.setCreator("EU DSS");
        try {
            final SAXResult result = new SAXResult(factory.newFop(MimeConstants.MIME_PDF, agent, out).getDefaultHandler());
            SimpleReportFacade.newFacade().generatePdfReport(simpleReport, result);
        } catch (FOPException failed) {
            throw new IOException(failed);
        }

        final byte[] pdf = out.toByteArray();
        if (!new String(pdf, StandardCharsets.ISO_8859_1).contains(FONT)) {
            throw new IOException("The report was drawn without its fonts.");
        }

        return pdf;
    }

    /** Gives FOP the two fonts and refuses everything else. */
    private record FontsAlone(Map<String, Path> fonts) implements ResourceResolver {
        @Override
        public Resource getResource(final URI uri) throws IOException {
            final Path font = fonts.get(uri.toString());
            if (font == null) {
                throw new FileNotFoundException("Nothing but the fonts is read.");
            }

            return new Resource(Files.newInputStream(font));
        }

        @Override
        public OutputStream getOutputStream(final URI uri) throws IOException {
            throw new FileNotFoundException("Nothing is written beside the report.");
        }
    }
}
