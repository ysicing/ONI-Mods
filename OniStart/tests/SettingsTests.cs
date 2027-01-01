using System;
using System.IO;
using System.Linq;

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

        public static void Main(string[] args)
        {
            var file = Path.Combine(args[0], "settings.json");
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
