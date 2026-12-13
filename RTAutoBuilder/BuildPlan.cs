using Kingmaker.EntitySystem.Stats.Base;
using Kingmaker.UnitLogic.Levelup.Selections;
using Kingmaker.UnitLogic.Progression.Paths;

namespace RTAutoBuilder;

public class BuildPlan
{
    public int Version;
    public int PlanVersion;
    public string UnitId = null!;
    public string? Homeworld;
    public string? Origin;
    public string FirstArchetype = null!;
    public string SecondArchetype = null!;
    public string BuildComment = string.Empty;
    public string BuildCode = null!;
    public Dictionary<string, List<PlanRankEntry>> Selections = [];
    public Dictionary<string, int> Attributes = [];
    public Dictionary<string, string> ChargenSelections = [];

    public string? GetChargenSelection(FeatureGroup group)
    {
        return ChargenSelections.TryGetValue(group.ToString(), out var selection) ? selection : null;
    }

    public string? GetChargenFeature(FeatureGroup group)
    {
        return group switch
        {
            FeatureGroup.ChargenHomeworld => Homeworld,
            FeatureGroup.ChargenOccupation => Origin,
            FeatureGroup.ChargenAttribute => null, // handled by the attributes phase patch
            _ => GetChargenSelection(group),
        };
    }

    public bool TryGetStatRanks(string statName, out StatType stat, out int ranks)
    {
        ranks = Attributes.TryGetValue(statName, out var value) ? value : 0;
        stat = default;
        return ranks > 0 && Enum.TryParse(statName, out stat);
    }

    public class PlanRankEntry
    {
        public string FeatureGroup = null!;
        public int Rank;
        public string? Selection;
    }

    public string? GetSelection(BlueprintCareerPath path, int rank, FeatureGroup featureGroup)
    {
        return Selections[path.AssetGuid].FirstOrDefault(x => x.Rank == rank && x.FeatureGroup == featureGroup.ToString())?.Selection;
    }
}