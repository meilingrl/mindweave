using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;

namespace Mindweave.Desktop.Tests;

/// <summary>The event handlers the root services hold, to check that a rebuilt view leaves none behind.</summary>
internal static class EventHandlers
{
    /// <summary>
    /// The handlers on every event (and every other delegate) each root service holds, by its type and field. Events that
    /// forward to another service (<c>ConversationService.ActivityChanged</c>) are counted on that service.
    /// </summary>
    public static Dictionary<string, int> HandlerCounts(IServiceProvider root)
    {
        var registrations = root.GetRequiredService<CompositionRoot.RootRegistrations>();
        var services = registrations.Descriptors
            .Where(d => d.Lifetime == ServiceLifetime.Singleton && !d.ServiceType.IsGenericTypeDefinition && !d.IsKeyedService)
            .Select(d => d.ServiceType)
            .Distinct()
            .SelectMany(root.GetServices)
            .OfType<object>()
            .Distinct(ReferenceEqualityComparer.Instance);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var service in services)
        {
            for (var type = service.GetType(); type is not null; type = type.BaseType)
            {
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (typeof(Delegate).IsAssignableFrom(field.FieldType))
                    {
                        var key = $"{service.GetType().FullName}#{RuntimeHelpers.GetHashCode(service)}.{type.Name}.{field.Name}";
                        counts[key] = (field.GetValue(service) as Delegate)?.GetInvocationList().Length ?? 0;
                    }
                }
            }
        }

        return counts;
    }

    /// <summary>The handler counts are the same; the message lists each one that differs.</summary>
    public static void AssertSame(Dictionary<string, int> expected, Dictionary<string, int> actual)
    {
        var differences = expected.Keys.Union(actual.Keys)
            .Where(k => expected.GetValueOrDefault(k) != actual.GetValueOrDefault(k))
            .Select(k => $"{k}: {expected.GetValueOrDefault(k)} -> {actual.GetValueOrDefault(k)}")
            .ToList();
        Assert.True(differences.Count == 0, string.Join(Environment.NewLine, differences));
    }
}
