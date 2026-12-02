using DAL.Repositories.Interfaces;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists the catalog and serializes publication and cleanup by gym.</summary>
public sealed class VideoLibraryRepository : IVideoLibraryRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the video library persistence context.</summary>
    public VideoLibraryRepository(StaticXDbContext context) { this.context = context; }

    /// <summary>Queries an ordered page within the specified gym.</summary>
    public async Task<IReadOnlyList<LibraryVideo>> ListAsync(int gymId, int skip, int take, string? category, CancellationToken cancellationToken) =>
        await context.Set<LibraryVideo>().AsNoTracking().Where(v => v.GymId == gymId && (category == null || v.Category == category))
            .OrderByDescending(v => v.CreatedAt).ThenBy(v => v.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);

    /// <summary>Finds an entry without distinguishing missing identifiers from those in other gyms.</summary>
    public Task<LibraryVideo?> FindAsync(int gymId, Guid videoId, CancellationToken cancellationToken) =>
        context.Set<LibraryVideo>().AsNoTracking().SingleOrDefaultAsync(v => v.GymId == gymId && v.Id == videoId, cancellationToken);

    /// <summary>Records the pending key before permitting any external write.</summary>
    public async Task BeginUploadAsync(int gymId, string actorId, string key, DateTime expiresAt, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        await RequireTrainerAsync(gymId, actorId, cancellationToken);
        context.Set<VideoObject>().Add(new VideoObject { Key = key, GymId = gymId, PendingUntil = expiresAt, NextAttemptAt = expiresAt });
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Publishes a prepared key and records prior content cleanup in the same transaction.</summary>
    public async Task<LibraryVideo> PublishAsync(int gymId, string actorId, LibraryVideo video, Guid? expectedRevision, DateTime now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        await RequireTrainerAsync(gymId, actorId, cancellationToken);
        var pending = await context.Set<VideoObject>().SingleAsync(o => o.Key == video.ObjectKey && o.GymId == gymId, cancellationToken);
        if (pending.State != "Pending" || pending.PendingUntil <= now) throw new InvalidOperationException("Upload expired.");
        LibraryVideo result;
        if (expectedRevision is null)
        {
            video.GymId = gymId;
            video.Revision = Guid.NewGuid();
            context.Set<LibraryVideo>().Add(video);
            result = video;
        }
        else
        {
            var current = await context.Set<LibraryVideo>().SingleOrDefaultAsync(v => v.GymId == gymId && v.Id == video.Id, cancellationToken)
                ?? throw new KeyNotFoundException();
            if (current.Revision != expectedRevision.Value) throw new InvalidOperationException("Revision conflict.");
            var previous = await context.Set<VideoObject>().SingleAsync(o => o.Key == current.ObjectKey, cancellationToken);
            previous.State = "Cleanup";
            previous.NextAttemptAt = now;
            current.ObjectKey = video.ObjectKey;
            current.Length = video.Length;
            current.Revision = Guid.NewGuid();
            result = current;
        }
        pending.State = "Active";
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return result;
    }

    /// <summary>Deletes the entry and commits durable cleanup with the expected revision.</summary>
    public async Task DeleteAsync(int gymId, string actorId, Guid videoId, Guid expectedRevision, DateTime now, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await TenantAccountLock.AcquireAsync(context, gymId, cancellationToken);
        await RequireTrainerAsync(gymId, actorId, cancellationToken);
        var current = await context.Set<LibraryVideo>().SingleOrDefaultAsync(v => v.GymId == gymId && v.Id == videoId, cancellationToken)
            ?? throw new KeyNotFoundException();
        if (current.Revision != expectedRevision) throw new InvalidOperationException("Revision conflict.");
        var storage = await context.Set<VideoObject>().SingleAsync(o => o.Key == current.ObjectKey, cancellationToken);
        storage.State = "Cleanup";
        storage.NextAttemptAt = now;
        context.Remove(current);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
    }

    /// <summary>Disables an abandoned key before deletion and preserves its retry even on failure.</summary>
    public async Task<bool> CleanupOneAsync(DateTime now, Func<string, CancellationToken, Task> delete, CancellationToken cancellationToken)
    {
        var candidate = await context.Set<VideoObject>().AsNoTracking()
            .Where(o => o.State != "Active" && o.NextAttemptAt <= now)
            .OrderBy(o => o.NextAttemptAt).ThenBy(o => o.Key).FirstOrDefaultAsync(cancellationToken);
        if (candidate is null) return false;
        // Commit the tombstone before external I/O: an expired uploader can never publish again.
        await using (var transaction = await context.Database.BeginTransactionAsync(cancellationToken))
        {
            await TenantAccountLock.AcquireAsync(context, candidate.GymId, cancellationToken);
            var claimed = await context.Set<VideoObject>().Where(o => o.Key == candidate.Key && o.State != "Active" && o.NextAttemptAt <= now &&
                    !context.Set<LibraryVideo>().Any(v => v.ObjectKey == o.Key))
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.State, "Cleanup").SetProperty(o => o.NextAttemptAt, now.AddMinutes(5)), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            if (claimed == 0) return true;
        }
        await delete(candidate.Key, cancellationToken);
        // Retain and periodically retry tombstones, including after a delayed PUT completes after a crash.
        await context.Set<VideoObject>().Where(o => o.Key == candidate.Key && o.State == "Cleanup")
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.NextAttemptAt, now.AddDays(1)), cancellationToken);
        return true;
    }

    /// <summary>Checks current gym access and persisted trainer state and role within the transaction.</summary>
    private async Task RequireTrainerAsync(int gymId, string actorId, CancellationToken cancellationToken)
    {
        if (!await context.GymMemberships.AnyAsync(m => m.AccountId == actorId && m.GymId == gymId && m.Role == AccountRole.Trainer &&
                m.IsAccepted && m.IsEnabled && !m.IsBlocked && !m.StudentAccessSuspended &&
                context.Users.Any(u => u.Id == actorId && u.IsEnabled && u.EmailConfirmed) &&
                context.Gimnasios.Any(g => g.Id == gymId && g.IsEnabled), cancellationToken))
            throw new UnauthorizedAccessException();
    }
}
