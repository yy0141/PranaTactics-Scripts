using System;
using UnityEditor;
using UnityEngine;

using PranaTactics.Prana;
using PranaTactics.Pranam;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 実際の腕の姿勢と弾の材質を使い、Shooterの発射工程を任意の時点で表示します。
    /// </summary>
    internal sealed class ShooterAttackPreview : IRangedAttackPreview
    {
        private const int k_ChargeScale = 3;
        private const float k_FlightSeconds = 0.45f;
        private readonly Transform _model;
        private readonly ShooterChargeVisual _charge;
        private readonly Transform[] _projectiles = new Transform[ShooterVolleyLayout.k_ProjectileCount];
        private readonly Vector3[] _offsets = new Vector3[ShooterVolleyLayout.k_ProjectileCount];
        private readonly Vector2[] _spreadSamples = new Vector2[ShooterVolleyLayout.k_ProjectileCount];
        private readonly float _chargeDiameter;
        private readonly float _fireTime;
        private readonly float _spreadAngle;
        private UnbraArmPose _pose;
        private Vector3 _origin;

        public float Duration => _fireTime + k_FlightSeconds;

        /// <summary>
        /// Prefabの弾メッシュと発射設定から、当たり判定のない確認用オブジェクトを作成します。
        /// </summary>
        internal ShooterAttackPreview(PreviewRenderUtility preview, GameObject prefab, Transform model, float modelScale)
        {
            _model = model;
            MeshFilter filter = prefab.GetComponent<MeshFilter>();
            MeshRenderer renderer = prefab.GetComponent<MeshRenderer>();
            var settings = new SerializedObject(prefab.GetComponent<ShooterPranaBase>());
            float originalDelay = settings.FindProperty("_scatterDelay").floatValue;
            float scatterTime = Mathf.Max(originalDelay, ShooterAttackTiming.k_MinimumScatterDelay);
            Vector3 projectileSize = prefab.transform.localScale * modelScale;
            _chargeDiameter = projectileSize.y * k_ChargeScale;
            if (settings.FindProperty("_pranamData")?.objectReferenceValue is ShooterPranamData shooter)
            {
                _spreadAngle = Mathf.Max(0.0f, shooter.SpreadAngle);
            }
            float aim = Mathf.Max(0.0f, settings.FindProperty("_aimDuration").floatValue - (scatterTime - originalDelay));
            _fireTime = scatterTime + aim;

            var root = new GameObject("Shooter Preview");
            root.hideFlags = HideFlags.HideAndDontSave;
            preview.AddSingleGO(root);
            _charge = new ShooterChargeVisual(root.transform, filter.sharedMesh, renderer.sharedMaterials,
                root.layer, renderer.renderingLayerMask);
            var random = new System.Random();
            for (int index = 0; index < _projectiles.Length; index++)
            {
                _projectiles[index] = CreateVisual(root.transform, "分割弾", filter.sharedMesh, renderer.sharedMaterials);
                _projectiles[index].localScale = projectileSize;
                _offsets[index] = ShooterVolleyLayout.GetLaunchOffset(index, _chargeDiameter);
                _spreadSamples[index] = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
            }
        }

        /// <summary>
        /// メインかサブの腕を選び、手のひらの下の生成点を計算します。
        /// </summary>
        public void SetHand(bool isMain)
        {
            _pose?.Restore();
            _pose = UnbraArmPose.Create(_model, isMain, false);
            if (_pose == null)
            {
                throw new InvalidOperationException("Shooterのプレビューに必要な腕の骨がありません。");
            }
            _origin = _pose.GetShooterOrigin(_model, _chargeDiameter * 0.5f);
        }

        /// <summary>
        /// 一人称で腕を描画する時間帯かを判定します。
        /// </summary>
        public bool ShowsArm(float seconds)
        {
            return seconds > 0.0f && seconds < _fireTime + ShooterAttackTiming.k_ReturnSeconds;
        }

        /// <summary>
        /// 再生位置の工程名を返します。
        /// </summary>
        public string GetStage(float seconds)
        {
            if (seconds >= _fireTime)
            {
                return ShowsArm(seconds) ? "発射・腕を戻す" : "復帰完了";
            }
            return seconds >= ShooterAttackTiming.k_ChargeStartSeconds ? "手元に集めて充填" : "構え";
        }

        /// <summary>
        /// 構え、充填、一斉発射、復帰を現在の時刻から描画します。
        /// </summary>
        public void Render(float seconds, Vector3 target, Camera camera)
        {
            float weight = seconds < _fireTime
                ? ShooterAttackTiming.ReachWeight(seconds)
                : ShooterAttackTiming.ReturnWeight(seconds - _fireTime);
            Vector3 palm = _pose.ApplyShooter(_model, _origin, _chargeDiameter * 0.5f, weight, camera);
            Vector3 displayedOrigin = camera != null ? palm : _origin;
            if (seconds < _fireTime)
            {
                _charge.Render(seconds, _fireTime, displayedOrigin,
                    camera != null ? camera.transform.rotation : _model.rotation, _chargeDiameter);
            }
            else
            {
                _charge.Hide();
            }

            float flight = Mathf.InverseLerp(_fireTime, Duration, seconds);
            for (int i = 0; i < _projectiles.Length; i++)
            {
                Transform projectile = _projectiles[i];
                projectile.gameObject.SetActive(seconds >= _fireTime && seconds < Duration);
                Vector3 launchPosition = _origin + _offsets[i];
                Vector2 samples = _spreadSamples[i];
                Vector3 flightDisplacement = ShooterVolleyLayout.ApplySpread(
                    target - launchPosition, _spreadAngle, samples.x, samples.y);
                projectile.position = launchPosition + flightDisplacement * flight;
            }
        }

        internal static Transform CreateVisual(Transform parent, string name, Mesh mesh, Material[] materials)
        {
            var instance = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            instance.transform.SetParent(parent, false);
            instance.GetComponent<MeshFilter>().sharedMesh = mesh;
            instance.GetComponent<MeshRenderer>().sharedMaterials = materials;
            instance.SetActive(false);
            return instance.transform;
        }
    }
}
