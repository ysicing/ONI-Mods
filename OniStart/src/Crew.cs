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
            // 预览卡片通过 NameStringKey 找回角色外观，改名只能改显示名。
            if (!string.IsNullOrWhiteSpace(m.Name)) stats.Name = m.Name;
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

        internal static void SetInterestLevel(MinionStartingStats stats, Settings settings, Member template)
        {
            if (!settings.RandomInterestLevels && settings.InterestLevel == 0) return;
            if (stats.personality.model == BionicMinionConfig.MODEL) return;
            // 共用属性只抽一次，卡片和入职都读取同一份 StartingLevels。
            var attributes = stats.skillAptitudes.Where(a => a.Value > 0)
                .SelectMany(a => a.Key.relevantAttributes).Select(a => a.Id).Distinct();
            foreach (string id in attributes)
            {
                if (!stats.StartingLevels.ContainsKey(id) || template?.Levels.ContainsKey(id) == true) continue;
                stats.StartingLevels[id] = settings.RandomInterestLevels
                    ? UnityEngine.Random.Range(settings.InterestMin, settings.InterestMax + 1)
                    : settings.InterestLevel;
            }
        }
    }

    [HarmonyPatch(typeof(CharacterSelectionController), "InitializeContainers")]
    internal static class Cards
    {
        private static readonly System.Reflection.FieldInfo list = AccessTools.Field(typeof(CharacterSelectionController), "containers");
        private static readonly System.Reflection.FieldInfo people = AccessTools.Field(typeof(CharacterSelectionController), "numberOfDuplicantOptions");
        private static readonly System.Reflection.FieldInfo packages = AccessTools.Field(typeof(CharacterSelectionController), "numberOfCarePackageOptions");
        private static readonly System.Reflection.FieldInfo selectable = AccessTools.Field(typeof(CharacterSelectionController), "selectableCount");
        private static readonly System.Reflection.FieldInfo prefab = AccessTools.Field(typeof(CharacterSelectionController), "containerPrefab");
        internal static MinionSelectScreen Starters;
        private static List<Member> rebuilding;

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
                SetStarterCount(screen, (rebuilding ?? settings.Crew).Count);
            }
            else if (screen is ImmigrantScreen)
            {
                if (pod.Custom)
                {
                    people.SetValue(screen, pod.Candidates.Count);
                    packages.SetValue(screen, pod.Packages);
                }
                if (pod.AtCapacity(Components.LiveMinionIdentities.Count))
                {
                    packages.SetValue(screen, (int)people.GetValue(screen) + (int)packages.GetValue(screen));
                    people.SetValue(screen, 0);
                }
            }
        }

        private static void SetStarterCount(CharacterSelectionController screen, int count)
        {
            people.SetValue(screen, count);
            selectable.SetValue(screen, count);
        }

        // 选人页只增删当前卡槽，不重建其他卡片，也不写入默认队伍。
        internal static void AddStarter(MinionSelectScreen screen)
        {
            var cards = Get(screen);
            if (cards.Count >= 12) return;
            var source = (CharacterContainer)prefab.GetValue(screen);
            var parent = cards[0].GetGameObject().transform.parent.gameObject;
            var card = Util.KInstantiateUI<CharacterContainer>(source.gameObject, parent, false);
            CardPatch.StarterTemplates.Add(card, new Member());
            card.SetController(screen);
            card.SetReshufflingState(true);
            card.DisableSelectButton();
            cards.Add(card);
            SetStarterCount(screen, cards.Count);
        }

        internal static void RemoveStarter(MinionSelectScreen screen, CharacterContainer card)
        {
            var cards = Get(screen);
            if (cards.Count <= 1 || !cards.Remove(card)) return;
            // 原版 OnCleanUp 只解除重抽和人数上限回调，整队重建时才会清空替换事件。
            if (screen.OnReplacedEvent != null)
                foreach (System.Action<ITelepadDeliverable> callback in screen.OnReplacedEvent.GetInvocationList())
                    if (ReferenceEquals(callback.Target, card)) screen.OnReplacedEvent -= callback;
            UnityEngine.Object.Destroy(card.gameObject);
            SetStarterCount(screen, cards.Count);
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

        internal static void RefreshStarters(MinionSelectScreen screen, List<Member> team)
        {
            var cards = Get(screen);
            foreach (var item in cards) UnityEngine.Object.Destroy(item.GetGameObject());
            cards.Clear();
            rebuilding = team;
            try
            {
                AccessTools.Method(typeof(CharacterSelectionController), "InitializeContainers").Invoke(screen, null);
                // 原版会换掉 containers 列表，在延迟生成之前给每张新卡绑定本次模板。
                cards = Get(screen);
                for (int i = 0; i < cards.Count; i++)
                {
                    var card = (CharacterContainer)cards[i];
                    CardPatch.StarterTemplates.Add(card, team[i]);
                    card.DisableSelectButton();
                }
            }
            finally { rebuilding = null; }
            AccessTools.Method(typeof(CharacterSelectionController), "EnableProceedButton").Invoke(screen, null);
        }
    }

    [HarmonyPatch(typeof(MinionSelectScreen), "SetDefaultMinionsRoutine")]
    internal static class StarterPatch
    {
        private static bool Prefix(MinionSelectScreen __instance, ref IEnumerator __result)
        {
            Cards.Starters = __instance;
            // 原版剧情预设固定访问前三张卡。小队只执行卡片本身的生成流程。
            if (Cards.Get(__instance).Count >= 3) return true;
            __result = Array.Empty<object>().GetEnumerator();
            return false;
        }
    }

    [HarmonyPatch(typeof(CharacterContainer), "GenerateCharacter")]
    internal static class SwimmingPatch
    {
        private static readonly System.Action<CharacterContainer> ensure =
            AccessTools.MethodDelegate<System.Action<CharacterContainer>>(
                AccessTools.Method(typeof(MinionSelectScreen), "EnsureSwimmingSkill"));

        private static void Postfix(CharacterContainer __instance, bool is_starter)
        {
            // 初次生成、调整人数和重抽都会生成新卡。原版检查会跳过仿生人和已有技能的队员。
            if (is_starter && ClusterManager.Instance?.GetStartWorld()?.worldTags?.Contains(new Tag("Aquatic")) == true)
                ensure(__instance);
        }
    }

    [HarmonyPatch(typeof(CharacterContainer), "SetAnimator")]
    internal static class CardPatch
    {
        // 移走中间的卡片后，保留其余队员原本的重抽配置。
        internal static readonly ConditionalWeakTable<CharacterContainer, Member> StarterTemplates = new ConditionalWeakTable<CharacterContainer, Member>();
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
            int index = Cards.Get(___controller).IndexOf(__instance);
            Member template = null;
            if (starter && index >= 0)
                template = StarterTemplates.GetValue(__instance, card => settings.Crew.ElementAtOrDefault(index) ?? new Member());
            else if (!starter && settings.Pod.Custom && index >= 0 && index < settings.Pod.Candidates.Count)
                template = settings.Pod.Candidates[index];
            if (template != null) ___stats = Crew.Apply(___stats, template);
            Crew.SetInterestLevel(___stats, settings, template);
            applied.Add(___stats, new CardState { FromPrinter = !starter });
        }
    }
}
