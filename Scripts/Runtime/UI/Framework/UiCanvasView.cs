using UnityEngine;

namespace PranaTactics.UI
{
    /// <summary>
    /// 画面固有の操作を持たないUIのCanvas参照と表示を担当します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas))]
    public sealed class UiCanvasView : MonoBehaviour
    {
        [SerializeField]
        private Canvas _canvas;

        /// <summary>
        /// 描画状態だけを変更し、シーンやゲームデータの操作を行いません。
        /// </summary>
        public void SetVisible(bool visible)
        {
            if (_canvas != null)
            {
                _canvas.enabled = visible;
            }
        }
    }
}
