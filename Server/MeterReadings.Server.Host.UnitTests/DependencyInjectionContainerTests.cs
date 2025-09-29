using Microsoft.Extensions.DependencyInjection;

namespace MeterReadings.Server.Host.UnitTests;

public class DependencyInjectionContainerTests
{
    [Test]
    public void ResolveAllRegisteredServices_Success()
    {
        var unresolvedTypes = new List<string>();

        var serviceCollection = new ServiceCollection();
        Program.RegisterServices(serviceCollection, string.Empty);
        using var serviceProvider = serviceCollection.BuildServiceProvider();

        foreach (var serviceDescriptor in serviceCollection
            .Where(s => !s.ServiceType.IsGenericType)
            .Where(s => !s.ServiceType.FullName.StartsWith("Microsoft.AspNetCore.", StringComparison.InvariantCulture)))
        {
            try
            {
                serviceProvider.GetRequiredService(serviceDescriptor.ServiceType!);
            }
            catch
            {
                unresolvedTypes.Add(serviceDescriptor.ServiceType?.FullName ?? string.Empty);
            }
        }

        Assert.That(unresolvedTypes, Is.Empty, message: $"Unresolved types: {string.Join(", ", unresolvedTypes)}");
    }
}
