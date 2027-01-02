using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Stats = TUNING.DUPLICANTSTATS;
using static OniStart.I18n;

namespace OniStart
{
    internal sealed partial class Panel
    {
        private CharacterContainer editingCard;
        private MinionStartingStats editingStats;
        private Member memberDraft;
        private Vector2 crewViewport;
        private string[] goodChoices, badChoices;
        private bool bionic, keepSwimming;
        private float removeUntil;
        private const string Swimming = "GrantSkill_Swimming";

        private static readonly System.Reflection.FieldInfo shuffleButton =
            AccessTools.Field(typeof(CharacterContainer), "reshuffleButton");
        private static readonly System.Reflection.FieldInfo outfitIndex =
            AccessTools.Field(typeof(CharacterContainer), "outfitSelectorIndex");
        private static readonly System.Action<CharacterContainer> refreshOutfit =
            AccessTools.MethodDelegate<System.Action<CharacterContainer>>(AccessTools.Method(typeof(CharacterContainer), "RefreshOutfitSelector"));

        private void ArrangeStarters()
        {
            var screen = (MinionSelectScreen)controller;
            int count = currentCards.Count;
            if (count == 0) return;
            var first = (CharacterContainer)currentCards[0];
            var grid = first.GetComponentInParent<GridLayoutGroup>();
            if (grid == null) return;
            crewContent = grid.transform.parent as RectTransform;
            var title = screen.GetComponentsInChildren<LocText>(true)
                .FirstOrDefault(label => label.key == "STRINGS.UI.IMMIGRANTSCREEN.SELECTYOURCREW");
            if (title != null)
            {
                title.SetText(T("CrewSize") + "  " + T("People", count));
                if (title.transform.Find("OniStart.Presets") == null)
                {
                    CrewButton(first, title, "OniStart.Presets", T("Presets"), ManagerPage.Presets, 1);
                    if (Settings.Active.Advanced)
                        CrewButton(first, title, "OniStart.Team", T("EditCrew"), ManagerPage.Team, -1);
                }
            }

            // 空卡槽只占布局，不进入原版的选人、重抽和启程名单。
            int slots = Math.Min(count + 1, 12);
            bool twoRows = slots > 6;
            grid.constraintCount = twoRows ? (slots + 1) / 2 : Math.Max(3, slots);
            grid.childAlignment = TextAnchor.UpperCenter;
            grid.spacing = new Vector2(16, 60);
            crewViewport = ((RectTransform)screen.transform).rect.size;
            float cardHeight = 600;
            if (twoRows)
            {
                // 窄屏留给卡片的纵向空间更多。扣除标题、行距和底部命名栏后平分两行。
                float gridWidth = grid.constraintCount * 300 + (grid.constraintCount - 1) * grid.spacing.x;
                float available = (crewViewport.y - 64) * gridWidth / Mathf.Max(1, crewViewport.x - 32);
                cardHeight = Mathf.Clamp((available - grid.padding.top - grid.spacing.y - 111) / 2, 420, 600);
            }
            grid.cellSize = new Vector2(300, cardHeight);
            foreach (CharacterContainer card in currentCards)
            {
                // 保留头像和操作栏，缩短原版可滚动的详情区，给下一行的重选按钮留出空间。
                var details = card.transform.Find("Details/Scroll")?.GetComponent<KScrollRect>();
                if (details != null)
                {
                    var layout = details.GetComponent<LayoutElement>();
                    if (!Mathf.Approximately(layout.minHeight, cardHeight - 214))
                    {
                        layout.minHeight = cardHeight - 214;
                        details.content.anchorMin = details.content.anchorMax = new Vector2(.5f, 1);
                        details.content.anchoredPosition = Vector2.zero;
                    }
                }
                if (card.transform.Find("OniStart.Traits") != null) continue;
                var edit = StarterButton(card, card.gameObject, "OniStart.Traits", T("MemberTraits"));
                var rect = (RectTransform)edit.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
                rect.pivot = new Vector2(0, 0);
                rect.anchoredPosition = new Vector2(125, 4);
                rect.sizeDelta = new Vector2(90, 40);
                edit.GetComponent<ToolTip>().OnToolTip = () => card.Stats == null ? "" :
                    string.Join("\n", card.Stats.Traits.Skip(1).Select(t => t.GetName()));
                edit.onClick += () => BeginMemberTraits(card);
            }
            var slot = grid.transform.Find("OniStart.Add");
            if (slot == null && count < 12)
            {
                var add = StarterButton(first, grid.gameObject, "OniStart.Add", T("AddMember"));
                add.GetComponent<LayoutElement>().ignoreLayout = false;
                var caption = add.GetComponentInChildren<LocText>();
                caption.fontSizeMax = 22;
                caption.SetText("<size=48>+</size>\n" + T("AddMember"));
                add.bgImage.canvasRenderer.SetAlpha(.78f);
                add.onClick += () =>
                {
                    if (Open || controller != screen) return;
                    Cards.AddStarter(screen);
                    ArrangeStarters();
                };
                slot = add.transform;
            }
            if (slot != null)
            {
                slot.SetAsLastSibling();
                slot.gameObject.SetActive(count < 12);
            }
        }

