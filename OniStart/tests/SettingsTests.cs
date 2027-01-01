using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            a.exclusiveWithTags.Add("CoreTrait");
            b.exclusiveWithTags.Add("CoreTrait");
            Require(Stars.Conflicts(a, b), "共享互斥标签的地核特质不可并选");
            b.exclusiveWithTags.Clear();
            b.traitTags.Add("CoreTrait");
            Require(!Stars.Conflicts(a, b), "普通标签不是互斥标签");
            b.exclusiveWith.Add("a");
            Require(Stars.Conflicts(a, b), "单向互斥也要阻止");
        }

        public static void Main(string[] args)
        {
            CheckTraitSelection();
            var file = System.IO.Path.Combine(args[0], "settings.json");
            Settings.Load(file);
            var s = Settings.Copy(Settings.Active);
            Require(s.Crew.Count == 3 && s.Pod.Candidates.Count == 3, "复制配置时不应叠加默认队员");
            s.Crew.RemoveAt(2);
            s.Crew[0].Name = "开拓者";
            s.Crew[0].Levels["Digging"] = 12;
            s.Presets["新星"] = Settings.Copy(s.Crew);
            s.Crew[0].Name = "编辑中";
            s.Map = new StarMap { Template = "test", Rings = 12 };
            s.Map.Worlds.Add(new Planet { Id = "a", Width = 128, Height = 192, Pinned = true });
            s.Map.Worlds.Add(new Planet { Id = "b", Width = 96, Height = 128, Pinned = true, Q = 2, R = -3 });
            s.Save();
            s.Pod.Cap = 15;
            s.Save();
            Require(File.Exists(file + ".bak"), "覆盖前应备份");
            Settings.Load(file);
            s = Settings.Active;
            Require(s.Crew.Count == 2 && s.Pod.Candidates.Count == 3, "读取时不应叠加默认成员");
            Require(s.Presets["新星"][0].Levels["Digging"] == 12 && s.Presets["新星"][0].Name == "开拓者" &&
                s.Crew[0].Name == "编辑中" && s.Pod.Cap == 15, "配置回读或独立预设异常");
            Require(s.Map.Worlds.Last().Distance == 3, "坐标距离错误");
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
