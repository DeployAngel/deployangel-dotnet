using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DeployAngel.Core;

internal sealed record PackageInfo(string Name, string Version);

/// <summary>
/// The NuGet packages the app was built with, from its .deps.json files, so
/// DeployAngel can match them against security advisories. The runtime
/// names those files in APP_CONTEXT_DEPS_FILES, joined with ';' on every
/// platform (not the path separator). Only "package" libraries
/// are kept: the app's own projects and the shared framework aren't NuGet
/// packages. Read once per process, off the request path.
/// </summary>
internal static class Packages
{
    public const int Max = 2_000;

    public static List<PackageInfo> Read() => Read(AppContext.GetData("APP_CONTEXT_DEPS_FILES") as string);

    public static List<PackageInfo> Read(string? depsFiles)
    {
        var packages = new Dictionary<string, PackageInfo>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(depsFiles)) return new List<PackageInfo>();
        foreach (var path in depsFiles.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                if (!File.Exists(path)) continue;
                using var document = JsonDocument.Parse(File.ReadAllBytes(path));
                if (!document.RootElement.TryGetProperty("libraries", out var libraries) || libraries.ValueKind != JsonValueKind.Object)
                    continue;
                foreach (var library in libraries.EnumerateObject())
                {
                    if (library.Value.ValueKind != JsonValueKind.Object) continue;
                    if (!library.Value.TryGetProperty("type", out var type) || type.GetString() != "package") continue;
                    var slash = library.Name.LastIndexOf('/');
                    if (slash <= 0 || slash == library.Name.Length - 1) continue;
                    var name = library.Name[..slash];
                    packages.TryAdd(name, new PackageInfo(name, library.Name[(slash + 1)..]));
                }
            }
            catch (Exception)
            {
                // A deps file that can't be read leaves the others' packages.
            }
        }
        return packages.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Take(Max).ToList();
    }
}
