using System.Globalization;
using System.Text.RegularExpressions;

namespace ChainTrace.Core.ChainData;

/// <summary>
/// Where a transfer sits inside its transaction: the native value ("native"), an event log ("log:3"),
/// or a call in the execution trace ("trace:0_1_2"). With the transaction and kind it identifies a
/// transfer uniquely, so ingesting the same transaction twice, or from two addresses, never duplicates it.
/// Trace positions are paths into the call tree, not integers, which is why this is text.
/// </summary>
public static partial class TransferPosition
{
    public const string Native = "native";
    public const int MaxLength = 64;

    public static string Log(int logIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(logIndex);
        return "log:" + logIndex.ToString(CultureInfo.InvariantCulture);
    }

    public static string Trace(string traceId)
    {
        if (traceId is null || traceId.Length > MaxLength - 6 || !TracePattern().IsMatch(traceId))
        {
            throw new FormatException("Trace id must be numbers separated by underscores, e.g. 0_1_2.");
        }

        return "trace:" + traceId;
    }

    public static bool IsValid(string? position) => position is not null && position.Length <= MaxLength && Pattern().IsMatch(position);

    /// <summary>The same rule as the database CHECK constraint.</summary>
    public const string SqlPattern = "^(native|log:[0-9]+|trace:[0-9]+(_[0-9]+)*)$";

    [GeneratedRegex(SqlPattern, RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    [GeneratedRegex("^[0-9]+(_[0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex TracePattern();
}
