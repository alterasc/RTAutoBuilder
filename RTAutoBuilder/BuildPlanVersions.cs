using Newtonsoft.Json;
using System.Reflection;

namespace RTAutoBuilder;

/**
 * Bit widths of encoded groups per build plan version.
 * Each json in Data/Versions freezes the group bit lengths for one plan version,
 * matching the facts_enumerated.json snapshot from when that version was current.
 * The plan version is read from the $planVersion property, not from the file name.
 */
internal static class BuildPlanVersions
{
    private const string ResourcePrefix = nameof(RTAutoBuilder) + ".Data.Versions.";
    private const string PlanVersionProperty = "$planVersion";

    internal static Dictionary<int, Dictionary<string, int>> GroupBitLengths = [];

    internal static int CurrentVersion { get; private set; }

    internal static bool Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        foreach (var resourceName in assembly.GetManifestResourceNames()
                     .Where(x => x.StartsWith(ResourcePrefix) && x.EndsWith(".json"))
                     .OrderBy(x => x))
        {
            try
            {
                using Stream stream = assembly.GetManifestResourceStream(resourceName);
                using StreamReader reader = new(stream);
                var contents = JsonConvert.DeserializeObject<Dictionary<string, int>>(reader.ReadToEnd())!;
                if (!contents.TryGetValue(PlanVersionProperty, out int planVersion))
                {
                    Main.Log.Log($"Version definition {resourceName} is missing the {PlanVersionProperty} property");
                    continue;
                }
                contents.Remove(PlanVersionProperty);
                GroupBitLengths[planVersion] = contents;
            }
            catch (Exception e)
            {
                Main.Log.LogException($"Could not read group bit lengths from {resourceName}: {e.Message}", e);
            }
        }
        if (GroupBitLengths.Count == 0)
        {
            return false;
        }
        CurrentVersion = GroupBitLengths.Keys.Max();
        return true;
    }

    internal static Dictionary<string, int> GetGroupLengths(int version)
    {
        if (version < GroupBitLengths.Keys.Min())
        {
            throw new Exception($"Invalid code version: {version}");
        }
        if (!GroupBitLengths.TryGetValue(version, out var lengths))
        {
            throw new Exception($"Build is marked for version ({version}) not supported by this mod version. Update the mod.");
        }
        return lengths;
    }
}