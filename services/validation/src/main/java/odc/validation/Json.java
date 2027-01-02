package odc.validation;

import java.util.Map;

/**
 * Writes the service's answers and the lines of its log: objects of texts, whole numbers, flags, lists and other objects. The
 * service reads no JSON, so no library is taken in for it.
 */
final class Json {
    private Json() {
    }

    /**
     * Writes a value.
     *
     * @param value a map with names as keys, a collection, a text, a number, a flag or {@code null}
     * @return the JSON, on one line
     */
    static String write(final Object value) {
        final StringBuilder out = new StringBuilder();
        append(out, value);
        return out.toString();
    }

    private static void append(final StringBuilder out, final Object value) {
        switch (value) {
            case null -> out.append("null");
            case Map<?, ?> map -> appendObject(out, map);
            case Iterable<?> items -> appendList(out, items);
            case Boolean flag -> out.append(flag.booleanValue());
            case Integer number -> out.append(number.intValue());
            case Long number -> out.append(number.longValue());
            default -> appendText(out, value.toString());
        }
    }

    private static void appendObject(final StringBuilder out, final Map<?, ?> map) {
        out.append('{');
        String separator = "";
        for (final Map.Entry<?, ?> entry : map.entrySet()) {
            out.append(separator);
            appendText(out, String.valueOf(entry.getKey()));
            out.append(':');
            append(out, entry.getValue());
            separator = ",";
        }

        out.append('}');
    }

    private static void appendList(final StringBuilder out, final Iterable<?> items) {
        out.append('[');
        String separator = "";
        for (final Object item : items) {
            out.append(separator);
            append(out, item);
            separator = ",";
        }

        out.append(']');
    }

    private static void appendText(final StringBuilder out, final String text) {
        out.append('"');
        for (int i = 0; i < text.length(); i++) {
            final char c = text.charAt(i);
            if (c == '"' || c == '\\') {
                out.append('\\').append(c);
            } else if (c < 0x20 || c == 0x7f || c == 0x85 || c == 0x2028 || c == 0x2029 || isLoneSurrogate(text, i)) {
                // Also what a reader of the log would take for the end of the line, and what is no text at all.
                out.append(String.format("\\u%04x", isLoneSurrogate(text, i) ? 0xfffd : (int) c));
            } else {
                out.append(c);
            }
        }

        out.append('"');
    }

    private static boolean isLoneSurrogate(final String text, final int at) {
        final char c = text.charAt(at);
        if (Character.isHighSurrogate(c)) {
            return at + 1 >= text.length() || !Character.isLowSurrogate(text.charAt(at + 1));
        }

        return Character.isLowSurrogate(c) && (at == 0 || !Character.isHighSurrogate(text.charAt(at - 1)));
    }
}
