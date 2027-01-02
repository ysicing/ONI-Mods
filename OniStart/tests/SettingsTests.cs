using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using ProcGen;

namespace OniStart
{
    internal static class SettingsTests
    {
        private static void Require(bool value, string label)
        {
            if (!value) throw new Exception(label);
        }

        private static void Reject(Settings s)
        {
            try { s.Validate(); }
            catch (InvalidDataException) { return; }
            throw new Exception("应拒绝无效配置");
        }

        private static HashSet<string> Slots(string text)
        {
            return new HashSet<string>(Regex.Matches(text, @"\{\d+\}").Cast<Match>().Select(m => m.Value));
        }

        private static void CheckLanguages()
        {
            var english = I18n.Read("en");
            foreach (var code in new[] { "en", "zh", "zh-Hant", "ko", "ru" })
            {
                var catalog = I18n.Read(code);
                Require(english.Keys.ToHashSet().SetEquals(catalog.Keys), code + " 翻译键不一致");
                I18n.Select(code);
                foreach (var pair in catalog)
                {
                    string tag = code + " " + pair.Key;
                    Require(!string.IsNullOrWhiteSpace(pair.Value) && I18n.T(pair.Key) == pair.Value, tag);
                    Require(Slots(pair.Value).SetEquals(Slots(english[pair.Key])), tag + " 占位符不一致");
                    string.Format(pair.Value, 1, 2, 3, 4);
                }
                var invalid = new Settings();
                invalid.Crew.Clear();
                try { invalid.Validate(); throw new Exception("应拒绝空队伍"); }
                catch (InvalidDataException e) { Require(e.Message == catalog["InvalidCrew"], code + " 校验提示"); }
            }

            foreach (var code in new[] { "zh", "zh_klei", "zh-CN", "ZH_hans" })
            {
                I18n.Select(code);
                Require(I18n.Language == "zh", code);
            }
            foreach (var code in new[] { "zh-TW", "zh_HK", "zh-Hant-TW", "zh_MO" })
            {
                I18n.Select(code);
                Require(I18n.Language == "zh-Hant", code);
            }
            I18n.Select("zh", new[] { "msgid \"\"", "\"Language: zh_TW\\n\"" });
            Require(I18n.T("SaveSettings") == "儲存設定", "游戏合并语言代码后仍需区分繁体");
            I18n.Select("ko_klei");
            Require(I18n.Language == "ko", "韩文");
            I18n.Select("ru_klei");
            Require(I18n.Language == "ru", "俄文");
            foreach (var code in new[] { "en", "", null, "fr-FR" })
            {
                I18n.Select(code);
                Require(I18n.T("SaveSettings") == "Save settings", "默认使用英文");
            }
            Console.WriteLine("OniStart 五种语言通过，每种 " + english.Count + " 条");
        }

