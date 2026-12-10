using System;
using UnityEngine;

using PranaTactics.Unit;

namespace PranaTactics.UI.Interaction
{
    /// <summary>
    /// 既存のUI状態機械からロール絞り込みのクリックを受け取ります。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterRoleFilterClick : RepeatClickBehaviorBase, IClickableCondition
    {
        /// <summary>
        /// 操作先の一覧と、このタイルが表すロールです。
        /// </summary>
        private CharacterRosterCarousel _carousel;
        private UnitParams.CharacterType? _role;

        /// <summary>
        /// 所有画面の入力許可と、登録先のUI管理です。
        /// </summary>
        private Func<bool> _canInteract;
        private UIManager _uiManager;

        /// <summary>
        /// 操作先を設定し、既存のUIグループへ登録します。
        /// </summary>
        public void Initialize(CharacterRosterCarousel carousel, UnitParams.CharacterType? role, Func<bool> canInteract)
        {
            _carousel = carousel != null ? carousel : throw new ArgumentNullException(nameof(carousel));
            _role = role;
            _canInteract = canInteract ?? throw new ArgumentNullException(nameof(canInteract));
            gameObject.tag = "UI";
            _uiManager = UIManager.Instance;
            if (_uiManager != null)
            {
                _uiManager.RegisterUIGroup(gameObject, gameObject.scene.name + " RoleFilters");
            }

            RefreshClickableConditionCache();
        }

        /// <summary>
        /// 設定画面、選択確定中や一覧の非表示中は操作を拒否します。
        /// </summary>
        public bool CanClick()
        {
            return _carousel != null && _carousel.isActiveAndEnabled && Application.isFocused &&
                _canInteract != null && _canInteract();
        }

        /// <summary>
        /// クリックされたロールの一覧を表示します。
        /// </summary>
        protected override void OnClickEnter()
        {
            if (CanClick())
            {
                _carousel.SetRoleFilter(_role);
            }
        }

        /// <summary>
        /// 画面終了時に自身のUI登録を解除します。
        /// </summary>
        private void OnDestroy()
        {
            if (_uiManager != null)
            {
                _uiManager.UnregisterUI(gameObject);
            }
        }
    }
}
