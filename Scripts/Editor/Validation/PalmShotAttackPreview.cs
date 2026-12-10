using System;
using UnityEditor;
using UnityEngine;

using PranaTactics.Prana;
using PranaTactics.Pranam;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// GunnerとSniperの構え、単発・散弾・連射、および腕の復帰を表示します。
    /// </summary>
    internal sealed class PalmShotAttackPreview : IRangedAttackPreview
    {
        private const float k_FlightSeconds = 0.38f;
        private const float k_FirstLaunch = ShooterAttackTiming.k_ReachSeconds + ShooterAttackTiming.k_PalmGenerationSeconds;
        private readonly Transform _model;
        private readonly Transform[] _projectiles;
        private readonly int _pelletCount;
        private readonly int _shotCount;
        private readonly float _interval;
        private readonly float _spread;
        private UnbraArmPose _pose;

        private float LastLaunch => k_FirstLaunch + (_shotCount - 1) * _interval;
        public float Duration => LastLaunch + k_FlightSeconds;

        /// <summary>
        /// 弾の見た目を実際のPrefabから取り出し、プレビューに必要な発射数を準備します。
        /// </summary>
        internal PalmShotAttackPreview(PreviewRenderUtility preview, PranamData data, GameObject prefab, Transform model, float modelScale)
        {
            _model = model;
            bool automatic = data.Range == nameof(AutomaticGunnerBehavior) || data.Range == nameof(AutomaticStealthGunnerBehavior);
            _shotCount = automatic ? 3 : 1;
            _pelletCount = 1;
            if (data is GunnerPranamData gunner)
            {
                _interval = automatic ? Mathf.Max(0.01f, gunner.FireInterval) : 0.0f;
                if (data.Range == nameof(ShotgunGunnerBehavior))
                {
                    _pelletCount = Mathf.Max(1, gunner.BulletCount);
                    _spread = gunner.SpreadAngle;
                }
            }

            var root = new GameObject("Palm Shot Preview") { hideFlags = HideFlags.HideAndDontSave };
            preview.AddSingleGO(root);
            MeshFilter filter = prefab.GetComponent<MeshFilter>();
            MeshRenderer renderer = prefab.GetComponent<MeshRenderer>();
            _projectiles = new Transform[_shotCount * _pelletCount];
            for (int i = 0; i < _projectiles.Length; i++)
            {
                _projectiles[i] = ShooterAttackPreview.CreateVisual(root.transform, "射撃弾", filter.sharedMesh, renderer.sharedMaterials);
                _projectiles[i].localScale = prefab.transform.localScale * modelScale;
            }
        }

        /// <summary>
        /// メインの右腕またはサブの左腕を選びます。
        /// </summary>
        public void SetHand(bool isMain)
        {
            _pose?.Restore();
            _pose = UnbraArmPose.Create(_model, isMain, false);
            if (_pose == null)
            {
                throw new InvalidOperationException("射撃プレビューに必要な腕の骨がありません。");
            }
        }

        /// <summary>
        /// 腕の構えを開始してから復帰が完了するまでを判定します。
        /// </summary>
        public bool ShowsArm(float seconds)
        {
            return seconds > 0.0f && seconds < LastLaunch + ShooterAttackTiming.k_ReturnSeconds;
        }

        /// <summary>
        /// 現在表示している発射工程を返します。
        /// </summary>
        public string GetStage(float seconds)
        {
            if (seconds < ShooterAttackTiming.k_ReachSeconds)
            {
                return "構え";
            }
            if (seconds < k_FirstLaunch)
            {
                return "手のひらの前に生成";
            }
            if (seconds < LastLaunch)
            {
                return "連射・構えを維持";
            }
            return ShowsArm(seconds) ? "発射・腕を戻す" : "復帰完了";
        }

        /// <summary>
        /// 発射位置を固定して弾を飛ばし、最後の発射後に腕を戻します。
        /// </summary>
        public void Render(float seconds, Vector3 target, Camera camera)
        {
            Vector3 muzzle = _pose.ApplyPalmShot(_model, target, 1.0f, camera);
            float weight = seconds < LastLaunch
                ? ShooterAttackTiming.ReachWeight(seconds)
                : ShooterAttackTiming.ReturnWeight(seconds - LastLaunch);
            _pose.ApplyPalmShot(_model, target, weight, camera);

            Vector3 direction = target - muzzle;
            for (int i = 0; i < _projectiles.Length; i++)
            {
                int shot = i / _pelletCount;
                float launch = k_FirstLaunch + shot * _interval;
                float generated = shot == 0 ? ShooterAttackTiming.k_ReachSeconds : launch;
                Transform projectile = _projectiles[i];
                projectile.gameObject.SetActive(seconds >= generated && seconds < launch + k_FlightSeconds);
                float fraction = _pelletCount > 1 ? i % _pelletCount / (float)(_pelletCount - 1) : 0.5f;
                Vector3 ray = Quaternion.AngleAxis(Mathf.Lerp(-_spread, _spread, fraction), Vector3.up) * direction;
                float travel = Mathf.InverseLerp(launch, launch + k_FlightSeconds, seconds);
                projectile.position = muzzle + ray * travel;
            }
        }
    }
}
