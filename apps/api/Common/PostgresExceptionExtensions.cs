using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Api.Common;

// Repository-level helper for translating PostgreSQL constraint failures into domain exceptions.
// Keeps database-specific SQLSTATE codes out of controllers and services.
public static class PostgresExceptionExtensions
{
    // Checks whether an EF Core save failure was caused by PostgreSQL SQLSTATE 23505 (unique violation)
    // and surfaces the violated constraint name so repositories can throw a clear ConflictException.
    public static bool IsUniqueViolation(this DbUpdateException exception, out string? constraintName)
    {
        if (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pgException)
        {
            constraintName = pgException.ConstraintName;
            return true;
        }

        constraintName = null;
        return false;
    }
}

