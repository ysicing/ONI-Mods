using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Stats = TUNING.DUPLICANTSTATS;
using static OniStart.I18n;

namespace OniStart
{
    internal sealed partial class Panel
    {
        // 在保存前把人数调回去，仍然保留刚刚编辑过的队员。
        private readonly Stack<Member> removedCrew = new Stack<Member>();
        private readonly Stack<Member> removedCandidates = new Stack<Member>();

        private void ResizeCrew(int count, bool printer = false)
        {
            var team = printer ? draft.Pod.Candidates : draft.Crew;
            var removed = printer ? removedCandidates : removedCrew;
            int minimum = printer && draft.Pod.Packages > 0 ? 0 : 1;
            if (count < team.Count && team.Count > minimum)
            {
                removed.Push(team.Last());
                team.RemoveAt(team.Count - 1);
            }
            else if (count > team.Count && team.Count < (printer ? 8 : 12))
                team.Add(removed.Count == 0 ? new Member() : removed.Pop());
        }

        private void DrawTeam(bool printer)
        {
            var team = printer ? draft.Pod.Candidates : draft.Crew;
            GUILayout.BeginVertical(GUILayout.Width(231));
            GUILayout.BeginHorizontal();
            GUILayout.Label((printer ? T("Candidates") : T("CrewSize")) + "  " + team.Count);
            if (Click("−", 42)) ResizeCrew(team.Count - 1, printer);
            if (Click("+", 42)) ResizeCrew(team.Count + 1, printer);
            GUILayout.EndHorizontal();
            member = Mathf.Clamp(member, 0, Math.Max(0, team.Count - 1));
            side = GUILayout.BeginScrollView(side, GUILayout.Height(printer ? 348 : 397));
            for (int i = 0; i < team.Count; i++)
            {
                var m = team[i];
                var title = string.IsNullOrWhiteSpace(m.Name) ? (printer ? T("Candidate", i + 1) : T("CrewMember", i + 1)) : m.Name;
                if (Click(title, 198, i == member))
                {
                    member = i;
                    query = "";
                    scroll = Vector2.zero;
                }
            }
            GUILayout.EndScrollView();
            if (team.Count > 0 && Click(T("ResetMember"))) team[member] = new Member();
            if (team.Count > 1 && Click(T("CopyAbilities")))
            {
                for (int i = 0; i < team.Count; i++)
                {
                    var copy = Settings.Copy(team[member]);
                    copy.Name = team[i].Name;
                    copy.Appearance = team[i].Appearance;
                    team[i] = copy;
                }
            }
            GUILayout.EndVertical();
            GUILayout.Space(12);
            GUILayout.BeginVertical(GUILayout.Width(725));
            if (team.Count > 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(T("Name"), GUILayout.Width(60));
                var person = team[member];
                person.Name = GUILayout.TextField(person.Name ?? "", 32, GUILayout.Width(211));
                if (!printer && source is MinionSelectScreen)
                {
                    var card = Cards.Get(controller).OfType<CharacterContainer>().ElementAtOrDefault(member);
                    if (card != null && card.Stats != null && Click(T("ReadCard"), 149))
                        team[member] = person = Crew.Capture(card.Stats);
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                int next = Tabs(section, T("Appearance"), T("Interests"), T("Good"), T("Bad"), T("Attributes"));
                if (next != section) { section = next; query = ""; scroll = Vector2.zero; }
                GUILayout.EndHorizontal();
                if (section != 4) Search();
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height((section == 4 ? 443 : 402) - (printer ? 48 : 0)));
                if (section == 0) DrawAppearance(person, printer);
                if (section == 1)
                {
                    MemberOptions(T("NoInterests"), ref person.SetInterests, person.Interests, Crew.Interests().Select(x => x.Id),
                        id => Db.Get().SkillGroups.Get(id).Name, 12);
                }
                if (section == 2 || section == 3)
                {
                    bool good = section == 2;
                    var items = Crew.Options(good ? Stats.GOODTRAITS : Stats.BADTRAITS).Select(t => t.id).Distinct();
                    if (good) MemberOptions(T("NoGood"), ref person.SetGood, person.Good, items, TraitName, 8);
                    else MemberOptions(T("NoBad"), ref person.SetBad, person.Bad, items, TraitName, 8);
                }
                if (section == 4)
                {
                    foreach (string id in Stats.ALL_ATTRIBUTES)
                    {
                        int value;
                        bool specified = person.Levels.TryGetValue(id, out value);
                        GUILayout.BeginHorizontal();
                        string label = Db.Get().Attributes.TryGet(id)?.Name ?? id;
                        GUILayout.Label(Clean(label), GUILayout.Width(190));
                        if (Click(specified ? T("Manual") : T("Auto"), 88, specified))
                        {
                            if (specified) person.Levels.Remove(id);
                            else person.Levels[id] = 0;
                        }
                        int? edited = AttributeButtons(value, specified ? value.ToString() : "—", 60);
                        if (edited.HasValue) person.Levels[id] = edited.Value;
                        GUILayout.EndHorizontal();
                    }
                }
                GUILayout.EndScrollView();
            }
            else GUILayout.Label(T("PackagesOnly"), small);
            GUILayout.EndVertical();
        }

