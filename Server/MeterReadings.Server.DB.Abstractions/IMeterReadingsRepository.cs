namespace MeterReadings.Server.DB.Abstractions;

public interface IMeterReadingsRepository
{
    Task<IReadOnlyDictionary<int, DateTime>> GetLastReadingForAccountsAsync(ISet<int> accountIds, CancellationToken cancellationToken);
    Task<int> AddRangeAsync(ISet<MeterReading> readings, CancellationToken cancellationToken);
}
