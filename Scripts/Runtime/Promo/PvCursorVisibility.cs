#if UNITY_EDITOR || PV_CAPTURE
using UnityEngine;

namespace PranaTactics.Promo
{
    /// <summary>
    /// PVシーンの撮影中だけF8でカーソル表示を切り替え、終了時に元の状態へ戻します。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(32000)]
    public sealed class PvCursorVisibility : MonoBehaviour
    {
        private bool _isVisible;
        private bool _originalVisible;
        private CursorLockMode _originalLockState;

        /// <summary>
        /// 撮影開始前のカーソル状態を保存します。
        /// </summary>
        private void Awake()
        {
            _originalVisible = Cursor.visible;
            _originalLockState = Cursor.lockState;
        }

        /// <summary>
        /// 撮影モードに応じた初期表示を設定します。
        /// </summary>
        public void Initialize(bool isVisible)
        {
            _isVisible = isVisible;
        }

        /// <summary>
        /// 一時停止中もカーソルの表示を切り替えます。
        /// </summary>
        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                _isVisible = !_isVisible;
            }
        }

        /// <summary>
        /// 他のUI更新後に撮影用の表示状態を適用します。
        /// </summary>
        private void LateUpdate()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = _isVisible;
        }

        /// <summary>
        /// 撮影シーンから離れる際にカーソル状態を復元します。
        /// </summary>
        private void OnDisable()
        {
            Cursor.lockState = _originalLockState;
            Cursor.visible = _originalVisible;
        }
    }
}
#endif
