using System;
using System.Collections.Generic;
using KSerialization;
using static OniLift.I18n;

namespace OniLift
{
    [SerializationConfig(MemberSerialization.OptIn)]
    internal sealed class LiftMaintenance : Workable
    {
        private enum Job { None, Repair, Lubricate }
        [Serialize] private Job order;
        [Serialize] private bool automatic;
        [Serialize] private bool autoRepair;
        [Serialize] private bool autoLubricate;
        private LiftStation station;
        private Storage storage;
        private KSelectable selectable;
        private FetchList2 delivery;
        private WorkChore<LiftMaintenance> work;
        private bool manualMenu, worn, lubricated, showingService;
        private static StatusItem service;

        private bool CanOrderManually => station.Line != null && station.Line.Connected &&
            station.Line.Base == station && station.Line.Service == null;
        private Tag Material => order == Job.Repair ? GameTags.RefinedMetal : GameTags.LubricatingOil;
        private int Amount => order == Job.Repair ? Settings.Current.RepairMetal : Settings.Current.OilMass;

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            SetOffsets(new[] { CellOffset.none, new CellOffset(1, 0) });
            synchronizeAnims = false;
            faceTargetWhenWorking = true;
            ConfigureMultitoolContext("build", EffectConfigs.BuildSplashId);
            workingPstComplete = workingPstFailed = null;
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            station = GetComponent<LiftStation>();
            storage = GetComponent<Storage>();
            selectable = GetComponent<KSelectable>();
            Subscribe((int)GameHashes.RefreshUserMenu, Menu);
            if (service == null)
                service = new StatusItem("OniLiftService", T("Maintenance"), T("MaintenanceTip"), "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID,
                    showWorldIcon: false).SetResolveStringCallback((_, data) => ((LiftMaintenance)data).Summary());
        }

        private string Summary()
        {
            var line = station.Line;
            if (line == null) return "";
            var owner = line.Service;
            if (owner == null) return T("OilLeft", Math.Ceiling(line.Car.Condition.OilLeft));
            string progress = owner.work != null
                ? T("Working", T(owner.order == Job.Repair ? "Repair" : "Lubricate"))
                : T(owner.order == Job.Repair ? "MetalDelivery" : "OilDelivery",
                    owner.storage.GetAmountAvailable(owner.Material), owner.Amount);
            return owner.automatic ? T("AutoOrder", line.Stops.IndexOf(owner.station) + 1, progress) : progress;
        }

        private void Menu(object data)
        {
            var config = Settings.Current;
            Button("action_repair", T(autoRepair ? "DisableRepair" : "EnableRepair"),
                () => Toggle(Job.Repair), T("AutoRepairTip", config.AutoRepairPercent, config.RepairMetal));
            Button("action_control", T(autoLubricate ? "DisableOil" : "EnableOil"),
                () => Toggle(Job.Lubricate), T("AutoOilTip", config.OilMass));
            if (order != Job.None && !automatic)
            {
                Button("action_cancel", T("Cancel"), Cancel, T("CancelTip"));
                return;
            }
            if (!CanOrderManually) return;
            if (Needed(Job.Repair))
                Button("action_repair", T("Repair"), () => Request(Job.Repair), T("RepairTip", config.RepairMetal));
            if (Needed(Job.Lubricate))
                Button("action_control", T("Lubricate"), () => Request(Job.Lubricate),
                    T("LubricateTip", config.OilMass, config.OilDistance, config.OilReduction));
        }

