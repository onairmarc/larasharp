using Laravel.Database;
using Microsoft.Data.Sqlite;

namespace Laravel.Tests.TestSupport;

internal sealed class RecordingUniqueViolationDetector : IMigrationUniqueViolationDetector
{
    public int Calls { get; private set; }

    public bool IsUniqueViolation(Exception error)
    {
        Calls++;
        return error is SqliteException { SqliteExtendedErrorCode: 1555 or 2067 };
    }
}
