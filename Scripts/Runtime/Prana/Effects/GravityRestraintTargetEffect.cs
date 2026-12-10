using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 対象ごとに一つの拘束フィールドを保持し、ゲーム状態、接地点、視認状態へ追従します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GravityRestraintTargetEffect : MonoBehaviour
    {
        private UnitBehavior _unit;
        private GravityRestraintState _state;
        private GravityRestraintEffectProfile _profile;
        private GravityRestraintVfxController _effect;
        private GravityRestraintEffectManager _manager;
        private int _leaseVersion;

        /// <summary>
        /// 重複生成せず、現在の拘束状態に対応する表示を開始します。
        /// </summary>
        public static void PlayBind(UnitBehavior unit, GravityRestraintState state, GravityRestraintEffectProfile profile, float radius)
        {
            if (unit == null || state == null || profile == null || profile.TargetPrefab == null ||
                float.IsNaN(radius) || float.IsInfinity(radius) || radius <= 0.0f)
            {
                return;
            }
            GravityRestraintTargetEffect target = unit.GetComponent<GravityRestraintTargetEffect>();
            if (target == null)
            {
                target = unit.gameObject.AddComponent<GravityRestraintTargetEffect>();
            }
            target._unit = unit;
            target._state = state;
            target._profile = profile;
            target._manager = GravityRestraintEffectManager.GetOrCreate(unit.gameObject.scene);
            if (target._effect == null || !target._effect.gameObject.activeSelf || target._effect.IsReleasing ||
                target._effect.LeaseVersion != target._leaseVersion)
            {
                target.ForceStop();
                target._effect = target._manager.PlayBind(profile, radius);
                target._leaseVersion = target._effect != null ? target._effect.LeaseVersion : 0;
            }
            if (target._effect != null)
            {
                target._effect.SetEffectRadius(radius);
            }
            target.UpdatePresentation();
        }

        /// <summary>
        /// 死亡やフェーズ離脱では即時終了し、期限切れでは解除演出へ移ります。
        /// </summary>
        private void LateUpdate()
        {
            if (_effect == null)
            {
                return;
            }
            if (_effect.LeaseVersion != _leaseVersion || !_effect.gameObject.activeSelf)
            {
                _effect = null;
                return;
            }
            MicroUnitBehavior micro = _unit != null ? _unit.GetMicroUnitBehavior() : null;
            if (_unit == null || _unit.GetUnitStatus() == null || !_unit.GetUnitStatus().IsAlive ||
                micro == null || !micro.gameObject.activeInHierarchy)
            {
                if (_state != null)
                {
                    _state.Remove();
                }
                ForceStop();
                return;
            }
            if (_state == null || !_state.IsActive)
            {
                _effect.PlayRelease();
                UpdatePresentation();
                return;
            }
            UpdatePresentation();
        }

        /// <summary>
        /// セルの接地面に沿って追従し、不可視の敵に表示しません。
        /// </summary>
        private void UpdatePresentation()
        {
            if (_effect == null)
            {
                return;
            }
            MicroUnitBehavior micro = _unit.GetMicroUnitBehavior();
            if (micro == null)
            {
                return;
            }
            Vector3 position = micro.transform.position;
            Vector3 normal = Vector3.up;
            BoardManager board = BoardManager.Instance;
            Vector2Int coordinate = micro.GetCurrentCoordinate();
            HexCell cell = board != null ? board.GetMicroPhaseHexCell(coordinate.x, coordinate.y) : null;
            position = TrapEffectSurface.Resolve(cell, position, out normal);
            _effect.SetPose(position + normal * _profile.GroundOffset, normal);
            UnitManager units = UnitManager.Instance;
            int observerTeam = units != null ? units.GetTeamId(units.ControlledUnitId) : -1;
            bool visible = !_unit.IsStealthHiddenFromTeam(observerTeam) ||
                (units != null && units.IsUnitVisibleToTeam(observerTeam, _unit.PlayerId));
            _effect.SetVisible(visible);
        }

        /// <summary>
        /// 古い対象のフィールドをプールへ戻します。
        /// </summary>
        private void ForceStop()
        {
            if (_effect != null && _manager != null && _effect.LeaseVersion == _leaseVersion)
            {
                _manager.Return(_effect);
            }
            _effect = null;
        }

        /// <summary>
        /// 非表示化、再生成、シーン離脱で旧フィールドを残しません。
        /// </summary>
        private void OnDisable()
        {
            ForceStop();
        }
    }
}
