using MeterReadings.Server.DB.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace MeterReadings.Server.DB.EF;

internal class AccountsRepository : IAccountsRepository
{
    private readonly MeterReadingsContext _context;

    public AccountsRepository(MeterReadingsContext context)
    {
        _context = context;
    }

    public async Task<ISet<int>> GetExistingAsync(ISet<int> accountIds, CancellationToken cancellationToken)
    {
        return await _context
            .Accounts
            .AsNoTracking()
            .Where(a => accountIds.Contains(a.Id))
            .Select(a => a.Id)
            .ToHashSetAsync(cancellationToken);
    }
}
