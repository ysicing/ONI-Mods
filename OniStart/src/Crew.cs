using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Database;
using HarmonyLib;
using UnityEngine;
using Stats = TUNING.DUPLICANTSTATS;
using static OniStart.I18n;

namespace OniStart
{
    internal static class Crew
    {
        internal static IEnumerable<SkillGroup> Interests()
        {
            return Db.Get().SkillGroups.resources.Where(g => g.allowAsAptitude && g.relevantAttributes.Count > 0);
        }

        internal static IEnumerable<Stats.TraitVal> Options(List<Stats.TraitVal> options)
        {
            return options.Where(t => !t.doNotGenerateTrait &&
                DlcManager.IsCorrectDlcSubscribed(t.requiredDlcIds, t.forbiddenDlcIds) &&
                Db.Get().traits.TryGet(t.id) != null);
        }

        internal static Member Capture(MinionStartingStats stats)
        {
            return new Member
            {
                Name = stats.Name, Appearance = stats.personality.Id,
                SetInterests = true, SetGood = true, SetBad = true,
                Interests = stats.skillAptitudes.Where(a => a.Value > 0).Select(a => a.Key.Id).ToList(),
                Good = stats.Traits.Select(t => t.Id).Intersect(Options(Stats.GOODTRAITS).Select(t => t.id)).ToList(),
                Bad = stats.Traits.Select(t => t.Id).Intersect(Options(Stats.BADTRAITS).Select(t => t.id)).ToList(),
                Levels = new Dictionary<string, int>(stats.StartingLevels)
            };
        }

        private static bool Conflicts(Stats.TraitVal option, IEnumerable<string> traits, IEnumerable<SkillGroup> groups)
        {
            return (option.mutuallyExclusiveTraits != null && traits.Any(option.mutuallyExclusiveTraits.Contains)) ||
                (option.mutuallyExclusiveAptitudes != null && groups.Any(g => option.mutuallyExclusiveAptitudes.Contains(g.IdHash)));
        }

        internal static void Check(Member m)
        {
            var chosen = new List<string>();
            if (m.SetGood) chosen.AddRange(m.Good);
            if (m.SetBad) chosen.AddRange(m.Bad);
            var groups = Interests().Where(g => m.SetInterests && m.Interests.Contains(g.Id)).ToList();
            if (m.SetInterests) Settings.Check(groups.Count == m.Interests.Count, T("InvalidInterest"));
            if (m.SetGood) Settings.Check(!m.Good.Except(Options(Stats.GOODTRAITS).Select(t => t.id)).Any(), T("InvalidGood"));
            if (m.SetBad) Settings.Check(!m.Bad.Except(Options(Stats.BADTRAITS).Select(t => t.id)).Any(), T("InvalidBad"));
            foreach (var option in Stats.GOODTRAITS.Concat(Stats.BADTRAITS).Where(t => chosen.Contains(t.id)))
                Settings.Check(!Conflicts(option, chosen.Where(id => id != option.id), groups),
                    T("MemberConflict", Db.Get().traits.Get(option.id).GetName()));
        }

        internal static MinionStartingStats Apply(MinionStartingStats stats, Member m)
        {
            if (!string.IsNullOrEmpty(m.Appearance) && stats.personality.Id != m.Appearance)
            {
                var p = Db.Get().Personalities.GetAll(true, false).FirstOrDefault(x => x.Id == m.Appearance);
                if (p != null) stats = new MinionStartingStats(p, null, null, false);
            }
            if (!string.IsNullOrWhiteSpace(m.Name))
            {
                stats.Name = m.Name;
                stats.NameStringKey = "";
            }
            if (m.SetInterests)
            {
                var groups = Interests().Where(g => m.Interests.Contains(g.Id)).ToList();
                stats.skillAptitudes.Clear();
                foreach (var a in Stats.ALL_ATTRIBUTES) stats.StartingLevels[a] = 0;
                foreach (var g in groups)
                {
                    stats.skillAptitudes[g] = Stats.APTITUDE_BONUS;
                    int bonus = Stats.APTITUDE_ATTRIBUTE_BONUSES[Math.Min(groups.Count, Stats.APTITUDE_ATTRIBUTE_BONUSES.Length) - 1];
                    foreach (var attribute in g.relevantAttributes)
                        if (stats.StartingLevels.ContainsKey(attribute.Id)) stats.StartingLevels[attribute.Id] += bonus;
                }
            }
            if ((m.SetGood || m.SetBad || m.SetInterests) && stats.personality.model != BionicMinionConfig.MODEL)
            {
                // 只替换可生成的优缺点，保留基础类型、先天和剧情特质。
                var good = Options(Stats.GOODTRAITS).ToList();
                var bad = Options(Stats.BADTRAITS).ToList();
                var options = good.Concat(bad).ToList();
                var forced = options.Where(t => (m.SetGood && m.Good.Contains(t.id)) || (m.SetBad && m.Bad.Contains(t.id))).ToList();
                var ids = forced.Select(t => t.id).ToList();
                stats.Traits.RemoveAll(t =>
                    (m.SetGood && good.Any(x => x.id == t.Id)) || (m.SetBad && bad.Any(x => x.id == t.Id)) ||
                    options.Any(x => x.id == t.Id && Conflicts(x, ids, stats.skillAptitudes.Keys)) ||
                    (options.Any(x => x.id == t.Id) && forced.Any(x => x.mutuallyExclusiveTraits?.Contains(t.Id) == true)));
                if (!m.SetInterests)
                    foreach (var g in stats.skillAptitudes.Keys.ToArray())
                        if (forced.Any(x => x.mutuallyExclusiveAptitudes?.Contains(g.IdHash) == true)) stats.skillAptitudes.Remove(g);
                foreach (var t in forced)
                    if (!stats.Traits.Any(x => x.Id == t.id)) stats.Traits.Add(Db.Get().traits.Get(t.id));
            }
            foreach (var level in m.Levels)
                if (stats.StartingLevels.ContainsKey(level.Key)) stats.StartingLevels[level.Key] = level.Value;
            return stats;
        }
    }