        private void CrewButton(CharacterContainer first, LocText title, string name, string text, ManagerPage target, int side)
        {
            var screen = (MinionSelectScreen)controller;
            var button = StarterButton(first, title.gameObject, name, text);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(200 * side, 0);
            rect.sizeDelta = new Vector2(162, 32);
            button.onClick += () => Begin(screen, target);
        }

        private static KButton StarterButton(CharacterContainer card, GameObject parent, string name, string text)
        {
            var source = (KButton)shuffleButton.GetValue(card);
            var button = Util.KInstantiateUI<KButton>(source.gameObject, parent, true);
            button.name = name;
            button.ClearOnClick();
            var label = button.GetComponentInChildren<LocText>();
            label.key = "";
            label.SetText(text);
            label.GetComponent<ContentSizeFitter>().enabled = false;
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = 11;
            label.fontSizeMax = 17;
            var rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(3, 0);
            rect.offsetMax = new Vector2(-3, 0);
            button.GetComponent<ToolTip>().SetSimpleTooltip(text);
            return button;
        }

        private void BeginMemberTraits(CharacterContainer card)
        {
            if (Open || card.Stats == null || !currentCards.Contains(card)) return;
            editingCard = card;
            editingStats = card.Stats;
            bionic = editingStats.personality.model == BionicMinionConfig.MODEL;
            keepSwimming = !bionic && ClusterManager.Instance?.GetStartWorld()?.worldTags?.Contains(new Tag("Aquatic")) == true;
            if (bionic)
            {
                // 仿生人由原版生成一个增强模块和一个漏洞，指定职业时沿用游戏的兼容列表。
                var aptitude = (string)AccessTools.Field(typeof(CharacterContainer), "guaranteedAptitudeID").GetValue(card);
                var upgrades = Stats.BIONICUPGRADETRAITS;
                if (aptitude != null && Stats.ARCHETYPE_BIONIC_TRAIT_COMPATIBILITY.ContainsKey(aptitude))
                    upgrades = (List<Stats.TraitVal>)AccessTools.Method(typeof(MinionStartingStats),
                        "GetBionicTraitsCompatibleWithArchetype").Invoke(editingStats, new object[] { aptitude });
                goodChoices = upgrades.Select(t => t.id).ToArray();
                badChoices = Stats.BIONICBUGTRAITS.Select(t => t.id).ToArray();
                var ids = editingStats.Traits.Select(t => t.Id);
                memberDraft = new Member { Good = ids.Intersect(goodChoices).ToList(), Bad = ids.Intersect(badChoices).ToList() };
            }
            else
            {
                memberDraft = Crew.Capture(editingStats);
                goodChoices = Crew.Options(Stats.GOODTRAITS).Select(t => t.id)
                    .Where(id => !keepSwimming || id != Swimming).Distinct().ToArray();
                badChoices = Crew.Options(Stats.BADTRAITS).Select(t => t.id).Distinct().ToArray();
            }
            section = 0;
            focus = -1;
            removeUntil = 0;
            scroll = side = Vector2.zero;
            query = message = "";
            blocker.SetActive(true);
        }

