namespace MeterReadings.Server.DB.Abstractions;

public interface IAccountsRepository
{
    Task<ISet<int>> GetExistingAsync(ISet<int> accountIds, CancellationToken cancellationToken);
}
