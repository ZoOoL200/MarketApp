using MarketApp.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Infrastructure.Persistence;

public static class DocumentSequences
{
    /// <summary>
    /// Advances the counter of the document's prefix with one atomic upsert and returns the formatted number.
    /// It runs on the context's connection and current transaction: two users saving the same kind of document for the
    /// same branch and day wait on the same counter row, so they can never receive the same number (the unique index on
    /// each Number column is the last guard). If the transaction rolls back, the counter rolls back with it.
    /// </summary>
    public static async Task<string> NextAsync(AppDbContext db, string type, string? branchCode, DateTime atUtc, CancellationToken ct)
    {
        var prefix = DocumentNumber.Prefix(type, branchCode, atUtc);
        var values = await db.Database.SqlQuery<long>($"""
            INSERT INTO "DocumentSequences" ("Prefix", "LastValue") VALUES ({prefix}, 1)
            ON CONFLICT ("Prefix") DO UPDATE SET "LastValue" = "DocumentSequences"."LastValue" + 1
            RETURNING "LastValue" AS "Value"
            """).ToListAsync(ct);
        return DocumentNumber.Format(prefix, values.Single());
    }
}
