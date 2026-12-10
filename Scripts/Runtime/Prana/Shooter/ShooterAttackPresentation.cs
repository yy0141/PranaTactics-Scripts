using System;
using UnityEngine;

using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 同じ発射操作に属するShooter弾で、構えと生成時の弾の表示を共有します。
    /// </summary>
    [DefaultExecutionOrder(32050)]
    [DisallowMultipleComponent]
    internal sealed class ShooterAttackPresentation : MonoBehaviour
    {

        private readonly Shot[] _shots = new Shot[2];

        /// <summary>
        /// 使用側の腕を構え、同じ分割弾に一つの充填表示を割り当てます。
        /// </summary>
        internal bool Register(UnitBehavior owner, PranamContext context, MeshFilter mesh, MeshRenderer renderer, float fireTime)
        {
            if (string.IsNullOrEmpty(context.SoundGroupId) || mesh == null || mesh.sharedMesh == null || renderer == null)
            {
                return false;
            }
            int slot = context.IsMain ? 0 : 1;
            Shot shot = _shots[slot];
            if (shot == null || shot.GroupId != context.SoundGroupId)
            {
                UnbraArmPose pose = UnbraArmPose.Create(owner.MicroUnitBehavior.Model.transform, context.IsMain, false);
                if (pose == null)
                {
                    return false;
                }
                shot?.Dispose();
                shot = new Shot(owner, context, pose, mesh, renderer, fireTime);
                _shots[slot] = shot;
            }
            shot.AddProjectile();
            return true;
        }

        /// <summary>
        /// 最後の弾が発射または破棄された時点から、構えを解除します。
        /// </summary>
        internal void Release(PranamContext context)
        {
            FindShot(context)?.ReleaseProjectile();
        }

        private Shot FindShot(PranamContext context)
        {
            Shot shot = _shots[context.IsMain ? 0 : 1];
            return shot != null && shot.GroupId == context.SoundGroupId ? shot : null;
        }

        private void Update()
        {
            foreach (Shot shot in _shots)
            {
                shot?.RestorePose();
            }
        }

        private void LateUpdate()
        {
            for (int i = 0; i < _shots.Length; i++)
            {
                Shot shot = _shots[i];
                if (shot == null)
                {
                    continue;
                }
                if (shot.IsComplete)
                {
                    shot.Dispose();
                    _shots[i] = null;
                }
                else
                {
                    shot.Render(null);
                }
            }
        }

        private void OnDisable()
        {
            for (int i = 0; i < _shots.Length; i++)
            {
                _shots[i]?.Dispose();
                _shots[i] = null;
            }
        }

        /// <summary>
        /// メインまたはサブの一回分の発射表示です。
        /// </summary>
        private sealed class Shot : IDisposable
        {


            private readonly Transform _owner;
            private readonly Vector3 _ownerStart;
            private readonly Vector3 _origin;
            private readonly Vector3 _size;
            private readonly UnbraArmPose _pose;
            private readonly UnbraFirstPersonArm _firstPersonArm;
            private readonly ShooterChargeVisual _charge;
            private readonly float _fireTime;
            private readonly float _started = Time.time;
            private int _projectiles;
            private float _released = float.PositiveInfinity;
            private float _releaseWeight;

            internal string GroupId { get; }
            internal bool IsComplete => Time.time >= _released + ShooterAttackTiming.k_ReturnSeconds;

            internal Shot(UnitBehavior owner, PranamContext context, UnbraArmPose pose, MeshFilter mesh, MeshRenderer renderer,
                float fireTime)
            {
                GroupId = context.SoundGroupId;
                _owner = owner.MicroUnitBehavior.transform;
                _ownerStart = _owner.position;
                _origin = context.GeneratePosition;
                _pose = pose;
                _fireTime = fireTime;
                _size = mesh.transform.lossyScale * context.ShooterPalmDivision;
                _charge = new ShooterChargeVisual(_owner, mesh.sharedMesh, renderer.sharedMaterials,
                    mesh.gameObject.layer, renderer.renderingLayerMask);
                _firstPersonArm = UnbraFirstPersonArm.Create(owner, context.IsMain, () => !IsComplete, Render);
            }

            internal void AddProjectile()
            {
                _projectiles++;
                _released = float.PositiveInfinity;
            }

            internal void ReleaseProjectile()
            {
                float weight = GetWeight();
                _projectiles--;
                if (_projectiles == 0)
                {
                    _releaseWeight = weight;
                    _released = Time.time;
                    _charge.Hide();
                }
            }

            internal void Render(Camera camera)
            {
                Vector3 origin = _origin + _owner.position - _ownerStart;
                Vector3 palm = _pose.ApplyShooter(_owner, origin, _size.y * 0.5f, GetWeight(), camera);
                if (_projectiles > 0)
                {
                    _charge.Render(Time.time - _started, _fireTime, camera != null ? palm : origin,
                        camera != null ? camera.transform.rotation : _owner.rotation, _size.y);
                }
            }

            internal void RestorePose()
            {
                _pose.Restore();
            }

            private float GetWeight()
            {
                return _projectiles > 0
                    ? ShooterAttackTiming.ReachWeight(Time.time - _started)
                    : _releaseWeight * ShooterAttackTiming.ReturnWeight(Time.time - _released);
            }

            public void Dispose()
            {
                RestorePose();
                _firstPersonArm?.Dispose();
                _charge.Destroy();
            }
        }
    }
}
