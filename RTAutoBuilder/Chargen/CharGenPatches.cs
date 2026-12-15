using HarmonyLib;
using Kingmaker.Blueprints;
using Kingmaker.PubSubSystem.Core;
using Kingmaker.UI.MVVM.View.CharGen.Common.Phases.Pregen;
using Kingmaker.UI.MVVM.View.Pantograph;
using Kingmaker.UI.MVVM.VM.CharGen;
using Kingmaker.UI.MVVM.VM.CharGen.Phases;
using Kingmaker.UI.MVVM.VM.CharGen.Phases.Career;
using Kingmaker.UI.MVVM.VM.CharGen.Phases.Pregen;
using Kingmaker.UI.MVVM.VM.CharGen.Phases.Stats;
using Kingmaker.UnitLogic.Progression.Features;
using Kingmaker.UnitLogic.Progression.Paths;
using Owlcat.Runtime.UniRx;
using System.Reflection;
using BackgroundPhaseVM = Kingmaker.UI.MVVM.VM.CharGen.Phases.BackgroundBase.CharGenBackgroundBasePhaseVM<Kingmaker.UI.MVVM.VM.CharGen.Phases.BackgroundBase.CharGenBackgroundBaseItemVM>;

namespace RTAutoBuilder.Chargen;

public static class CharGenPatches
{
    public const int ChargenAttributeAdvancements = 6;

    /**
     * Populates options with builds from mod
     */
    [HarmonyPatch(typeof(CharGenPregenPhaseVM), nameof(CharGenPregenPhaseVM.SetPregen))]
    internal static class CharGenPregenPhase_Patches
    {
        [HarmonyPostfix]
        internal static void SetPregen_Postfix(CharGenPregenPhaseVM __instance, CharGenPregenSelectorItemVM pregenVM)
        {
            try
            {
                var plan = CharGenPlanStore.GetPlanForItem(pregenVM);
                CharGenPlanStore.SetPlan(__instance.CharGenContext, plan);
                if (!CharGenPlanStore.IsInitialized(__instance) && __instance.m_PregenEntitiesList.Count > 0)
                {
                    CharGenPlanStore.MarkInitialized(__instance);
                    AddBuildEntries(__instance);
                }
                if (plan != null)
                {
                    // weirdly name doesn't properly show on selecting fake new options, so
                    // we force it to re-render.
                    DelayedInvoker.InvokeInFrames(() => RebindPantograph(pregenVM), 2);
                }
            }
            catch (Exception e)
            {
                Main.Log.LogException("[CharGen] couldn't handle pregen selection", e);
            }
        }

        /// <summary>
        /// Forces text to reappear
        /// </summary>
        /// <param name="itemVM"></param>
        private static void RebindPantograph(CharGenPregenSelectorItemVM itemVM)
        {
            try
            {
                var view = UnityEngine.Object.FindObjectsByType<CharGenPregenSelectorItemView>(UnityEngine.FindObjectsSortMode.None)
                    .FirstOrDefault(v => v.ViewModel == itemVM);
                var config = view?.PantographConfig;
                if (config == null)
                {
                    Main.Log.Log("[CharGen] could not find pregen card view for pantograph rebind");
                    return;
                }
                EventBus.RaiseEvent((IPantographHandler h) => h.Bind(config));
            }
            catch (Exception e)
            {
                Main.Log.LogException("[CharGen] pantograph rebind failed", e);
            }
        }

        /// <summary>
        /// Adds build entries.
        /// </summary>
        /// <param name="phase"></param>
        private static void AddBuildEntries(CharGenPregenPhaseVM phase)
        {
            RefreshSavedPlans();
            var plans = GetPlansForPhase(phase.CharGenContext.CharGenConfig);
            foreach (var plan in plans)
            {
                try
                {
                    var item = new CharGenPregenSelectorItemVM(null, isCustomCharacter: true);
                    item.m_CharacterName.Value = DescribePlan(plan);
                    CharGenPlanStore.SetPlanForItem(item, plan);
                    phase.m_PregenEntitiesList.Add(item);
                }
                catch (Exception e)
                {
                    Main.Log.LogException($"[CharGen] couldn't add build card for plan {plan.BuildCode}", e);
                }
            }
            Main.Log.Log($"[CharGen] added {plans.Count} build card(s) to character selection");
        }

