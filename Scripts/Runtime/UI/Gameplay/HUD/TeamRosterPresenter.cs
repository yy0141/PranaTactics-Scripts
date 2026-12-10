using System.Collections.Generic;

using PranaTactics.Unit;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// 操作対象の陣営と表示するユニット一覧を既存サービスから取得します。
    /// </summary>
    public sealed class TeamRosterPresenter
    {
        private readonly List<UnitStatus> _statuses = new();
        private UnitManager _manager;

        public IReadOnlyList<UnitStatus> Statuses => _statuses;
        public bool ManagerChanged { get; private set; }
        public int LocalTeamId { get; private set; } = -1;

        /// <summary>
        /// 破棄・再生成と操作引き継ぎを表示用一覧へ反映します。
        /// </summary>
        public void Refresh()
        {
            UnitManager manager = UnitManager.Instance;
            ManagerChanged = _manager != manager;
            if (ManagerChanged)
            {
                _manager = manager;
                LocalTeamId = -1;
            }

            _statuses.Clear();
            if (manager == null)
            {
                return;
            }

            if (manager.LocalUnit != null)
            {
                LocalTeamId = manager.LocalUnit.GetTeamId();
            }

            if (LocalTeamId < 0)
            {
                return;
            }

            foreach (UnitBehavior unit in manager.GetAllUnitBehaviors())
            {
                UnitStatus status = unit != null ? unit.GetUnitStatus() : null;
                if (status != null)
                {
                    _statuses.Add(status);
                }
            }
        }
    }
}
