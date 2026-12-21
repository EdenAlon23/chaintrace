using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace ChainTrace.Core.Primitives;

/// <summary>
/// A 20-byte Ethereum account address, always stored lowercase.
/// Ethereum addresses are case-insensitive; mixed case is only an optional EIP-55 checksum,
/// so normalising to lowercase gives one canonical key for joins, uniqueness and hashing.
/// </summary>
public readonly partial record struct EthAddress
{
    private EthAddress(string value) => Value = value;

    public string Value { get; }

    public static EthAddress Parse(string input) =>
        TryParse(input, out var address)
            ? address
            : throw new FormatException("Not a valid Ethereum address: expected 0x followed by 40 hex characters.");

    public static bool TryParse([NotNullWhen(true)] string? input, out EthAddress address)
    {
        address = default;
        if (input is null)
        {
            return false;
        }

        var trimmed = input.Trim();
        if (!Pattern().IsMatch(trimmed))
        {
            return false;
        }

        address = new EthAddress(trimmed.ToLowerInvariant());
        return true;
    }

    public override string ToString() => Value;

    [GeneratedRegex("^0x[0-9a-fA-F]{40}$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
