using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// 自分が敵から被弾したとき、画面の縁に赤いグラデーションを表示します。
    /// </summary>
    public sealed class DamageVignetteView : MaskableGraphic
    {
        [SerializeField]
        private DamageVignetteProfile _profile;

        private DamageVignettePresenter _presenter;

        /// <summary>
        /// 描画を開始し、Presenterへ通知の接続を依頼します。
        /// </summary>
        protected override void OnEnable()
        {
            base.OnEnable();
            raycastTarget = false;
            _presenter ??= new DamageVignettePresenter(() => _profile, () => Time.unscaledTime, SetVerticesDirty);
            _presenter.Connect();
        }

        /// <summary>
        /// 描画を終了し、Presenterが所有する購読を解除します。
        /// </summary>
        protected override void OnDisable()
        {
            _presenter?.Dispose();
            base.OnDisable();
        }

        /// <summary>
        /// ポーズ中でも描画用の時間をPresenterへ渡します。
        /// </summary>
        private void Update()
        {
            _presenter?.Refresh(Time.unscaledTime);
        }

        /// <summary>
        /// 中央を透明に保ち、画面端から内側へ薄くなる四辺の帯を描画します。
        /// </summary>
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();

            if (_profile == null || (_presenter?.Intensity ?? 0.0f) <= 0f)
            {
                return;
            }

            Rect rect = rectTransform.rect;
            const int k_RingCount = 8;

            for (int ring = 0; ring < k_RingCount; ring++)
            {
                float outerRatio = (float)ring / k_RingCount;
                float innerRatio = (float)(ring + 1) / k_RingCount;

                for (int side = 0; side < 4; side++)
                {
                    int start = vertices.currentVertCount;

                    AddCorner(vertices, rect, side, outerRatio);
                    AddCorner(vertices, rect, (side + 1) % 4, outerRatio);
                    AddCorner(vertices, rect, (side + 1) % 4, innerRatio);
                    AddCorner(vertices, rect, side, innerRatio);
                    vertices.AddTriangle(start, start + 1, start + 2);
                    vertices.AddTriangle(start, start + 2, start + 3);
                }
            }
        }

        /// <summary>
        /// 画面端からの距離に応じた位置と透明度で頂点を追加します。
        /// </summary>
        private void AddCorner(VertexHelper vertices, Rect rect, int corner, float ratio)
        {
            float inset = Mathf.Min(rect.width, rect.height) * _profile.EdgeWidth * ratio;
            float x = corner == 0 || corner == 3 ? rect.xMin + inset : rect.xMax - inset;
            float y = corner < 2 ? rect.yMin + inset : rect.yMax - inset;
            Color tint = _profile.Color;

            tint.a *= _presenter.Intensity * (1f - ratio) * (1f - ratio);
            vertices.AddVert(new Vector3(x, y, 0f), tint, Vector2.zero);
        }
    }
}