        private static string TraitName(string id) { return Db.Get().traits.Get(id).GetName(); }

        private void MemberOptions(string emptyLabel, ref bool specified, List<string> values, IEnumerable<string> items,
            Func<string, string> name, int max)
        {
            GUILayout.BeginHorizontal();
            if (Click(T("Randomize"), 145, !specified)) specified = false;
            if (Click(emptyLabel, 173, specified && values.Count == 0))
            {
                specified = true;
                values.Clear();
            }
            GUILayout.Label(specified ? T("Selected", values.Count) : T("MultiSelect"), small);
            GUILayout.EndHorizontal();
            // 旧配置关闭手选后可能仍存有上一次的值。第一次点选从空列表开始。
            var chosen = specified ? values : new List<string>();
            Choices(items, name, chosen, max);
            if (!specified && chosen.Count != 0)
            {
                values.Clear();
                values.AddRange(chosen);
                specified = true;
            }
        }

        private void DrawAppearance(Member person, bool printer)
        {
            if (Click(T("RandomLooks"), 210, string.IsNullOrEmpty(person.Appearance))) person.Appearance = "";
            int i = 0;
            foreach (var p in Db.Get().Personalities.GetAll(true, !printer))
            {
                if (query.Length > 0 && (p.Name + p.Id).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (i++ % 4 == 0) GUILayout.BeginHorizontal();
                if (Click(Clean(p.Name), 165, p.Id == person.Appearance)) person.Appearance = p.Id;
                if (i % 4 == 0) GUILayout.EndHorizontal();
            }
            if (i % 4 != 0) GUILayout.EndHorizontal();
        }

        private void DrawPrinter()
        {
            var pod = draft.Pod;
            GUILayout.BeginVertical(GUILayout.Width(973));
            GUILayout.BeginHorizontal();
            int next = Tabs(worldPage, T("PodRules"), T("EditCandidates"), T("Packages"));
            if (next != worldPage) { worldPage = next; section = 1; member = 0; ResetScroll(); }
            GUILayout.EndHorizontal();
            if (worldPage == 0)
            {
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(497));
                GUILayout.BeginHorizontal();
                GUILayout.Label(T("Rerolls"), GUILayout.Width(175));
                if (Click(pod.Refresh ? "✓  " + T("On") : T("Off"), 133, pod.Refresh)) pod.Refresh = !pod.Refresh;
                GUILayout.Label(T(pod.Refresh ? "RerollHint" : "RejectHint"), small);
                GUILayout.EndHorizontal();
                GUILayout.Space(15);
                GUILayout.Label(T("Frequency"), headline);
                GUILayout.Space(10);
                GUILayout.BeginHorizontal();
                pod.Cycles = Step(T("Interval"), pod.Cycles, 0, 100, 1, IntervalText(pod.Cycles));
                GUI.enabled = pod.Cycles > 0;
                if (Click(T("Reset"), 151)) pod.Cycles = 0;
                GUI.enabled = true;
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.Label(T("IntervalHint"), small);
                GUILayout.Space(20);
                GUILayout.Label(T("PodOffers"), headline);
                GUILayout.Space(12);
                GUILayout.BeginHorizontal();
                if (Click(T("GameChooses"), 187, !pod.Custom)) pod.Custom = false;
                if (Click(T("ChooseCounts"), 187, pod.Custom)) pod.Custom = true;
                GUILayout.EndHorizontal();
                if (pod.Custom)
                {
                    int count = Step(T("Candidates"), pod.Candidates.Count, pod.Packages == 0 ? 1 : 0, 8, 1, T("People", pod.Candidates.Count));
                    ResizeCrew(count, true);
                    pod.Packages = Step(T("Packages"), pod.Packages, pod.Candidates.Count == 0 ? 1 : 0, 8, 1, T("Count", pod.Packages));
                }
                GUILayout.Space(16);
                pod.Cap = Step(T("PopulationCap"), pod.Cap, 0, 500, 1, pod.Cap == 0 ? T("Unlimited") : T("People", pod.Cap));
                GUILayout.Label(T("CapHint"), small);
                GUILayout.EndScrollView();
            }
            if (worldPage == 1)
            {
                if (!pod.Custom)
                {
                    GUILayout.Label(T("RandomCandidates"), small);
                    if (Click(T("CustomCandidates"), 265)) pod.Custom = true;
                }
                else
                {
                    GUILayout.BeginHorizontal();
                    DrawTeam(true);
                    GUILayout.EndHorizontal();
                }
            }
            if (worldPage == 2)
            {
                pod.Quantity = Step(T("Quantity"), pod.Quantity, 1, 100, 1, T("Multiplier", pod.Quantity));
                GUILayout.BeginHorizontal();
                GUILayout.Label(T("PriorityItems", pod.Items.Count), small);
                if (Click(T("ClearAll"), 131)) pod.Items.Clear();
                GUILayout.EndHorizontal();
                Search();
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(354));
                Choices(Packages.Catalog(), id => new Tag(id).ProperNameStripLink(), pod.Items);
                GUILayout.EndScrollView();
            }
            GUILayout.EndVertical();
        }

