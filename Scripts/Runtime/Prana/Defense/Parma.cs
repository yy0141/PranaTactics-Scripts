using UnityEngine;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 標準的な防御シールドとして生成されるプラーナです。
    /// </summary>
    /// <remarks>
    /// 防御力の初期化、寿命管理、ダメージ処理、
    /// 破壊効果音およびネットワーク破棄処理は、
    /// <see cref="ShieldPranaBase"/>の実装を使用します。
    /// </remarks>
    public sealed class Parma : ShieldPranaBase
    {
        /// <summary>
        /// 六角形の対辺間の幅でユニットを覆うよう、表示と命中判定を一緒に拡縮します。
        /// </summary>
        protected override void OnShieldInitialized()
        {
            if (!TryGetOwnerBodyRadius(out float bodyRadius))
            {
                return;
            }

            MeshCollider shield = GetComponentInChildren<MeshCollider>();
            if (shield == null || shield.sharedMesh == null)
            {
                return;
            }

            Vector3 meshSize = shield.sharedMesh.bounds.size;
            Transform meshTransform = shield.transform;
            float faceWidth = Mathf.Min(
                meshTransform.TransformVector(Vector3.right * meshSize.x).magnitude,
                meshTransform.TransformVector(Vector3.forward * meshSize.z).magnitude);
            if (faceWidth > 0.0f)
            {
                float targetWidth = 2.0f * bodyRadius * k_BodyClearanceMultiplier;
                transform.localScale *= targetWidth / faceWidth;
            }
        }
    }
}