        /**
         * Main menu (new game): RT builds only.
         * Normal mercenary creation: RT and mercs
         * Navigator mercenary: only navigator mercs
         */
        private static List<BuildPlan> GetPlansForPhase(CharGenConfig config)
        {
            IEnumerable<BuildPlan> plans = Main.Settings.BuildPlans;
            switch (config.Mode)
            {
                case CharGenConfig.CharGenMode.NewGame:
                    plans = plans.Where(p => p.UnitId == nameof(CharacterEnum.RogueTrader));
                    break;
                case CharGenConfig.CharGenMode.NewCompanion:
                    if (config.CompanionType == CharGenConfig.CharGenCompanionType.Navigator)
                    {
                        plans = plans.Where(p => p.UnitId == nameof(CharacterEnum.CustomNavigator));
                    }
                    else
                    {
                        var mercPlans = plans.Where(p => p.UnitId == nameof(CharacterEnum.CustomCompanion)).ToList();
                        var nonCopiedRTPlans = plans.Where(p => p.UnitId == nameof(CharacterEnum.RogueTrader))
                            .Select(plan => (plan, NewCode: BuildCodeDecoder.ReencodeAsCharacter(plan.BuildCode, CharacterEnum.CustomCompanion)))
                            .Where(x => !mercPlans.Any(y => x.NewCode == y.BuildCode))
                            .Select(x => x.plan)
                            .ToList();
                        plans = [.. mercPlans, .. nonCopiedRTPlans];
                    }
                    break;
                default:
                    return [];
            }
            return plans
                .OrderByDescending(p => p.UnitId == nameof(CharacterEnum.RogueTrader))
                .ThenByDescending(p => p.UnitId == nameof(CharacterEnum.CustomCompanion))
                .ThenBy(p => p.BuildCode)
                .ToList();
        }
    }

