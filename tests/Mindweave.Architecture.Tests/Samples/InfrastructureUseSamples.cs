// Samples for the type check of LayeringTests: each writes an Infrastructure name the way the text rule could not see.
namespace Mindweave.Architecture.Tests.Samples;

internal static class UsesInfrastructureInABody
{
    public static string Probe() => Infrastructure.Hosting.AppPaths.Resolve("dev").DataDirectory;
}

internal static class UsesInfrastructureInALambda
{
    public static Func<string> Probe() => () => Infrastructure.Hosting.AppPaths.Resolve("dev").DatabasePath;
}

internal static class UsesNoInfrastructure
{
    public static string Probe() => Path.Combine("a", "b");
}
