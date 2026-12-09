using System.Data;
using Dapper;
using Npgsql;
using NpgsqlTypes;

namespace EtlTracker.Infrastructure.Persistence;

/// <summary>
/// Maps database timestamps to <see cref="DateTimeOffset"/> for Dapper materialization and parameter binding.
/// </summary>
public sealed class DateTimeOffsetTypeHandler : SqlMapper.TypeHandler<DateTimeOffset>
{
    public override void SetValue(IDbDataParameter parameter, DateTimeOffset value)
    {
        if (parameter is NpgsqlParameter npgsqlParameter)
        {
            npgsqlParameter.NpgsqlDbType = NpgsqlDbType.TimestampTz;
            npgsqlParameter.Value = value.UtcDateTime;
            return;
        }

        parameter.DbType = DbType.DateTimeOffset;
        parameter.Value = value.UtcDateTime;
    }

    public override DateTimeOffset Parse(object value) => value switch
    {
        DateTimeOffset dto => dto,
        DateTime dt when dt.Kind == DateTimeKind.Unspecified => new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)),
        DateTime dt => new DateTimeOffset(dt.ToUniversalTime()),
        string s => DateTimeOffset.Parse(s, System.Globalization.CultureInfo.InvariantCulture),
        _ => throw new DataException($"Cannot convert value of type {value.GetType().FullName} to DateTimeOffset.")
    };
}