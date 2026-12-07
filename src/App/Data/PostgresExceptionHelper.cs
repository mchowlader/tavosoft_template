using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace TavoSoft.App.Data;

public static class PostgresExceptionHelper
{
    public static bool IsUniqueViolation(DbUpdateException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception.InnerException is PostgresException postgres
            && string.Equals(postgres.SqlState, PostgresErrorCodes.UniqueViolation, StringComparison.Ordinal);
    }
}