        private void Button(string icon, string label, System.Action action, string tip)
        {
            Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo(icon, label, action,
                tooltipText: tip), 0f);
        }

        private void Toggle(Job job)
        {
            if (job == Job.Repair) autoRepair = !autoRepair;
            else autoLubricate = !autoLubricate;
            if (automatic && order == job) Cancel();
            else Game.Instance.userMenu.Refresh(gameObject);
        }

        private bool Needed(Job job)
        {
            var drive = station.Line.Car.Condition;
            return job == Job.Repair ? drive.Wear > 0 : drive.OilLeft <= 0;
        }

        private void Request(Job job)
        {
            if (!CanOrderManually || order != Job.None || !Needed(job)) return;
            order = job;
            station.Line.Service = this;
            Game.Instance.userMenu.Refresh(gameObject);
        }

        // 车况全线共享，开关和库存属于本站。按站台从低到高选择接单站，已派出的任务优先保留。
        internal static void UpdateOrders(LiftLine line)
        {
            var drive = line.Car.Condition;
            LiftMaintenance owner = null, repair = null, oil = null;
            foreach (var stop in line.Stops)
            {
                var site = stop.Maintenance;
                bool canRepair = site.autoRepair && drive.RepairDue && stop.Available;
                bool canOil = site.autoLubricate && drive.OilLeft <= 0 && stop.Available;
                if (canRepair && repair == null) repair = site;
                if (canOil && oil == null) oil = site;
                if (site.order == Job.None) continue;

                // 读档和并线后可能有多张旧单。手动单只属于底站，开关不应影响手动单。
                bool valid = site.automatic
                    ? (site.order == Job.Repair ? canRepair : canOil)
                    : line.Connected && stop == line.Base && site.Needed(site.order);
                if (!valid || owner != null) site.Cancel();
                else owner = site;
            }
            // 没油时仍可维修。只撤回等待供油的自动单，保留已备料的工作和手动任务。
            if (repair != null && owner != null && owner.automatic && owner.order == Job.Lubricate &&
                owner.work == null && owner.storage.GetAmountAvailable(owner.Material) < owner.Amount)
            {
                owner.Cancel();
                owner = null;
            }
            if (owner == null && (repair != null || oil != null))
            {
                owner = repair != null ? repair : oil;
                owner.order = repair != null ? Job.Repair : Job.Lubricate;
                owner.automatic = true;
            }
            line.Service = owner;
            owner?.Schedule();
            foreach (var stop in line.Stops) stop.Maintenance.RefreshService();
        }

        private void RefreshService()
        {
            var line = station.Line;
            var drive = line.Car.Condition;
            bool show = line.Connected && (drive.OilLeft > 0 || line.Service != null);
            if (show != showingService)
            {
                showingService = show;
                selectable.ToggleStatusItem(service, show, this);
            }
            if (manualMenu != CanOrderManually || worn != (drive.Wear > 0) || lubricated != (drive.OilLeft > 0))
            {
                manualMenu = CanOrderManually;
                worn = drive.Wear > 0;
                lubricated = drive.OilLeft > 0;
                if (selectable.IsSelected) Game.Instance.userMenu.Refresh(gameObject);
            }
        }

        private void Schedule()
        {
            if (work != null && !work.isComplete) return;
            // 读档时由库存和订单重建搬运或工作任务，不持久化原版 Chore 引用。
            if (storage.GetAmountAvailable(Material) < Amount)
            {
                if (delivery != null) return;
                // 直接用整类 RefinedMetal 下单会按最大整件质量补到 800 kg，还可能选中熔融金属。
                // 只让原版在可用的具体元素之间择一搬运，缺料进度由站点统一显示。
                var tags = new HashSet<Tag>();
                foreach (var tag in ElementLoader.FindElementsByTag(Material))
                {
                    var element = ElementLoader.GetElement(tag);
                    if (order == Job.Repair ? element.IsSolid : element.IsLiquid) tags.Add(tag);
                }
                delivery = new FetchList2(storage, Db.Get().ChoreTypes.RepairFetch) { ShowStatusItem = false };
                delivery.Add(tags, null, Amount, Operational.State.Functional);
                delivery.Submit(() => delivery = null, true);
                return;
            }
            delivery?.Cancel("Materials delivered");
            delivery = null;
            SetWorkTime(Settings.Current.ServiceTime);
            work = new WorkChore<LiftMaintenance>(Db.Get().ChoreTypes.Repair, this, only_when_operational: false);
        }

        protected override void OnCompleteWork(WorkerBase worker)
        {
            base.OnCompleteWork(worker);
            work = null;
            var line = station.Line;
            if (order == Job.None || line == null || line.Service != this || storage.GetAmountAvailable(Material) < Amount) return;
            storage.ConsumeIgnoringDisease(Material, Amount);
            storage.Drop(Material);
            if (order == Job.Repair) line.Car.Condition.Repair();
            else line.Car.Condition.Lubricate();
            ClearOrder();
            line.RefreshRoutes();
            Game.Instance.userMenu.Refresh(gameObject);
        }

        private void ClearOrder()
        {
            order = Job.None;
            automatic = false;
            if (station.Line != null && station.Line.Service == this) station.Line.Service = null;
        }

        private void Cancel()
        {
            if (order == Job.None) return;
            var material = Material;
            ClearOrder();
            StopJobs();
            ReturnMaterials(material);
            Game.Instance.userMenu.Refresh(gameObject);
        }

        private void ReturnMaterials(Tag material)
        {
            if (storage.items.Count == 0) return;
            // 站台踏板只能托住复制人。中间站退料时优先放在同层紧邻的实心楼板上。
            int cell = station.Cell;
            foreach (int side in new[] { cell - 1, cell + 2 })
            {
                if (!Grid.IsValidCellInWorld(side, Grid.WorldIdx[cell]) || Grid.CellRow(side) != station.Floor ||
                    Grid.Solid[side] || Grid.Solid[Grid.CellAbove(side)] || !Grid.Solid[Grid.CellBelow(side)]) continue;
                var returned = new List<UnityEngine.GameObject>();
                storage.Drop(material, returned);
                foreach (var item in returned)
                    item.transform.SetPosition(Grid.CellToPosCCC(side, Grid.SceneLayer.Ore));
                return;
            }
            storage.Drop(material);
        }

        private void StopJobs()
        {
            delivery?.Cancel("Lift service cancelled");
            delivery = null;
            work?.Cancel("Lift service cancelled");
            work = null;
        }

        protected override void OnCleanUp()
        {
            StopJobs();
            base.OnCleanUp();
        }
    }
}
