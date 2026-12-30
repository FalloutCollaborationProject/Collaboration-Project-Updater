using FCPModUpdater.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace FCPModUpdater.Tests.Services;

public sealed class CoreRegistrationTests
{
    [Fact]
    public void OperationsAndDiscoveryResolveWithOneSharedCatalog()
    {
        using var provider = new ServiceCollection().AddFcpCore(settingsStore: SettingsStore.InMemory())
            .BuildServiceProvider();
        Assert.IsType<ModOperationService>(provider.GetRequiredService<IModOperationService>());
        Assert.IsType<ModDiscoveryService>(provider.GetRequiredService<IModDiscoveryService>());
        Assert.Same(provider.GetRequiredService<IGitHubApiService>(), provider.GetRequiredService<IGitHubApiService>());
    }
}
