using TMPro;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.UI.Screens.GamePlayMode;

namespace PranaTactics.UI.Screens.Header
{
    /// <summary>
    /// 共通ヘッダーの表示参照と入力通知を画面Prefabのルートに保持します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HeaderNavigationView : MonoBehaviour
    {
        [SerializeField]
        private Canvas _canvas;

        [SerializeField]
        private GameObject[] _selectionMarkers;

        [SerializeField]
        private TMP_Text _playLabel;

        [SerializeField]
        private Matchmaking _matchmaking;

        [SerializeField]
        private Graphic _playBackground;

        /// <summary>
        /// ソロ専用時に非表示にするモード選択ボタンです。
        /// </summary>
        [SerializeField]
        private GameObject _modeButton;

        private Color _idlePlayColor;

        private Color _idlePlayTextColor;

        private HeaderPresenter _presenter;

        /// <summary>
        /// 既存の入力と画面管理を接続し、初期の表示色を保存します。
        /// </summary>
        private void Awake()
        {
            UiInputServices.EnsureInitialized();
            var navigation = new HeaderNavigationService(this, _matchmaking);
            _presenter = new HeaderPresenter(navigation.ReadState, navigation.Navigate);
            _idlePlayColor = _playBackground.color;
            _idlePlayTextColor = _playLabel.color;
            ApplyPresentation();
        }

        /// <summary>
        /// Presenterが判断した表示を反映します。
        /// </summary>
        private void Update()
        {
            ApplyPresentation();
        }

        /// <summary>
        /// 色と選択表示を更新し、既存ホバーの透明度は維持します。
        /// </summary>
        private void ApplyPresentation()
        {
            HeaderPresentation presentation = _presenter.Present();
            _canvas.enabled = presentation.IsVisible;
            _playLabel.text = presentation.PlayLabel;
            ApplyPlayColor(_playBackground, presentation.IsMatching ? Color.black : _idlePlayColor);
            bool useWhitePlayLabel = presentation.IsMatching ||
                (presentation.PlayLabel == "PLAY" && PlayModeSelection.IsSoloPlay);
            ApplyPlayColor(_playLabel, useWhitePlayLabel ? Color.white : _idlePlayTextColor);
            if (_modeButton != null)
            {
                _modeButton.SetActive(presentation.ShowMode);
            }

            for (int index = 0; index < _selectionMarkers.Length; index++)
            {
                if (_selectionMarkers[index] != null)
                {
                    _selectionMarkers[index].SetActive(index == presentation.SelectedMarker);
                }
            }
        }

        /// <summary>
        /// 既存ホバー処理の透明度を保ち、描画色だけを変更します。
        /// </summary>
        private static void ApplyPlayColor(Graphic graphic, Color color)
        {
            color.a = graphic.color.a;
            graphic.color = color;
        }

        /// <summary>
        /// 既存クリック処理へ操作可否を返します。
        /// </summary>
        public bool CanNavigate(HeaderDestination destination)
        {
            return _presenter != null && _presenter.CanNavigate(destination, _canvas.enabled);
        }

        /// <summary>
        /// 受け取った入力をPresenterへ通知します。
        /// </summary>
        public void Navigate(HeaderDestination destination)
        {
            _presenter?.Navigate(destination, _canvas.enabled);
        }
    }
}
