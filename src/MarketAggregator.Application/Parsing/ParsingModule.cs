using System.Reflection;
using MarketAggregator.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MarketAggregator.Application.Parsing;

public static class ParsingModule
{
    public static IServiceCollection AddMarketAggregatorParsing(this IServiceCollection services)
        => services.AddQuoteParsersFrom(typeof(ParsingModule).Assembly);

    public static IServiceCollection AddQuoteParsersFrom(this IServiceCollection services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assembly);

        var types = assembly.GetTypes()
            .Where(static t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false })
            .OrderBy(static t => t.FullName, StringComparer.Ordinal);

        foreach (var type in types)
        {
            foreach (var normalizer in type.GetInterfaces().Where(IsNormalizerInterface))
            {
                services.TryAddSingleton(normalizer, type);
            }

            if (typeof(IQuoteParser).IsAssignableFrom(type))
            {
                services.TryAddEnumerable(ServiceDescriptor.Singleton(typeof(IQuoteParser), type));
            }
        }

        return services;
    }

    private static bool IsNormalizerInterface(Type contract)
        => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IQuoteNormalizer<>);
}
