using System;
using Microsoft.Extensions.DependencyInjection;

namespace AdaptablePlan.UI;

public static class ViewModelLocator
{
    private static IServiceProvider? _services;

    /// <summary>Call once from Program.Main after building the DI container.</summary>
    public static void Initialize(IServiceProvider services)
    {
        _services = services;
    }

    public static IServiceProvider Services => _services
        ?? throw new InvalidOperationException("ViewModelLocator is not initialized.");
}
