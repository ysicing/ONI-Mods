using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Stats = TUNING.DUPLICANTSTATS;

namespace OniStart
{
    internal sealed partial class Panel
    {
        // 在保存前把人数调回去，仍然保留刚刚编辑过的队员。
        private readonly Stack<Member> removedCrew = new Stack<Member>();

        private void ResizeCrew(int count)
        {
            var team = draft.Crew;
            if (count < team.Count && team.Count > 1)
            {
                removedCrew.Push(team.Last());
                team.RemoveAt(team.Count - 1);
            }
            else if (count > team.Count && team.Count < 12)
                team.Add(removedCrew.Count == 0 ? new Member() : removedCrew.Pop());
        }

        private void DrawTeam(bool printer)
        {
            var team = printer ? draft.Pod.Candidates : draft.Crew;
            GUILayout.BeginVertical(GUILayout.Width(231));
            GUILayout.BeginHorizontal();
            GUILayout.Label((printer ? "候选人" : "开局人数") + "  " + team.Count);
            if (Click("−", 42))
            {
                if (!printer) ResizeCrew(team.Count - 1);
                else if (team.Count > 1 || (team.Count == 1 && draft.Pod.Packages > 0)) team.RemoveAt(team.Count - 1);
            }
            if (Click("+", 42))
            {
                if (!printer) ResizeCrew(team.Count + 1);
                else if (team.Count < 8) team.Add(new Member());
            }
            GUILayout.EndHorizontal();
            member = Mathf.Clamp(member, 0, Math.Max(0, team.Count - 1));
            side = GUILayout.BeginScrollView(side, GUILayout.Height(printer ? 348 : 397));
            for (int i = 0; i < team.Count; i++)
            {
                var m = team[i];
                var title = string.IsNullOrWhiteSpace(m.Name) ? (printer ? "候选人 " : "队员 ") + (i + 1) : m.Name;
                if (Click(title, 198, i == member))
                {
                    member = i;
                    query = "";
                    scroll = Vector2.zero;
                }
            }
            GUILayout.EndScrollView();
            if (team.Count > 0 && Click("重置此人")) team[member] = new Member();
            if (team.Count > 1 && Click("复制能力给其他人"))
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
                GUILayout.Label("姓名", GUILayout.Width(60));
                var person = team[member];
                person.Name = GUILayout.TextField(person.Name ?? "", 32, GUILayout.Width(211));
                if (controller != null && printer == (controller is ImmigrantScreen))
                {
                    var card = Cards.Get(controller).OfType<CharacterContainer>().ElementAtOrDefault(member);
                    if (card != null && card.Stats != null && Click("读取当前卡片", 149))
                        team[member] = person = Crew.Capture(card.Stats);
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                int next = Tabs(section, "外观", "兴趣", "优点", "缺点", "属性");
                if (next != section) { section = next; query = ""; scroll = Vector2.zero; }
                GUILayout.EndHorizontal();
                if (section != 4) Search();
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height((section == 4 ? 443 : 402) - (printer ? 48 : 0)));
                if (section == 0) DrawAppearance(person, printer);
                if (section == 1)
                {
                    MemberOptions("兴趣", ref person.SetInterests, person.Interests, Crew.Interests().Select(x => x.Id),
                        id => Db.Get().SkillGroups.Get(id).Name, 12);
                }
                if (section == 2 || section == 3)
                {
                    bool good = section == 2;
                    var items = Crew.Options(good ? Stats.GOODTRAITS : Stats.BADTRAITS).Select(t => t.id).Distinct();
                    if (good) MemberOptions("优点", ref person.SetGood, person.Good, items, TraitName, 8);
                    else MemberOptions("缺点", ref person.SetBad, person.Bad, items, TraitName, 8);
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
                        if (Click(specified ? "指定" : "自动", 88, specified))
                        {
                            if (specified) person.Levels.Remove(id);
                            else person.Levels[id] = 0;
                        }
                        if (Click("−5", 60)) person.Levels[id] = Math.Max(0, value - 5);
                        if (Click("−", 47)) person.Levels[id] = Math.Max(0, value - 1);
                        GUILayout.Label(specified ? value.ToString() : "—", GUILayout.Width(60));
                        if (Click("+", 47)) person.Levels[id] = Math.Min(100, value + 1);
                        if (Click("+5", 60)) person.Levels[id] = Math.Min(100, value + 5);
                        GUILayout.EndHorizontal();
                    }
                }
                GUILayout.EndScrollView();
            }
            else GUILayout.Label("仅提供补给包", small);
            GUILayout.EndVertical();
        }

        private static string TraitName(string id) { return Db.Get().traits.Get(id).GetName(); }

        private void MemberOptions(string label, ref bool specified, List<string> values, IEnumerable<string> items,
            Func<string, string> name, int max)
        {
            GUILayout.BeginHorizontal();
            if (Click("随机分配", 145, !specified)) specified = false;
            if (Click("无" + label, 145, specified && values.Count == 0))
            {
                specified = true;
                values.Clear();
            }
            GUILayout.Label(specified ? "已选 " + values.Count + " 项" : "点下方选项可多选", small);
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
            if (Click("随机外观", 210, string.IsNullOrEmpty(person.Appearance))) person.Appearance = "";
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
            int next = Tabs(worldPage, "打印规则", "编辑候选人", "补给包");
            if (next != worldPage) { worldPage = next; section = 1; member = 0; ResetScroll(); }
            GUILayout.EndHorizontal();
            if (worldPage == 0)
            {
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(497));
                GUILayout.Label("多久可以打印一次？", headline);
                GUILayout.Space(10);
                pod.Cycles = Step("打印间隔", pod.Cycles, 0, 100, 1, " 周期", "跟随游戏");
                GUILayout.Label("从下一次倒计时开始生效。", small);
                GUILayout.Space(20);
                GUILayout.Label("打印舱提供什么？", headline);
                GUILayout.Space(12);
                GUILayout.BeginHorizontal();
                if (Click("由游戏决定", 187, !pod.Custom)) pod.Custom = false;
                if (Click("自己选数量", 187, pod.Custom)) pod.Custom = true;
                GUILayout.EndHorizontal();
                if (pod.Custom)
                {
                    int count = Step("候选人", pod.Candidates.Count, pod.Packages == 0 ? 1 : 0, 8, 1, " 人");
                    if (count < pod.Candidates.Count) pod.Candidates.RemoveAt(count);
                    if (count > pod.Candidates.Count) pod.Candidates.Add(new Member());
                    pod.Packages = Step("补给包", pod.Packages, pod.Candidates.Count == 0 ? 1 : 0, 8, 1, " 个");
                }
                GUILayout.Space(16);
                pod.Cap = Step("人口上限", pod.Cap, 0, 500, 1, " 人", "不限");
                GUILayout.Label("达到上限后，打印舱只提供补给包。", small);
                GUILayout.EndScrollView();
            }
            if (worldPage == 1)
            {
                if (!pod.Custom)
                {
                    GUILayout.Label("目前由游戏随机生成候选人。", small);
                    if (Click("改为自己选择候选人", 265)) pod.Custom = true;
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
                pod.Quantity = Step("补给数量倍率", pod.Quantity, 1, 100, 1, " 倍");
                var items = Packages.Catalog();
                if (items == null) GUILayout.Label("进入新基地后，在打印舱打开此页选择可用补给。", small);
                else
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("优先补给  ·  " + pod.Items.Count + " 项，未解锁时沿用原版随机池。", small);
                    if (Click("全部清除", 131)) pod.Items.Clear();
                    GUILayout.EndHorizontal();
                    Search();
                    scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(354));
                    Choices(items.Select(p => p.id).Distinct(), id => new Tag(id).ProperNameStripLink(), pod.Items);
                    GUILayout.EndScrollView();
                }
            }
            GUILayout.EndVertical();
        }

        private void DrawSkills()
        {
            var pod = draft.Pod;
            GUILayout.BeginVertical();
            GUILayout.Space(24);
            GUILayout.Label("所有复制人", headline);
            GUILayout.BeginHorizontal();
            GUILayout.Label("技能经验", GUILayout.Width(175));
            if (Click("−", 42)) pod.Experience = Mathf.Max(0, pod.Experience - 0.25f);
            GUILayout.Label(pod.Experience.ToString("0.##") + " 倍", GUILayout.Width(120));
            if (Click("+", 42)) pod.Experience = Mathf.Min(20, pod.Experience + 0.25f);
            GUILayout.EndHorizontal();
            GUILayout.Space(20);
            GUILayout.Label("之后从打印舱招募的复制人", headline);
            pod.Points = Step("初始技能点", pod.Points, 0, 50, 1, " 点", "跟随游戏");
            GUILayout.EndVertical();
        }

        private void DrawPresets()
        {
            GUILayout.BeginVertical(GUILayout.Width(971));
            GUILayout.BeginHorizontal();
            GUILayout.Label("预设名称", GUILayout.Width(110));
            presetName = GUILayout.TextField(presetName, 40, GUILayout.Width(284));
            if (Click("保存当前队伍", 166))
            {
                string name = presetName.Trim();
                if (name == "") message = "请填写预设名称";
                else if (draft.Presets.ContainsKey(name)) message = "已有同名预设，请使用新名称";
                else
                {
                    draft.Presets.Add(name, Settings.Copy(draft.Crew));
                    presetName = "";
                    message = "点击「保存设置」后写入预设";
                }
            }
            if (Visible(Cards.Starters) && Click("读取选人界面全队", 190))
            {
                var cards = Cards.Get(Cards.Starters).OfType<CharacterContainer>().ToList();
                if (cards.Count > 0 && cards.All(c => c.Stats != null))
                {
                    removedCrew.Clear();
                    draft.Crew = cards.Select(c => Crew.Capture(c.Stats)).ToList();
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("当前队伍   " + draft.Crew.Count + " 人     " +
                string.Join("  /  ", draft.Crew.Select(m => string.IsNullOrWhiteSpace(m.Name) ? "随机" : m.Name)), small);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(422));
            foreach (var pair in draft.Presets.ToArray())
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(pair.Key, GUILayout.Width(310));
                GUILayout.Label(pair.Value.Count + " 人", GUILayout.Width(105));
                if (Click("载入队伍", 136))
                {
                    removedCrew.Clear();
                    draft.Crew = Settings.Copy(pair.Value);
                    message = "已载入 " + pair.Key;
                }
                if (Click("移除", 104)) draft.Presets.Remove(pair.Key);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }
}
