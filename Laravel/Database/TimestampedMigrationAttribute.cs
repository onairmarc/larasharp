using System.Globalization;

namespace Laravel.Database;

public sealed class TimestampedMigrationAttribute(ushort year, ushort month, ushort day, ushort hour, ushort minute, ushort second, string migrationId)
    : MigrationVersionAttribute(long.Parse(new DateTime(year, month, day, hour, minute, second).ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture),
        CultureInfo.InvariantCulture), migrationId)
{
    public TimestampedMigrationAttribute(ushort year, ushort month, ushort day, ushort hour, ushort minute, string migrationId) : this(year, month, day, hour, minute, 0, migrationId)
    {
    }
}