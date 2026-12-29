using Api.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Api.Tests.Common;

public sealed class PostgresExceptionExtensionsTests
{
    [Fact]
    public void IsUniqueViolation_WhenSqlStateIs23505_ReturnsTrueWithConstraintName()
    {
        var pgException = new PostgresException(
            messageText: "duplicate key value violates unique constraint",
            severity: "ERROR",
            invariantSeverity: "ERROR",
            sqlState: PostgresErrorCodes.UniqueViolation,
            constraintName: "ux_document_permissions_doc_user");
        var dbException = new DbUpdateException("Update failed", pgException);

        var isUnique = dbException.IsUniqueViolation(out var constraintName);

        Assert.True(isUnique);
        Assert.Equal("ux_document_permissions_doc_user", constraintName);
    }

    [Fact]
    public void IsUniqueViolation_WhenDifferentSqlState_ReturnsFalse()
    {
        var pgException = new PostgresException(
            messageText: "could not serialize access",
            severity: "ERROR",
            invariantSeverity: "ERROR",
            sqlState: PostgresErrorCodes.SerializationFailure);
        var dbException = new DbUpdateException("Update failed", pgException);

        var isUnique = dbException.IsUniqueViolation(out var constraintName);

        Assert.False(isUnique);
        Assert.Null(constraintName);
    }

    [Fact]
    public void IsUniqueViolation_WhenInnerExceptionIsNotPostgresException_ReturnsFalse()
    {
        var dbException = new DbUpdateException("Update failed", new InvalidOperationException("Other"));

        var isUnique = dbException.IsUniqueViolation(out var constraintName);

        Assert.False(isUnique);
        Assert.Null(constraintName);
    }
}