        private void ApplyMemberTraits()
        {
            try
            {
                if (bionic)
                {
                    int upgrade = editingStats.Traits.FindIndex(t => goodChoices.Contains(t.Id));
                    int bug = editingStats.Traits.FindIndex(t => badChoices.Contains(t.Id));
                    Settings.Check(upgrade >= 0 && memberDraft.Good.Count == 1, T("InvalidGood"));
                    Settings.Check(bug >= 0 && memberDraft.Bad.Count == 1, T("InvalidBad"));
                    editingStats.Traits[upgrade] = Db.Get().traits.Get(memberDraft.Good[0]);
                    editingStats.Traits[bug] = Db.Get().traits.Get(memberDraft.Bad[0]);
                }
                else
                {
                    Crew.Check(memberDraft);
                    // 用实际兴趣校验互斥，只替换优缺点。
                    Crew.Apply(editingStats, new Member
                    {
                        SetGood = true, Good = memberDraft.Good,
                        SetBad = true, Bad = memberDraft.Bad
                    });
                }
                // 原版 SetMinion 会同步预览对象和属性，但也会把衣柜重置为默认搭配。
                int outfit = (int)outfitIndex.GetValue(editingCard);
                editingCard.SetMinion(editingStats);
                if (outfit != (int)outfitIndex.GetValue(editingCard))
                {
                    outfitIndex.SetValue(editingCard, outfit);
                    refreshOutfit(editingCard);
                }
                Close();
            }
            catch (System.IO.InvalidDataException error) { message = error.Message; }
        }

        private void DrawMemberTraits(float width, float height)
        {
            buttonIndex = 0;
            string goodTitle = T(bionic ? "BionicUpgrade" : "Good");
            string badTitle = T(bionic ? "BionicBug" : "Bad");
            bool confirming = Time.unscaledTime < removeUntil;
            GUILayout.BeginArea(new Rect((width - Width) / 2, (height - Height) / 2, Width, Height), surface);
            GUILayout.Label(editingStats.Name + "   ·   " + T("MemberTraits"), titleBar, GUILayout.Height(44));
            GUILayout.Space(12);
            GUILayout.BeginHorizontal(GUILayout.Height(539));
            GUILayout.BeginVertical(GUILayout.Width(232));
            side = GUILayout.BeginScrollView(side, GUILayout.Height(524));
            DrawSelectedTraits(goodTitle, memberDraft.Good);
            DrawSelectedTraits(badTitle, memberDraft.Bad);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.Space(12);
            GUILayout.BeginVertical(GUILayout.Width(724));
            GUILayout.BeginHorizontal();
            int next = Tabs(section, goodTitle, badTitle);
            if (next != section) { section = next; query = ""; scroll = Vector2.zero; }
            GUILayout.EndHorizontal();
            Search();
            // 仿生模块选项少，但解锁的能力说明更长。
            int listHeight = bionic ? 190 : 336;
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(listHeight));
            string hovered = Choices(section == 0 ? goodChoices : badChoices, TraitName,
                section == 0 ? memberDraft.Good : memberDraft.Bad, bionic ? 1 : 8);
            GUILayout.EndScrollView();
            if (hovered != null && focus < 0 && !GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                hovered = null;
            GUILayout.Label(hovered == null ? "" : Clean(Db.Get().traits.Get(hovered).GetTooltip()), small,
                GUILayout.Height(442 - listHeight), GUILayout.Width(705));
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUI.enabled = currentCards.Count > 1;
            bool remove = Click(confirming ? T("ConfirmRemove") : T("RemoveMember"), 164, false, confirming ? primary : action);
            GUI.enabled = true;
            GUILayout.Label(string.IsNullOrEmpty(message) ? T("ThisStart") : message, small, GUILayout.Width(485), GUILayout.Height(48));
            GUILayout.FlexibleSpace();
            bool cancel = Click(T("Cancel"), 112);
            bool apply = Click(T("ApplyTraits"), 165, false, primary);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            if (Event.current.type == EventType.Repaint) buttonCount = buttonIndex;
            if (remove && confirming)
            {
                Cards.RemoveStarter((MinionSelectScreen)controller, editingCard);
                Close();
                ArrangeStarters();
            }
            else if (remove) { removeUntil = Time.unscaledTime + 3; focus = -1; }
            else if (cancel) Close();
            else if (apply) ApplyMemberTraits();
        }

        private void DrawSelectedTraits(string title, List<string> selected)
        {
            GUILayout.Label(title, groupTitle);
            if (selected.Count == 0) GUILayout.Label(T("NoTraits"), small);
            for (int i = 0; i < selected.Count; i++)
            {
                string label = Clean(TraitName(selected[i]));
                if (bionic || (keepSwimming && selected[i] == Swimming))
                    GUILayout.Label(label, GUILayout.Width(202));
                else if (Click("×   " + label, 202, true))
                {
                    selected.RemoveAt(i);
                    message = "";
                    removeUntil = 0;
                    break;
                }
            }
            GUILayout.Space(12);
        }
    }
}
