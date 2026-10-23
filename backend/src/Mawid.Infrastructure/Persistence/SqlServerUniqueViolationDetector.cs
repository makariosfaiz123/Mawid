using System.Reflection;
using System.Text.RegularExpressions;
using Mawid.Domain;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Infrastructure.Persistence;

/// <summary>Recognises SQL Server duplicate-key errors (2627 primary key / unique constraint, 2601 unique index).</summary>
public static partial class SqlServerUniqueViolationDetector
{
    private const int UniqueConstraintViolation = 2627;
    private const int UniqueIndexViolation = 2601;

    private static readonly string[] KnownConstraints = typeof(ConstraintNames)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)
        .ToArray();

    /// <summary>
    /// Returns the violated constraint or index name. The message text is localized by the server, so known
    /// identifiers are searched for first (identifiers are never localized) and the quoted name is a fallback.
    /// </summary>
    public static bool TryGetViolatedConstraint(DbUpdateException exception, out string constraintName)
    {
        constraintName = string.Empty;
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is not SqlException sql)
            {
                continue;
            }

            foreach (SqlError error in sql.Errors)
            {
                if (error.Number is not (UniqueConstraintViolation or UniqueIndexViolation))
                {
                    continue;
                }

                constraintName = KnownConstraints.FirstOrDefault(c => error.Message.Contains(c, StringComparison.Ordinal))
                                 ?? QuotedName(error.Message)
                                 ?? "unknown";
                return true;
            }
        }

        return false;
    }

    private static string? QuotedName(string message) =>
        QuotedRegex().Matches(message)
            .Select(m => m.Groups[1].Value)
            .FirstOrDefault(v => !v.StartsWith("dbo.", StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex("'([^']+)'")]
    private static partial Regex QuotedRegex();
}
