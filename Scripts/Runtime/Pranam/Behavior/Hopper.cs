using UnityEngine;

using PranaTactics.Unit;

namespace PranaTactics.Pranam
{
    /// <summary>
    /// 手動発動せず、装備したUnitの登坂判定に参加するホッパーです。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Hopper : PranamBase
    {
        /// <summary>
        /// 装備全体の登坂設定を登録済みかどうかです。
        /// </summary>
        private bool _hasRegisteredEquipment;

        public override bool RequiresInput => false;
        public override bool CanUseHold => false;

        /// <summary>
        /// 通常の兵装スロットに接続し、攻撃用の検出を無効化します。
        /// </summary>
        public override void Initialize(int playerId, bool isMain, int number, UnitBehavior unitBehavior,
            PranamBehavior pranamBehavior, PranamData pranamData, int startAngle)
        {
            _isInitialized = false;
            if (unitBehavior == null || pranamBehavior == null || pranamData is not HopperPranamData)
            {
                Debug.LogError("ホッパーの初期化に必要なUnitと兵装データがありません。", this);
                return;
            }
            _playerId = playerId;
            _isMain = isMain;
            _number = number;
            _unitBehavior = unitBehavior;
            _mapUnitBehavior = unitBehavior.TacticalMapUnitBehavior;
            _pranamBehavior = pranamBehavior;
            GetComponent<SphereCollider>().enabled = false;
            _hasRegisteredEquipment = false;
            _isInitialized = true;
            UsePranam();
        }

        /// <summary>
        /// 攻撃対象を走査せず、装備全体から計算される移動能力を使用します。
        /// </summary>
        protected override void Update()
        {
        }

        /// <summary>
        /// 選択中のスロットによらず、登坂用の装備設定を再確認します。
        /// </summary>
        /// <remarks>
        /// コストは手動・自動の発動ではなく、ミクロの登坂移動が受理されたときに消費します。
        /// </remarks>
        public override void UsePranam()
        {
            if (!_isInitialized || _hasRegisteredEquipment || _mapUnitBehavior == null)
            {
                return;
            }
            _mapUnitBehavior.RefreshMovementEquipment();
            _hasRegisteredEquipment = true;
        }
    }
}
