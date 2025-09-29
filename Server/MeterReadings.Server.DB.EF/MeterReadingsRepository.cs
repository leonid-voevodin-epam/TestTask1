using MeterReadings.Server.DB.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MeterReadings.Server.DB.EF;

internal class MeterReadingsRepository : IMeterReadingsRepository
{
    private readonly MeterReadingsContext _context;
    private readonly ILogger<MeterReadingsRepository> _logger;

    public MeterReadingsRepository(MeterReadingsContext context, ILogger<MeterReadingsRepository> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<int> AddRangeAsync(ISet<MeterReading> readings, CancellationToken cancellationToken)
    {
        int successfulCount = 0;

        // Inserting one-by-one as there is no other way to make `SaveChanges[Async]` to not to use transaction and cancel all the batch
        // TODO: Think about alternative way with ExecuteSql or replace the entire layer
        foreach (var reading in readings)
        {
            var entity = new Models.MeterReading()
            {
                AccountId = reading.AccountId,
                ReadAt = reading.ReadAt,
                Value = reading.Value
            };

            try
            {
                var a = _context.MeterReadings.Add(entity);
                await _context.SaveChangesAsync(cancellationToken);
                successfulCount++;

                if (cancellationToken.IsCancellationRequested)
                {
                    return successfulCount;
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Error inserting a reading to DB: accountId = '{accountId}', readAt = '{readAt}', value = '{value}'", reading.AccountId, reading.ReadAt, reading.Value);
                _context.MeterReadings.Remove(entity);
            }
        }
        return successfulCount;
    }

    public async Task<IReadOnlyDictionary<int, DateTime>> GetLastReadingForAccountsAsync(ISet<int> accountIds, CancellationToken cancellationToken)
    {
        return await _context.MeterReadings
            .AsNoTracking()
            .Where(mr => accountIds.Contains(mr.AccountId))
            .GroupBy(mr => mr.AccountId)
            .Select(mrg => new
            {
                accountId = mrg.Key,
                lastReadAt = mrg.Max(mr => mr.ReadAt)
            })
            .ToDictionaryAsync(kv => kv.accountId, kv => kv.lastReadAt, cancellationToken);
    }
}
