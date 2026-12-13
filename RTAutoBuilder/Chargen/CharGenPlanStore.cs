using Kingmaker.UI.MVVM.VM.CharGen;
using Kingmaker.UI.MVVM.VM.CharGen.Phases.Pregen;
using System.Runtime.CompilerServices;

namespace RTAutoBuilder.Chargen;

/**
 * Chargen state
 */
internal static class CharGenPlanStore
{
    private static readonly ConditionalWeakTable<CharGenContext, BuildPlan> PlansByContext = new();
    private static readonly ConditionalWeakTable<CharGenPregenSelectorItemVM, BuildPlan> PlansByItem = new();
    private static readonly ConditionalWeakTable<CharGenPregenPhaseVM, CharGenPregenPhaseVM> InitializedPhases = new();

    internal static BuildPlan? GetPlan(CharGenContext? context)
    {
        return context != null && PlansByContext.TryGetValue(context, out var plan) ? plan : null;
    }

    internal static void SetPlan(CharGenContext context, BuildPlan? plan)
    {
        if (plan != null)
        {
            PlansByContext.Remove(context);
            PlansByContext.Add(context, plan);
        }
        else
        {
            PlansByContext.Remove(context);
        }
    }

    /** the plan a build card stands for */
    internal static BuildPlan? GetPlanForItem(CharGenPregenSelectorItemVM? item)
    {
        return item != null && PlansByItem.TryGetValue(item, out var plan) ? plan : null;
    }

    internal static void SetPlanForItem(CharGenPregenSelectorItemVM item, BuildPlan plan)
    {
        PlansByItem.Remove(item);
        PlansByItem.Add(item, plan);
    }

    /** whether the mod's build cards were already appended to this pregen phase instance */
    internal static bool IsInitialized(CharGenPregenPhaseVM phase)
    {
        return InitializedPhases.TryGetValue(phase, out _);
    }

    internal static void MarkInitialized(CharGenPregenPhaseVM phase)
    {
        InitializedPhases.Remove(phase);
        InitializedPhases.Add(phase, phase);
    }
}