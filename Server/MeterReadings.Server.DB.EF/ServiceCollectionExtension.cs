using MeterReadings.Server.DB.Abstractions;
using MeterReadings.Server.DB.EF;
using Microsoft.EntityFrameworkCore;

#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Microsoft.Extensions.DependencyInjection;
#pragma warning restore IDE0130 // Namespace does not match folder structure

public static class ServiceCollectionExtension
{
    public static IServiceCollection AddDatabaseLayer(this IServiceCollection services, string connectionString)
    {
        return services.AddDbContext<MeterReadingsContext>(o => o.UseSqlServer(connectionString))
            .AddTransient<IMeterReadingsRepository, MeterReadingsRepository>()
            .AddTransient<IAccountsRepository, AccountsRepository>();
    }
}
