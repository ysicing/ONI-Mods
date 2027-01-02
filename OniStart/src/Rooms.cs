using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using MaximumSize = STRINGS.ROOMS.CRITERIA.MAXIMUM_SIZE;
using static OniStart.I18n;

namespace OniStart
{
    [HarmonyPatch(typeof(Game), "OnPrefabInit")]
    internal static class RoomSizes
    {
        internal static bool WorkshopActive => Global.Instance.modManager.mods.Any(
            mod => mod.staticID == "room size edit" && mod.IsActive());

        // 升级前后的房间共用上限，避免同一空间被判定为建筑冲突。用基础房间 ID 保存设置。
        internal static RoomType[][] Groups()
        {
            var rooms = Db.Get().RoomTypes;
            return new[]
            {
                new[] { rooms.Latrine, rooms.PlumbedBathroom },
                new[] { rooms.Barracks, rooms.Bedroom, rooms.PrivateBedroom },
                new[] { rooms.MessHall, rooms.GreatHall, rooms.BanquetHall },
                new[] { rooms.Kitchen },
                new[] { rooms.MassageClinic },
                new[] { rooms.Hospital },
                new[] { rooms.PowerPlant },
                new[] { rooms.Farm },
                new[] { rooms.CreaturePen },
                new[] { rooms.Laboratory },
                new[] { rooms.RecRoom },
                new[] { rooms.Park, rooms.NatureReserve }
            };
        }

        internal sealed class Limit : RoomConstraints.Constraint
        {
            internal Limit(int size) : base(null, room => room.cavity.NumCells <= size, 1,
                string.Format(MaximumSize.NAME, size), string.Format(MaximumSize.DESCRIPTION, size)) { }
        }

        private static void Postfix()
        {
            if (WorkshopActive) return;
            // 主菜单保存时房间数据库已创建。在新开局和读档第一次探测前套用最新设置。
            var tuning = RoomProber.Tuning.Get();
            foreach (var group in Groups())
            {
                int size = Settings.Active.RoomSizeFor(group[0].Id);
                var limit = new Limit(size);
                // 探测器会跳过过大的空间，保留原版和其他模组所需的探测范围。
                tuning.maxRoomSize = Math.Max(tuning.maxRoomSize, size);
                foreach (var type in group)
                {
                    var rules = type.additional_constraints;
                    for (int i = 0; i < rules.Length; i++)
                    {
                        // 只替换当前房间的最大面积，原版共享约束仍可能被第三方房间引用。
                        var rule = rules[i];
                        if (rule == RoomConstraints.MAXIMUM_SIZE_64 || rule == RoomConstraints.MAXIMUM_SIZE_96 ||
                            rule == RoomConstraints.MAXIMUM_SIZE_120 || rule is Limit)
                            rules[i] = limit;
                    }
                }
            }
        }
    }

    internal sealed partial class Panel
    {
        private Dictionary<string, string> roomNames;
        private bool workshopRooms;

        private void PrepareRooms()
        {
            workshopRooms = RoomSizes.WorkshopActive;
            roomNames = RoomSizes.Groups().ToDictionary(rooms => rooms[0].Id,
                rooms => Clean(string.Join(T("ListSeparator"), rooms.Select(room => room.Name))));
        }

        private int RoomSizeSlider(int size)
        {
            if (Click("−", 42)) size = Math.Max(Settings.MinRoomSize, size - 1);
            GUILayout.BeginVertical(GUILayout.Width(256));
            GUILayout.Space(14);
            size = Mathf.RoundToInt(GUILayout.HorizontalSlider(size, Settings.MinRoomSize, Settings.MaxRoomSize));
            GUILayout.EndVertical();
            if (Click("+", 42)) size = Math.Min(Settings.MaxRoomSize, size + 1);
            GUILayout.Label(T("Tiles", size), GUILayout.Width(94));
            return size;
        }

        private void DrawRooms()
        {
            GUILayout.BeginVertical(GUILayout.Width(972));
            if (workshopRooms) GUILayout.Label(T("WorkshopRooms"), small);
            GUILayout.BeginHorizontal();
            GUILayout.BeginHorizontal(GUILayout.Width(348));
            GUILayout.Label(T("RoomLimit"), groupTitle);
            for (int size = Settings.MinRoomSize; size <= Settings.MaxRoomSize; size += 120)
                if (Click(size.ToString(), 48, size == draft.RoomSize)) draft.RoomSize = size;
            GUILayout.EndHorizontal();
            GUILayout.Space(14);
            draft.RoomSize = RoomSizeSlider(draft.RoomSize);
            if (Click(T("ResetAll"), 135))
            {
                draft.RoomSize = Settings.DefaultRoomSize;
                draft.RoomSizeOverrides.Clear();
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var room in roomNames)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(room.Value, GUILayout.Width(362));
                int size = draft.RoomSizeFor(room.Key);
                int edited = RoomSizeSlider(size);
                if (edited != size) draft.RoomSizeOverrides[room.Key] = edited;
                if (draft.RoomSizeOverrides.ContainsKey(room.Key) && Click(T("FollowRoomLimit"), 135))
                    draft.RoomSizeOverrides.Remove(room.Key);
                GUILayout.EndHorizontal();
                GUILayout.Space(4);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }
}