        private static void CheckTraitSelection()
        {
            var layout = new ClusterLayout { startWorldIndex = 1, worldPlacements = new List<WorldPlacement>() };
            layout.worldPlacements.Add(new WorldPlacement { world = "other" });
            layout.worldPlacements.Add(new WorldPlacement { world = "start" });
            layout.worldPlacements.Add(new WorldPlacement { world = "other" });
            var saved = new StarMap { Template = "custom" };
            saved.Worlds.Add(new Planet { Id = "start", SetTraits = true, Traits = { "saved" } });
            Settings.Active.Map = saved;
            var draft = TraitSelection.Edit("test", layout);
            Require(draft.Worlds.All(w => !w.SetTraits), "不同模板不能继承特质");
            draft.Worlds[1].SetTraits = true;
            draft.Worlds[1].Traits.Add("metal");
            draft.Worlds[2].SetTraits = true;
            TraitSelection.Current = draft;
            var chosen = TraitSelection.For("test");
            Require(chosen.At(1, "start").Traits.Single() == "metal", "非零起始星下标");
            Require(!chosen.At(0, "other").SetTraits && chosen.At(2, "other").SetTraits &&
                chosen.At(2, "other").Traits.Count == 0, "同名星球的随机和无特质应独立");
            Require(chosen.At(1, "replacement") == null && chosen.At(3, "other") == null, "混搭替换星球后不能错用特质");
            var edit = TraitSelection.Edit("test", layout);
            edit.Worlds[1].Traits.Clear();
            Require(chosen.Worlds[1].Traits.Count == 1, "取消编辑不能改动已应用的特质");
            Require(TraitSelection.For("custom").At(0, "start").Traits.Single() == "saved", "保留已保存的星群");
            TraitSelection.Current = null;
            Settings.Active.Map = null;
            Require(TraitSelection.For("test") == null, "下一局不沿用临时特质");

            var a = new WorldTrait { filePath = "a" };
            var b = new WorldTrait { filePath = "b" };
            var world = new ProcGen.World();
            world.worldTraitRules.Clear();
            Require(!Stars.Recommended(world, a) && Stars.TraitRestriction(world, a) == null,
                "没有随机池的星球仍能手选特质");
            var dormant = new WorldTrait { filePath = "traits/GeoDormant" };
            Require(Stars.TraitRestriction(world, dormant) == "NoOptionalGeysers",
                "没有可减喷口时，休眠性地质不能反向增加喷口");

            a.exclusiveWithTags.Add("CoreTrait");
            b.exclusiveWithTags.Add("CoreTrait");
            Require(Stars.Conflicts(a, b), "共享互斥标签的地核特质不可并选");
            b.exclusiveWithTags.Clear();
            b.traitTags.Add("CoreTrait");
            Require(!Stars.Conflicts(a, b), "普通标签不是互斥标签");
            b.exclusiveWith.Add("a");
            Require(Stars.Conflicts(a, b), "单向互斥也要阻止");
        }

        private static void CheckPrinter()
        {
            var legacy = JsonConvert.DeserializeObject<Settings>(@"{""Pod"":{""Refresh"":false,""Cap"":10,""Cycles"":4,""Items"":[""Water""]}}");
            Require(!legacy.Advanced && !legacy.Pod.Refresh && legacy.Pod.Cycles == 4 &&
                legacy.Pod.Items.Single() == "Water", "旧设置应保留打印规则，默认关闭高级编辑");
            Require(!legacy.Pod.AtCapacity(9) && legacy.Pod.AtCapacity(10), "达到人口上限时切换为补给包");
            var edit = Settings.Copy(legacy);
            edit.Advanced = true;
            edit.Pod.Items.Clear();
            Require(!legacy.Advanced && legacy.Pod.Items.Count == 1, "取消编辑不能更改生效中的规则");
        }

        private static void CheckRoomSizes()
        {
            var legacy = JsonConvert.DeserializeObject<Settings>("{}");
            Require(legacy.RoomSize == 240 && legacy.RoomSizeOverrides.Count == 0, "未设置房间大小时默认上限为 240 格");
            var edit = Settings.Copy(legacy);
            edit.RoomSize = 119;
            Reject(edit);
            edit.RoomSize = 481;
            Reject(edit);
            edit.RoomSize = 360;
            edit.RoomSizeOverrides["Farm"] = 119;
            Reject(edit);
            edit.RoomSizeOverrides["Farm"] = 481;
            Reject(edit);
            edit.RoomSizeOverrides["Farm"] = 120;
            edit.Validate();
            Require(legacy.RoomSizeFor("Farm") == 240, "房间草稿不能改动原配置");
            edit.RoomSizeOverrides.Clear();
            Require(edit.RoomSizeFor("Farm") == 360, "取消单独设置后跟随统一上限");

            var room = new Room { cavity = new CavityInfo() };
            foreach (int size in new[] { 120, 240, 241, 480 })
            {
                var limit = new RoomSizes.Limit(size);
                room.cavity.cells = Enumerable.Range(0, size).ToList();
                Require(limit.isSatisfied(room) && limit.name.Contains(size.ToString()), "上限本身应满足面积要求且显示正确");
                room.cavity.cells.Add(size);
                Require(!limit.isSatisfied(room), "多一格应判定为超出上限");
            }
        }

