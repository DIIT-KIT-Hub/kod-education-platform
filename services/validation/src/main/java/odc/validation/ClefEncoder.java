package odc.validation;

import ch.qos.logback.classic.Level;
import ch.qos.logback.classic.spi.ILoggingEvent;
import ch.qos.logback.classic.spi.IThrowableProxy;
import ch.qos.logback.classic.spi.StackTraceElementProxy;
import ch.qos.logback.core.encoder.EncoderBase;
import java.nio.charset.StandardCharsets;
import java.util.LinkedHashMap;
import java.util.Map;
import org.slf4j.event.KeyValuePair;

/**
 * Writes an event as one line of compact JSON (CLEF), as the cabinet and its other services do, with {@code Service} set to
 * {@code validation}. Of an exception it writes the types and the places, never a message: one of DSS may hold a part of the
 * document or a person's name.
 */
final class ClefEncoder extends EncoderBase<ILoggingEvent> {
    /** The key of the trace of the cabinet's request in the context of the thread. */
    static final String TRACE = "TraceId";

    private static final byte[] NOTHING = new byte[0];

    /** The most places of one exception. */
    private static final int MAX_FRAMES = 40;

    @Override
    public byte[] headerBytes() {
        return NOTHING;
    }

    @Override
    public byte[] footerBytes() {
        return NOTHING;
    }

    @Override
    public byte[] encode(final ILoggingEvent event) {
        final Map<String, Object> line = new LinkedHashMap<>();
        line.put("@t", event.getInstant().toString());
        line.put("@mt", event.getMessage());
        line.put("@m", event.getFormattedMessage());
        final String level = levelOf(event.getLevel());
        if (level != null) {
            line.put("@l", level);
        }

        if (event.getThrowableProxy() != null) {
            line.put("@x", describe(event.getThrowableProxy()));
        }

        final String trace = event.getMDCPropertyMap().get(TRACE);
        if (trace != null) {
            line.put("@tr", trace);
        }

        line.put("SourceContext", event.getLoggerName());
        line.put("Service", "validation");
        if (event.getKeyValuePairs() != null) {
            for (final KeyValuePair pair : event.getKeyValuePairs()) {
                line.put(pair.key, pair.value);
            }
        }

        return (Json.write(line) + "\n").getBytes(StandardCharsets.UTF_8);
    }

    private static String levelOf(final Level level) {
        return switch (level.toInt()) {
            case Level.ERROR_INT -> "Error";
            case Level.WARN_INT -> "Warning";
            case Level.DEBUG_INT -> "Debug";
            case Level.TRACE_INT -> "Verbose";
            default -> null;
        };
    }

    private static String describe(final IThrowableProxy thrown) {
        final StringBuilder text = new StringBuilder();
        int depth = 0;
        for (IThrowableProxy cause = thrown; cause != null && depth < 5; cause = cause.getCause(), depth++) {
            text.append(depth == 0 ? "" : "\nCaused by: ").append(cause.getClassName());
            int frames = 0;
            for (final StackTraceElementProxy frame : cause.getStackTraceElementProxyArray()) {
                if (frames++ == MAX_FRAMES) {
                    break;
                }

                text.append("\n   ").append(frame.getSTEAsString());
            }
        }

        return text.toString();
    }
}