    /**
     * Selects entry according to plan
     */
    [HarmonyPatch]
    internal static class CharGenBackgroundPhase_Patches
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(BackgroundPhaseVM), nameof(BackgroundPhaseVM.HandleLevelUpManager));
            yield return AccessTools.Method(typeof(BackgroundPhaseVM), nameof(BackgroundPhaseVM.OnBeginDetailedView));
        }

        [HarmonyPostfix]
        internal static void FillBackgroundPhase_Postfix(CharGenPhaseBaseVM __instance)
        {
            try
            {
                var plan = CharGenPlanStore.GetPlan(__instance.CharGenContext);
                if (plan == null)
                {
                    return;
                }
                if (__instance is not BackgroundPhaseVM phase)
                {
                    return;
                }
                var target = plan.GetChargenFeature(phase.FeatureGroup);
                if (string.IsNullOrEmpty(target))
                {
                    return;
                }
                var match = phase.Items.FirstOrDefault(item => item.Feature?.AssetGuid == target);
                if (match == null)
                {
                    Main.Log.Log($"[CharGen] no selectable item for group {phase.FeatureGroup} matching {target}");
                    return;
                }
                if (phase.SelectedItem.Value != null)
                {
                    Main.Log.Log($"[CharGen] selecting {match.DisplayName} for {phase.FeatureGroup} from build plan");
                    phase.SelectedItem.Value = match;
                }
            }
            catch (Exception e)
            {
                Main.Log.LogException("[CharGen] couldn't fill phase from build plan", e);
            }
        }
    }

    /**
     * Character creation: preselects the plan's first career in the career phase.
     */
    [HarmonyPatch(typeof(CharGenCareerPhaseVM), nameof(CharGenCareerPhaseVM.OnBeginDetailedView))]
    internal static class CharGenCareerPhase_Patches
    {
        [HarmonyPostfix]
        internal static void OnBeginDetailedView_Postfix(CharGenCareerPhaseVM __instance)
        {
            var plan = CharGenPlanStore.GetPlan(__instance.CharGenContext);
            if (plan == null)
            {
                return;
            }
            try
            {
                var career = ResourcesLibrary.TryGetBlueprint<BlueprintCareerPath>(plan.FirstArchetype);
                var progression = __instance.UnitProgressionVM;
                var careerVm = progression?.AllCareerPaths.FirstOrDefault(vm => vm.CareerPath == career);
                if (progression == null || careerVm == null)
                {
                    Main.Log.Log($"[CharGen] career {plan.FirstArchetype} is not available in this char gen");
                    return;
                }
                Main.Log.Log($"[CharGen] selecting career {career?.Name} from build plan");
                progression.PreselectedCareer.Value = careerVm;
            }
            catch (Exception e)
            {
                Main.Log.LogException("[CharGen] couldn't preselect career from build plan", e);
            }
        }
    }

    /**
     * Sets stat bonuses
     */
    [HarmonyPatch]
    internal static class CharGenAttributesPhase_Patches
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CharGenAttributesPhaseVM), nameof(CharGenAttributesPhaseVM.HandleLevelUpManager));
            yield return AccessTools.Method(typeof(CharGenAttributesPhaseVM), nameof(CharGenAttributesPhaseVM.OnBeginDetailedView));
        }

        [HarmonyPostfix]
        internal static void FillAttributes_Postfix(CharGenAttributesPhaseVM __instance)
        {
            var plan = CharGenPlanStore.GetPlan(__instance.CharGenContext);
            if (plan == null)
            {
                return;
            }
            try
            {
                if (__instance.m_SelectionStates.Count == 0 || __instance.m_SelectionStates.Any(state => state.IsMade))
                {
                    return;
                }
                var requested = 0;
                foreach (var entry in plan.Attributes)
                {
                    if (!plan.TryGetStatRanks(entry.Key, out var stat, out var ranks))
                    {
                        if (ranks > 0)
                        {
                            Main.Log.Log($"[CharGen] unknown stat in build plan: {entry.Key}");
                        }
                        continue;
                    }
                    for (var i = 0; i < ranks; i++)
                    {
                        __instance.TryAdvanceStat(stat, advance: true);
                        requested++;
                    }
                }
                if (requested < ChargenAttributeAdvancements)
                {
                    Main.Log.Log($"[CharGen] build plan requests {requested} attribute advancements; spread the remaining ones manually");
                }
            }
            catch (Exception e)
            {
                Main.Log.LogException("[CharGen] couldn't spread attributes from build plan", e);
            }
        }
    }

    /**
     * Applies build when chargen finishes
     */
    [HarmonyPatch(typeof(CharGenVM), nameof(CharGenVM.CloseWithComplete))]
    internal static class CharGenVM_Patches
    {
        [HarmonyPostfix]
        internal static void CloseWithComplete_Postfix(CharGenVM __instance)
        {
            try
            {
                var plan = CharGenPlanStore.GetPlan(__instance.CharGenContext);
                if (plan == null)
                {
                    return;
                }
                CharGenPlanStore.SetPlan(__instance.CharGenContext, null);
                var unit = __instance.CharGenContext.CurrentUnit.Value;
                var settings = SaveSpecificSettings.Instance;
                if (settings != null && unit != null)
                {
                    if (__instance.m_IsCustomCompanionChargen && plan.UnitId == nameof(CharacterEnum.RogueTrader))
                    {
                        var newCode = BuildCodeDecoder.ReencodeAsCharacter(plan.BuildCode, CharacterEnum.CustomCompanion);
                        var existing = Main.Settings.BuildPlans.FirstOrDefault(x => x.BuildCode == newCode);
                        if (existing != null)
                        {
                            settings.AppliedBuilds[unit.UniqueId] = existing.BuildCode;
                        }
                        else
                        {
                            var copy = BuildCodeDecoder.Decode(newCode);
                            if (!string.IsNullOrEmpty(plan.BuildComment))
                            {
                                copy.BuildComment = $"From: {plan.BuildComment}";
                            }
                            Main.Settings.BuildPlans.Add(copy);
                            Main.Settings.Save();
                            settings.AppliedBuilds[unit.UniqueId] = copy.BuildCode;
                        }
                    }
                    else
                    {
                        settings.AppliedBuilds[unit.UniqueId] = plan.BuildCode;
                    }
                    Main.Log.Log($"[CharGen] activated build plan for {unit.CharacterName}");
                }
                else
                {
                    Main.Log.Log($"[CharGen] could not activate build plan, no settings available");
                }
            }
            catch (Exception e)
            {
                Main.Log.LogException("[CharGen] couldn't activate build plan after char gen", e);
            }
        }
    }
    public static string DescribePlan(BuildPlan plan)
    {
        var homeworld = ResourcesLibrary.TryGetBlueprint<BlueprintFeature>(plan.Homeworld)?.Name;
        var origin = ResourcesLibrary.TryGetBlueprint<BlueprintFeature>(plan.Origin)?.Name;
        var firstArch = ResourcesLibrary.TryGetBlueprint<BlueprintCareerPath>(plan.FirstArchetype)?.Name;
        var secondArch = ResourcesLibrary.TryGetBlueprint<BlueprintCareerPath>(plan.SecondArchetype)?.Name;
        var parts = new[] { homeworld, origin, firstArch, secondArch }.Where(name => !string.IsNullOrEmpty(name)).ToList();
        return string.Join(" / ", parts);
    }

    /**
     * Plans loaded from settings may predate newer BuildPlan fields;
     * re-decode each from its code so all data is current.
     */
    public static void RefreshSavedPlans()
    {
        var changed = false;
        foreach (var plan in Main.Settings.BuildPlans.Where(x => x.PlanVersion < BuildCodeDecoder.CurrentBuildPlanVersion))
        {
            try
            {
                var fresh = BuildCodeDecoder.Decode(plan.BuildCode);
                plan.UnitId = fresh.UnitId;
                plan.FirstArchetype = fresh.FirstArchetype;
                plan.SecondArchetype = fresh.SecondArchetype;
                plan.Homeworld = fresh.Homeworld;
                plan.Origin = fresh.Origin;
                plan.Selections = fresh.Selections;
                plan.Attributes = fresh.Attributes;
                plan.ChargenSelections = fresh.ChargenSelections;
                plan.PlanVersion = BuildCodeDecoder.CurrentBuildPlanVersion;
                changed = true;
            }
            catch (Exception e)
            {
                Main.Log.LogException($"Could not re-decode saved plan {plan.BuildCode}", e);
            }
        }
        if (changed)
        {
            Main.Settings.Save();
        }
    }

}