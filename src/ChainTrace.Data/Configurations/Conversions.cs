using System.Numerics;
using ChainTrace.Core.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ChainTrace.Data.Configurations;

internal static class Conversions
{
    /// <summary>numeric(78,0) holds every uint256 (2^256 - 1 has 78 digits). Npgsql maps it to BigInteger exactly.</summary>
    public const string Uint256ColumnType = "numeric(78,0)";

    /// <summary>2^256, used in CHECK constraints so the database itself rejects out-of-range amounts.</summary>
    public static readonly string Uint256Bound = (BigInteger.One << 256).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static PropertyBuilder<Uint256> AsUint256(this PropertyBuilder<Uint256> property) =>
        property
            .HasConversion(value => value.Value, stored => Uint256.From(stored))
            .HasColumnType(Uint256ColumnType);

    public static PropertyBuilder<Uint256?> AsNullableUint256(this PropertyBuilder<Uint256?> property) =>
        property
            .HasConversion(new ValueConverter<Uint256, BigInteger>(value => value.Value, stored => Uint256.From(stored)))
            .HasColumnType(Uint256ColumnType);

    public static string Uint256Check(string column) => $"{column} >= 0 AND {column} < {Uint256Bound}";
}