        public static void Main(string[] args)
        {
            CheckLanguages();
            CheckTraitSelection();
            CheckPrinter();
            CheckRoomSizes();
            // 离线没有游戏数据库，跳过构造器中的随机抽卡，只测改名对现有卡片的影响。
            var card = (MinionStartingStats)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(MinionStartingStats));
            card.NameStringKey = "ADA";
            var renamed = Crew.Apply(card, new Member { Name = "开拓者" });
            Require(renamed.Name == "开拓者" && renamed.NameStringKey == "ADA", "自定义姓名不能清除预览所需的角色标识");
            var file = System.IO.Path.Combine(args[0], "settings.json");
            Settings.Load(file);
            var s = Settings.Copy(Settings.Active);
            Require(s.Crew.Count == 3 && s.Pod.Candidates.Count == 3, "复制配置时不应叠加默认队员");
            Require(s.InterestLevel == 0 && !s.RandomInterestLevels, "未设置兴趣属性时应沿用游戏分配");
            var fixedLevel = JsonConvert.DeserializeObject<Settings>(@"{""InterestLevel"":15}");
            fixedLevel.Validate();
            Require(!fixedLevel.RandomInterestLevels && fixedLevel.InterestLevel == 15 &&
                fixedLevel.InterestMin == 1 && fixedLevel.InterestMax == 100, "旧配置保留固定值，随机范围默认为 1 到 100");
            s.InterestLevel = -1;
            Reject(s);
            s.InterestLevel = 101;
            Reject(s);
            s.InterestLevel = 100;
            s.Validate();
            s.InterestLevel = 10;
            s.RandomInterestLevels = true;
            s.InterestMin = 0;
            Reject(s);
            s.InterestMin = 20;
            s.InterestMax = 101;
            Reject(s);
            s.InterestMax = 19;
            Reject(s);
            s.InterestMax = 20;
            s.Validate();
            s.InterestMax = 35;
            s.RoomSize = 120;
            s.RoomSizeOverrides["Farm"] = 480;
            s.Crew.RemoveAt(2);
            s.Crew[0].Name = "开拓者";
            s.Crew[0].Levels["Digging"] = 12;
            s.Presets["新星"] = Settings.Copy(s.Crew);
            s.Crew[0].Name = "编辑中";
            s.Map = new StarMap { Template = "test", Rings = 12 };
            s.Map.Worlds.Add(new Planet { Id = "a", Width = 128, Height = 192, Pinned = true });
            s.Map.Worlds.Add(new Planet { Id = "b", Width = 96, Height = 128, Pinned = true, Q = 2, R = -3 });
            s.Save();
            s.Advanced = true;
            s.Pod.Cap = 15;
            s.Save();
            Require(File.Exists(file + ".bak"), "覆盖前应备份");
            Settings.Load(file);
            s = Settings.Active;
            Require(s.RoomSizeFor("Farm") == 480 && s.RoomSizeFor("Kitchen") == 120, "回读后保留单独和统一的房间上限");
            Require(s.InterestLevel == 10 && s.Crew[0].Levels["Digging"] == 12, "兴趣属性和个人指定值应独立保存");
            Require(s.RandomInterestLevels && s.InterestMin == 20 && s.InterestMax == 35, "随机模式和上下限应独立保存");
            Require(s.Crew.Count == 2 && s.Pod.Candidates.Count == 3, "读取时不应叠加默认成员");
            Require(s.Presets["新星"][0].Levels["Digging"] == 12 && s.Presets["新星"][0].Name == "开拓者" &&
                s.Crew[0].Name == "编辑中" && s.Pod.Cap == 15 && s.Advanced, "配置回读或独立预设异常");
            Require(s.Map.Worlds.Last().Distance == 3, "坐标距离错误");
            string before = JsonConvert.SerializeObject(s);
            I18n.Select("zh-TW");
            Require(I18n.T("Loaded", "新星 {0}") == "已載入 新星 {0}", "名称应原样保留");
            Require(before == JsonConvert.SerializeObject(s), "翻译不得更改队员、预设或星群配置");
            s.Map.Worlds.Last().Q = s.Map.Worlds.Last().R = 0;
            Reject(s);
            s.Map.Worlds.Last().Q = 12;
            Reject(s);
            s.Map = null;
            s.Pod.Custom = true;
            s.Pod.Candidates.Clear();
            s.Pod.Packages = 0;
            Reject(s);
            s.Pod.Packages = 2;
            s.Validate();
            s.Crew.Clear();
            Reject(s);
            Console.WriteLine("OniStart 配置测试通过");
        }
    }
}
