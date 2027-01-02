using UnityEngine;

namespace OniLift
{
    internal sealed class Cabin : OxygenBreather.IGasProvider
    {
        private readonly KBatchedAnimController shell;
        private readonly Vector3 origin;
        private int lastOpening = -1;

        internal Cabin(LiftStation station)
        {
            origin = Grid.CellToPosRBC(station.Cell, Grid.SceneLayer.Front);
            shell = FXHelpers.CreateEffect("onilift_cabin_kanim", origin, station.transform,
                false, Grid.SceneLayer.Front, true);
            shell.initialAnim = "open";
            shell.sceneLayer = Grid.SceneLayer.Front;
            shell.gameObject.SetActive(true);
        }

        internal void Draw(float position, int opening)
        {
            shell.transform.SetPosition(new Vector3(origin.x, position, origin.z));
            if (opening == lastOpening) return;
            if (opening == 2)
                shell.Play(lastOpening == 0 ? "opening" : "closing", KAnim.PlayMode.Once, 3f);
            else
                shell.Play(opening == 4 ? "open" : "idle", KAnim.PlayMode.Loop);
            lastOpening = opening;
        }

        internal void Destroy()
        {
            if (shell != null) Util.KDestroyGameObject(shell.gameObject);
        }

        // 封闭移动期间暂停与外界的呼吸交换。保留原有气体供应者，下车后由原版恢复。
        public void OnSetOxygenBreather(OxygenBreather breather) { }
        public void OnClearOxygenBreather(OxygenBreather breather) { }
        public bool IsBlocked() => false;
        public bool IsLowOxygen() => false;
        public bool HasOxygen() => true;
        // 原版以返回值判断能否呼吸。封闭舱内视为自循环，既不抽取沿途氧气也不向外排气。
        public bool ConsumeGas(OxygenBreather breather, float amount) => true;
        public bool ShouldEmitCO2() => false;
        public bool ShouldStoreCO2() => false;
    }
}
