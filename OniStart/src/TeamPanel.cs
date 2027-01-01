using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Stats = TUNING.DUPLICANTSTATS;

namespace OniStart
{
    internal sealed partial class Panel
    {
        private void DrawTeam(bool printer)
        {
            var team = printer ? draft.Pod.Candidates : draft.Crew;
            GUILayout.BeginVertical(GUILayout.Width(231));
            GUILayout.BeginHorizontal();
            GUILayout.Label((printer ? "候选人" : "开局人数") + "  " + team.Count);
            if (Click("−", 42) && team.Count > (printer ? 0 : 1)) team.RemoveAt(team.Count - 1);
            if (Click("+", 42) && team.Count < (printer ? 8 : 12)) team.Add(new Member());
            GUILayout.EndHorizontal();
            member = Mathf.Clamp(member, 0, Math.Max(0, team.Count - 1));
            side = GUILayout.BeginScrollView(side, GUILayout.Height(printer ? 348 : 397));
            for (int i = 0; i < team.Count; i++)
            {
                var m = team[i];
                var title = string.IsNullOrWhiteSpace(m.Name) ? "随机复制人" : m.Name;
                if (Click((i + 1) + "    " + title, 198, i == member))
                {
                    member = i;
                    query = "";
                    scroll = Vector2.zero;
                }
            }
            GUILayout.EndScrollView();
            if (team.Count > 0 && Click("重置此人")) team[member] = new Member();
            if (team.Count > 1 && Click("应用到全队（保留姓名外观）"))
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
                int next = Tabs(section, "外观", "兴趣", "正面特质", "负面特质", "属性");
                if (next != section) { section = next; query = ""; scroll = Vector2.zero; }
                GUILayout.EndHorizontal();
                if (section != 4) Search();
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height((section == 4 ? 443 : 402) - (printer ? 48 : 0)));
                if (section == 0) DrawAppearance(person, printer);
                if (section == 1)
                {
                    if (Click(person.SetInterests ? "指定兴趣  ·  " + person.Interests.Count + " 项" : "原版随机兴趣", 230, person.SetInterests))
                        person.SetInterests = !person.SetInterests;
                    if (person.SetInterests)
                        Choices(Crew.Interests().Select(x => x.Id), id => Db.Get().SkillGroups.Get(id).Name, person.Interests, 12);
                }
                if (section == 2 || section == 3)
                {
                    bool good = section == 2;
                    var values = good ? person.Good : person.Bad;
                    bool enabled = good ? person.SetGood : person.SetBad;
                    if (Click(enabled ? "指定特质  ·  " + values.Count + " 项" : "原版随机特质", 230, enabled)) enabled = !enabled;
                    if (good) person.SetGood = enabled; else person.SetBad = enabled;
                    if (enabled)
                        Choices(Crew.Options(good ? Stats.GOODTRAITS : Stats.BADTRAITS).Select(t => t.id).Distinct(),
                            id => Db.Get().traits.Get(id).GetName(), values, 8);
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
            int next = Tabs(worldPage, "打印规则", "候选人", "补给包");
            if (next != worldPage) { worldPage = next; section = member = 0; ResetScroll(); }
            GUILayout.EndHorizontal();
            if (worldPage == 0)
            {
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(497));
                GUILayout.BeginHorizontal();
                if (Click("全部拒绝", 187, !pod.Refresh)) pod.Refresh = false;
                if (Click("无限刷新名单", 187, pod.Refresh)) pod.Refresh = true;
                GUILayout.EndHorizontal();
                GUILayout.Space(10);
                pod.Cycles = Step("打印间隔", pod.Cycles, 0, 100, 1, " 周期", "原版");
                pod.Cap = Step("打印人口上限", pod.Cap, 0, 500, 1, " 人", "不限");
                pod.Points = Step("新打印技能点", pod.Points, 0, 50, 1, " 点", "原版");
                GUILayout.BeginHorizontal();
                GUILayout.Label("技能经验倍率", GUILayout.Width(175));
                if (Click("−", 42)) pod.Experience = Mathf.Max(0, pod.Experience - 0.25f);
                GUILayout.Label(pod.Experience.ToString("0.##") + " 倍", GUILayout.Width(120));
                if (Click("+", 42)) pod.Experience = Mathf.Min(20, pod.Experience + 0.25f);
                GUILayout.EndHorizontal();
                GUILayout.Space(12);
                GUILayout.BeginHorizontal();
                if (Click("原版随机组合", 187, !pod.Custom)) pod.Custom = false;
                if (Click("自定义候选组合", 187, pod.Custom)) pod.Custom = true;
                GUILayout.EndHorizontal();
                if (pod.Custom)
                {
                    int count = Step("候选人数", pod.Candidates.Count, 0, 8);
                    if (count < pod.Candidates.Count) pod.Candidates.RemoveAt(count);
                    if (count > pod.Candidates.Count) pod.Candidates.Add(new Member());
                    pod.Packages = Step("补给包数", pod.Packages, 0, 8);
                }
                GUILayout.Label("达到人口上限后，候选人位置改为补给包。", small);
                GUILayout.EndScrollView();
            }
            if (worldPage == 1)
            {
                if (!pod.Custom)
                {
                    if (Click("启用自定义候选组合", 265)) pod.Custom = true;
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
                    message = "点击保存并应用后写入预设";
                }
            }
            if (Visible(Cards.Starters) && Click("读取选人界面全队", 190))
            {
                var cards = Cards.Get(Cards.Starters).OfType<CharacterContainer>().ToList();
                if (cards.Count > 0 && cards.All(c => c.Stats != null)) draft.Crew = cards.Select(c => Crew.Capture(c.Stats)).ToList();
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
                if (Click("载入队伍", 136)) { draft.Crew = Settings.Copy(pair.Value); message = "已载入 " + pair.Key; }
                if (Click("移除", 104)) draft.Presets.Remove(pair.Key);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }
}
