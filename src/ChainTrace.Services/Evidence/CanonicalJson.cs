using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace ChainTrace.Services.Evidence;

/// <summary>
/// RFC 8785 (JSON Canonicalization Scheme) for the values evidence uses: objects, arrays, strings,
/// booleans, null and integers within ±(2^53 - 1). Same input, same bytes, on any machine, which is
/// what makes a SHA-256 of evidence reproducible. The analytics service uses the reference Python
/// implementation; a test pins that both produce identical bytes.
///
/// Fractions are refused rather than half-supported: RFC 8785 number formatting follows ECMAScript's
/// shortest round-trip rule, and amounts are decimal strings anyway.
/// </summary>
public static class CanonicalJson
{
    public const long MaxSafeInteger = 9_007_199_254_740_991;

    public static byte[] Serialize(JsonNode? node)
    {
        var builder = new StringBuilder();
        Write(builder, node);
        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    private static void Write(StringBuilder output, JsonNode? node)
    {
        switch (node)
        {
            case null:
                output.Append("null");
                break;
            case JsonObject obj:
                output.Append('{');
                var first = true;
                // RFC 8785 sorts keys by UTF-16 code units, which is exactly ordinal string comparison in .NET.
                foreach (var (key, value) in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    if (!first)
                    {
                        output.Append(',');
                    }

                    first = false;
                    WriteString(output, key);
                    output.Append(':');
                    Write(output, value);
                }

                output.Append('}');
                break;
            case JsonArray array:
                output.Append('[');
                for (var i = 0; i < array.Count; i++)
                {
                    if (i > 0)
                    {
                        output.Append(',');
                    }

                    Write(output, array[i]);
                }

                output.Append(']');
                break;
            case JsonValue value:
                WriteValue(output, value);
                break;
            default:
                throw new ArgumentException("Unsupported JSON node.", nameof(node));
        }
    }

    private static void WriteValue(StringBuilder output, JsonValue value)
    {
        if (value.TryGetValue<string>(out var text))
        {
            WriteString(output, text);
        }
        else if (value.TryGetValue<bool>(out var flag))
        {
            output.Append(flag ? "true" : "false");
        }
        else if (value.TryGetValue<long>(out var number) || TryGetInt(value, out number))
        {
            if (number is > MaxSafeInteger or < -MaxSafeInteger)
            {
                throw new ArgumentException("Integers beyond 2^53 lose precision in JSON; send them as strings.");
            }

            output.Append(number.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            throw new ArgumentException("Only strings, booleans, null and integers are allowed in evidence JSON.");
        }
    }

    private static bool TryGetInt(JsonValue value, out long number)
    {
        if (value.TryGetValue<int>(out var small))
        {
            number = small;
            return true;
        }

        if (value.TryGetValue<byte>(out var tiny))
        {
            number = tiny;
            return true;
        }

        number = 0;
        return false;
    }

    private static void WriteString(StringBuilder output, string text)
    {
        output.Append('"');
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            switch (c)
            {
                case '"': output.Append("\\\""); break;
                case '\\': output.Append("\\\\"); break;
                case '\b': output.Append("\\b"); break;
                case '\f': output.Append("\\f"); break;
                case '\n': output.Append("\\n"); break;
                case '\r': output.Append("\\r"); break;
                case '\t': output.Append("\\t"); break;
                default:
                    if (c < 0x20)
                    {
                        output.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else if (char.IsSurrogate(c))
                    {
                        if (!char.IsHighSurrogate(c) || i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                        {
                            throw new ArgumentException("String contains an unpaired surrogate.");
                        }

                        output.Append(c).Append(text[++i]);
                    }
                    else
                    {
                        output.Append(c);
                    }

                    break;
            }
        }

        output.Append('"');
    }
}
