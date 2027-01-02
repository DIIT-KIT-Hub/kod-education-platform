package odc.validation;

import ch.qos.logback.classic.Level;
import ch.qos.logback.classic.LoggerContext;
import ch.qos.logback.classic.spi.ILoggingEvent;
import ch.qos.logback.core.ConsoleAppender;
import ch.qos.logback.core.rolling.RollingFileAppender;
import ch.qos.logback.core.rolling.SizeAndTimeBasedRollingPolicy;
import ch.qos.logback.core.util.FileSize;
import java.util.Map;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * Where the log goes: always the console, and the files of {@code Logs:FilePath} when it is set, a new one each day.
 *
 * <p>Only the service's own lines and DSS's warnings about the trusted lists, which are public, are written. Everything else
 * is off: what DSS says of a document names its signers and addresses found in it.
 */
final class LogFile {
    private LogFile() {
    }

    /**
     * Sets the log up, in the place of any configuration file.
     *
     * @param environment the variables
     */
    static void configure(final Map<String, String> environment) {
        final LoggerContext context = (LoggerContext) LoggerFactory.getILoggerFactory();
        context.reset();
        final ch.qos.logback.classic.Logger root = context.getLogger(Logger.ROOT_LOGGER_NAME);
        root.setLevel(Level.OFF);
        context.getLogger("odc").setLevel(Level.INFO);
        context.getLogger("eu.europa.esig.dss.tsl").setLevel(Level.WARN);
        context.getLogger("eu.europa.esig.dss.validation.job").setLevel(Level.WARN);

        final ConsoleAppender<ILoggingEvent> console = new ConsoleAppender<>();
        console.setContext(context);
        console.setEncoder(encoder(context));
        console.start();
        root.addAppender(console);

        final String path = Settings.text(environment, "Logs:FilePath", "");
        if (!path.isEmpty()) {
            root.addAppender(files(context, path, environment));
        }
    }

    private static RollingFileAppender<ILoggingEvent> files(
            final LoggerContext context, final String path, final Map<String, String> environment) {
        final RollingFileAppender<ILoggingEvent> files = new RollingFileAppender<>();
        files.setContext(context);
        files.setEncoder(encoder(context));

        final SizeAndTimeBasedRollingPolicy<ILoggingEvent> policy = new SizeAndTimeBasedRollingPolicy<>();
        final String name = path.endsWith(".log") ? path.substring(0, path.length() - ".log".length()) : path;
        final int kept = setting(environment, "Logs:RetainedFiles", 14, 1, 365);
        final int megabytes = setting(environment, "Logs:MaxFileMegabytes", 50, 1, 1000);
        policy.setContext(context);
        policy.setParent(files);
        policy.setFileNamePattern(name + "%d{yyyyMMdd, UTC}_%i.log");
        policy.setMaxFileSize(FileSize.valueOf(megabytes + "MB"));
        policy.setMaxHistory(kept);
        policy.setTotalSizeCap(FileSize.valueOf((long) kept * megabytes + "MB"));
        policy.start();
        files.setRollingPolicy(policy);
        files.start();
        return files;
    }

    private static int setting(final Map<String, String> environment, final String name, final int otherwise, final int least, final int most) {
        try {
            return (int) Settings.number(environment, name, otherwise, least, most);
        } catch (SettingsException wrong) {
            // The log cannot tell of itself yet, and a service without a log would be the worse choice.
            return otherwise;
        }
    }

    private static ClefEncoder encoder(final LoggerContext context) {
        final ClefEncoder encoder = new ClefEncoder();
        encoder.setContext(context);
        encoder.start();
        return encoder;
    }
}
