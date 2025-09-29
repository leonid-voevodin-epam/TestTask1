using MeterReadings.Server.BL;
using MeterReadings.Server.BL.Abstractions;

#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Microsoft.Extensions.DependencyInjection;
#pragma warning restore IDE0130 // Namespace does not match folder structure

public static class ServiceCollectionExtension
{
    public static IServiceCollection AddBusinessLogicLayer(this IServiceCollection services)
    {
        return services
            .AddScoped<IFileProcessor, FileProcessor>()
            .AddTransient<ICsvParser, CsvParser>();
    }
}