        private int? AttributeButtons(int value, string text, int width, int min = 0, int max = Settings.MaxAttributeLevel)
        {
            int? edited = null;
            if (Click("−5", 60)) edited = Math.Max(min, value - 5);
            if (Click("−", 47)) edited = Math.Max(min, value - 1);
            GUILayout.Label(text, GUILayout.Width(width));
            if (Click("+", 47)) edited = Math.Min(max, value + 1);
            if (Click("+5", 60)) edited = Math.Min(max, value + 5);
            return edited;
        }

        private int InterestValue(string label, int value, int min, int max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(175));
            int edited = AttributeButtons(value, "+" + value, 100, min, max) ?? value;
            GUILayout.EndHorizontal();
            return edited;
        }

        private void DrawSkills()
        {
            var pod = draft.Pod;
            GUILayout.BeginVertical();
            GUILayout.Space(24);
            GUILayout.Label(T("StartersAndCandidates"), headline);
            GUILayout.BeginHorizontal(GUILayout.Width(680));
            GUILayout.Label(T("InterestLevel"), GUILayout.Width(175));
            int mode = draft.RandomInterestLevels ? 2 : draft.InterestLevel == 0 ? 0 : 1;
            mode = Tabs(mode, T("Default"), T("FixedLevel"), T("RandomRange"));
            GUILayout.EndHorizontal();
            draft.RandomInterestLevels = mode == 2;
            if (draft.RandomInterestLevels)
            {
                draft.InterestMin = InterestValue(T("Minimum"), draft.InterestMin, 1, draft.InterestMax);
                draft.InterestMax = InterestValue(T("Maximum"), draft.InterestMax, draft.InterestMin, Settings.MaxAttributeLevel);
            }
            else if (mode == 1)
            {
                if (draft.InterestLevel == 0) draft.InterestLevel = 10;
                draft.InterestLevel = InterestValue("", draft.InterestLevel, 1, Settings.MaxAttributeLevel);
            }
            else draft.InterestLevel = 0;
            GUILayout.Space(20);
            GUILayout.Label(T("AllDupes"), headline);
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("SkillXP"), GUILayout.Width(175));
            if (Click("−", 42)) pod.Experience = Mathf.Max(0, pod.Experience - 0.25f);
            GUILayout.Label(T("Multiplier", pod.Experience.ToString("0.##")), GUILayout.Width(120));
            if (Click("+", 42)) pod.Experience = Mathf.Min(20, pod.Experience + 0.25f);
            GUILayout.EndHorizontal();
            GUILayout.Space(20);
            GUILayout.Label(T("NewDupes"), headline);
            pod.Points = Step(T("SkillPoints"), pod.Points, 0, 50, 1, pod.Points == 0 ? T("Default") : T("Points", pod.Points));
            GUILayout.EndVertical();
        }

        private void DrawPresets()
        {
            GUILayout.BeginVertical(GUILayout.Width(971));
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("PresetName"), GUILayout.Width(127));
            presetName = GUILayout.TextField(presetName, 40, GUILayout.Width(284));
            if (Click(T("SaveCrew"), 166))
            {
                string name = presetName.Trim();
                if (name == "") message = T("NeedName");
                else if (draft.Presets.ContainsKey(name)) message = T("DuplicateName");
                else
                {
                    draft.Presets.Add(name, Settings.Copy(draft.Crew));
                    presetName = "";
                    message = T("ConfirmPreset");
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(T("CurrentCrew", draft.Crew.Count) + "     " +
                string.Join("  /  ", draft.Crew.Select(m => string.IsNullOrWhiteSpace(m.Name) ? T("Random") : m.Name)), small);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(422));
            foreach (var pair in draft.Presets.ToArray())
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(pair.Key, GUILayout.Width(310));
                GUILayout.Label(T("People", pair.Value.Count), GUILayout.Width(105));
                if (Click(T("LoadCrew"), 136))
                {
                    removedCrew.Clear();
                    draft.Crew = Settings.Copy(pair.Value);
                    message = T("Loaded", pair.Key);
                }
                if (Click(T("Remove"), 104)) draft.Presets.Remove(pair.Key);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }
}
