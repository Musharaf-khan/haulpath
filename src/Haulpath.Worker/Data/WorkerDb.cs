using Microsoft.EntityFrameworkCore;

namespace Haulpath.Worker.Data;

public static class WorkerDb
{
    /// <summary>Retries transient SQL errors, including 40613 while a paused serverless database resumes.</summary>
    public static void Configure(DbContextOptionsBuilder b, string? connectionString) =>
        b.UseSqlServer(connectionString, o => o.EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(15), errorNumbersToAdd: null));
}