    [HarmonyPatch(typeof(CharacterSelectionController), "InitializeContainers")]
    internal static class Cards
    {
        private static readonly System.Reflection.FieldInfo list = AccessTools.Field(typeof(CharacterSelectionController), "containers");
        private static readonly System.Reflection.FieldInfo people = AccessTools.Field(typeof(CharacterSelectionController), "numberOfDuplicantOptions");
        private static readonly System.Reflection.FieldInfo packages = AccessTools.Field(typeof(CharacterSelectionController), "numberOfCarePackageOptions");
        internal static MinionSelectScreen Starters;

        internal static List<ITelepadDeliverableContainer> Get(CharacterSelectionController screen)
        {
            return (List<ITelepadDeliverableContainer>)list.GetValue(screen);
        }

        internal static void Counts(CharacterSelectionController screen)
        {
            var settings = Settings.Active;
            var pod = settings.Pod;
            if (screen.IsStarterMinion)
            {
                people.SetValue(screen, settings.Crew.Count);
                AccessTools.Field(typeof(CharacterSelectionController), "selectableCount").SetValue(screen, settings.Crew.Count);
            }
            else if (screen is ImmigrantScreen)
            {
                if (pod.Custom)
                {
                    people.SetValue(screen, pod.Candidates.Count);
                    packages.SetValue(screen, pod.Packages);
                }
                if (pod.Cap > 0 && Components.LiveMinionIdentities.Count >= pod.Cap)
                {
                    packages.SetValue(screen, (int)people.GetValue(screen) + (int)packages.GetValue(screen));
                    people.SetValue(screen, 0);
                }
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            // 原版在两个分支分别写入人数，在汇合后的建卡循环前覆盖。
            var code = instructions.ToList();
            int index = code.FindLastIndex(i => i.StoresField(people)) + 1;
            if (index == 0 || code[index].opcode != OpCodes.Ldc_I4_0)
                throw new InvalidOperationException("OniStart could not locate the character card creation loop");
            code.InsertRange(index, new[] {
                new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[index]),
                CodeInstruction.Call(typeof(Cards), nameof(Counts))
            });
            return code;
        }

        internal static void RefreshStarters(MinionSelectScreen screen)
        {
            var cards = Get(screen);
            foreach (var item in cards) UnityEngine.Object.Destroy(item.GetGameObject());
            cards.Clear();
            AccessTools.Method(typeof(CharacterSelectionController), "InitializeContainers").Invoke(screen, null);
            foreach (var card in cards.OfType<CharacterContainer>()) card.DisableSelectButton();
            AccessTools.Method(typeof(CharacterSelectionController), "EnableProceedButton").Invoke(screen, null);
        }
    }

    [HarmonyPatch(typeof(MinionSelectScreen), "SetDefaultMinionsRoutine")]
    internal static class StarterPatch
    {
        private static bool Prefix(MinionSelectScreen __instance, ref IEnumerator __result)
        {
            Cards.Starters = __instance;
            // 某些剧情预设固定访问前三张卡。少于三人时保留游戏的水下生存技能。
            if (Cards.Get(__instance).Count >= 3) return true;
            __result = SmallTeam(__instance);
            return false;
        }

        private static IEnumerator SmallTeam(MinionSelectScreen screen)
        {
            yield return new WaitForEndOfFrame();
            yield return null;
            var layout = CustomGameSettings.Instance.GetCurrentClusterLayout();
            if ((bool)AccessTools.Method(typeof(MinionSelectScreen), "IsAquaticStartWorld").Invoke(null, new object[] { layout }))
                foreach (var card in Cards.Get(screen).OfType<CharacterContainer>())
                    AccessTools.Method(typeof(MinionSelectScreen), "EnsureSwimmingSkill").Invoke(null, new object[] { card });
        }
    }

    [HarmonyPatch(typeof(CharacterContainer), "SetAnimator")]
    internal static class CardPatch
    {
        // 卡片开关会重复设置动画。同一份数据仅在首次生成时应用，避免覆盖手动改名。
        private static readonly ConditionalWeakTable<MinionStartingStats, CardState> applied = new ConditionalWeakTable<MinionStartingStats, CardState>();
        internal sealed class CardState { internal bool FromPrinter; }

        internal static bool Printed(MinionStartingStats stats)
        {
            CardState state;
            return applied.TryGetValue(stats, out state) && state.FromPrinter;
        }

        private static void Prefix(CharacterContainer __instance, CharacterSelectionController ___controller, ref MinionStartingStats ___stats)
        {
            CardState prior;
            if (___controller == null || ___stats == null || applied.TryGetValue(___stats, out prior)) return;
            var settings = Settings.Active;
            bool starter = ___controller.IsStarterMinion;
            if (!starter && !(___controller is ImmigrantScreen)) return;
            var members = starter ? settings.Crew : settings.Pod.Candidates;
            int index = Cards.Get(___controller).IndexOf(__instance);
            if ((starter || settings.Pod.Custom) && index >= 0 && index < members.Count)
                ___stats = Crew.Apply(___stats, members[index]);
            applied.Add(___stats, new CardState { FromPrinter = !starter });
        }
    }
}
