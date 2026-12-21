using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace ChainTrace.Core.Primitives;

/// <summary>A 32-byte transaction hash, stored lowercase as 0x + 64 hex characters.</summary>
public readonly partial record struct TxHash
{
    private TxHash(string value) => Value = value;

    public string Value { get; }

    public static TxHash Parse(string input) =>
        TryParse(input, out var hash)
            ? hash
            : throw new FormatException("Not a valid transaction hash: expected 0x followed by 64 hex characters.");

    public static bool TryParse([NotNullWhen(true)] string? input, out TxHash hash)
    {
        hash = default;
        if (input is null)
        {
            return false;
        }

        var trimmed = input.Trim();
        if (!Pattern().IsMatch(trimmed))
        {
            return false;
        }

        hash = new TxHash(trimmed.ToLowerInvariant());
        return true;
    }

    public override string ToString() => Value;

    [GeneratedRegex("^0x[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
