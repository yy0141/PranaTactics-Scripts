using System;
using UnityEngine;

namespace PranaTactics.UI.Interaction
{
    /// <summary>
    /// 既存のマウスオーバー状態機械から、キャラタイル全体の透明度を変更します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterRosterIconHover : MouseOverBehaviorBase
    {
        /// <summary>
        /// カーソルが重なっている間のタイル全体の透明度です。
        /// </summary>
        private const float k_HoverAlpha = 0.65f;

        /// <summary>
        /// 色設定を変更せずに反応を表示する対象と操作許可です。
        /// </summary>
        private CanvasGroup _target;
        private Func<bool> _canHover;
        private UIManager _uiManager;

        /// <summary>
        /// この表示枠のキャラクターが現在選択されているかどうかです。
        /// </summary>
        private bool _isSelected;

        /// <summary>
        /// ドラッグや選択確定とは独立したマウスオーバー領域を登録します。
        /// </summary>
        public void Initialize(CanvasGroup target, Func<bool> canHover)
        {
            _target = target != null ? target : throw new ArgumentNullException(nameof(target));
            _canHover = canHover ?? throw new ArgumentNullException(nameof(canHover));
            gameObject.tag = "UI";
            _uiManager = UIManager.Instance;
            if (_uiManager != null)
            {
                _uiManager.RegisterUIGroup(gameObject, gameObject.scene.name + " CharacterHover");
            }
        }

        /// <summary>
        /// 選択中はホバーを抑止し、既に適用されている透明度も復元します。
        /// </summary>
        public void SetSelected(bool isSelected)
        {
            if (_isSelected == isSelected)
            {
                return;
            }

            _isSelected = isSelected;
            if (_isSelected || !IsMouseOver)
            {
                OnMouseOverExit();
            }
            else
            {
                ApplyHover();
            }
        }

        /// <summary>
        /// ポインターがタイルに入ったときの表示を適用します。
        /// </summary>
        protected override void OnMouseOverEnter()
        {
            ApplyHover();
        }

        /// <summary>
        /// ドラッグ開始や設定画面の表示でホバー効果を解除します。
        /// </summary>
        protected override void OnMouseOverUpdate()
        {
            ApplyHover();
        }

        /// <summary>
        /// ポインターが外れたときと非表示になったときに透明度を復元します。
        /// </summary>
        protected override void OnMouseOverExit()
        {
            if (_target != null)
            {
                _target.alpha = 1.0f;
            }
        }

        /// <summary>
        /// タイルの背景、枠線、画像の色を保ったまま透明度を変更します。
        /// </summary>
        private void ApplyHover()
        {
            if (_target != null)
            {
                _target.alpha = !_isSelected && _canHover != null && _canHover() ? k_HoverAlpha : 1.0f;
            }
        }

        /// <summary>
        /// 画面終了時にホバー領域の登録を解除します。
        /// </summary>
        private void OnDestroy()
        {
            OnMouseOverExit();
            if (_uiManager != null)
            {
                _uiManager.UnregisterUI(gameObject);
            }
        }
    }
}
