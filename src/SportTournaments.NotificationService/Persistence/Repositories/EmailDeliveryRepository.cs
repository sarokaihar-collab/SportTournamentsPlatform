using Microsoft.EntityFrameworkCore;
using SportTournaments.NotificationService.Persistence.Entities;

namespace SportTournaments.NotificationService.Persistence.Repositories;

public sealed class EmailDeliveryRepository(NotificationDbContext dbContext) : IEmailDeliveryRepository
{
    public async Task<IReadOnlyList<EmailDelivery>> ClaimBatchAsync(int batchSize, TimeSpan lockDuration, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(lockDuration, TimeSpan.Zero);

        var lockToken = Guid.NewGuid();
        var lockedUntilUtc = DateTimeOffset.UtcNow.Add(lockDuration);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var deliveries = await dbContext.EmailDeliveries
            .FromSqlInterpolated($"""
            SELECT *
            FROM email_deliveries
            WHERE status = {(int)EmailDeliveryStatus.Pending}
              AND next_attempt_at_utc <= NOW()
              AND (
                  locked_until_utc IS NULL
                  OR locked_until_utc <= NOW()
              )
            ORDER BY next_attempt_at_utc, created_at_utc
            LIMIT {batchSize}
            FOR UPDATE SKIP LOCKED
            """)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        foreach (var delivery in deliveries)
        {
            delivery.AcquireLease(lockToken, lockedUntilUtc);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return deliveries;
    }

    public async Task MarkAsFailedAsync(Guid emailDeliveryId, Guid lockToken, string error, TimeSpan retryDelay,
        int maxAttempts, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(retryDelay, TimeSpan.Zero);

        var delivery = await dbContext.EmailDeliveries.SingleOrDefaultAsync(x => x.Id == emailDeliveryId
                     && x.Status == EmailDeliveryStatus.Pending && x.LockToken == lockToken
                     && x.LockedUntilUtc > DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);

        if (delivery is null)
        {
            throw new InvalidOperationException("Email delivery lease is no longer valid.");
        }

        delivery.MarkFailed(error, DateTimeOffset.UtcNow.Add(retryDelay), maxAttempts);

        delivery.ReleaseLease();

        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task MarkAsSentAsync(Guid emailDeliveryId, Guid lockToken, DateTimeOffset sentAtUtc, CancellationToken cancellationToken = default)
    {
        var delivery = await dbContext.EmailDeliveries.SingleOrDefaultAsync(x => x.Id == emailDeliveryId
                                                                                 && x.Status == EmailDeliveryStatus.Pending
                                                                                 && x.LockToken == lockToken
                                                                                 && x.LockedUntilUtc > DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);

        if (delivery is null)
        {
            throw new InvalidOperationException("Email delivery lease is no longer valid.");
        }

        delivery.MarkSent(sentAtUtc);

        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
