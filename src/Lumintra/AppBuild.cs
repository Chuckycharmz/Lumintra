using System.Reflection;

namespace Lumintra;

internal static class AppBuild
{
    // Set only by the Portable publish profile (LumintraPortable=true); Assembly.Location cannot be used because
    // IncludeAllContentForSelfExtract loads the bundled assemblies from an extraction folder.
    public static bool IsPortable { get; } = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Any(attribute => attribute.Key == "LumintraPortable" && attribute.Value == "true");
}
