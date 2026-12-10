using System;
using UnityEngine;

using PranaTactics.Unit;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// キャラクター選択UIManagerに共通する
    /// 選択状態とアイコン表示を管理する基底クラスです。
    /// </summary>
    [DisallowMultipleComponent]
    public abstract class CharacterSelectUIManagerBase :
        MonoBehaviour
    {
        public static CharacterSelectUIManagerBase ActiveInstance
        {
            get;
            private set;
        }

        protected bool IsPrimaryInstance
        {
            get;
            private set;
        }

        /// <summary>
        /// 現在選択表示になっているキャラクターアイコンです。
        /// </summary>
        private CharacterSelectIcon _currentIcon;

        private readonly CharacterSelectionPresenter _presenter = new();

        public bool IsCharacterSelected => _presenter.IsSelected;
        public bool IsReadySelectionLocked => _presenter.IsReady;
        public bool CanSelectCharacter => _presenter.CanSelect;
        public virtual bool CanStartGame => _presenter.IsSelected;

        public event Action<bool> CharacterSelectionStateChanged
        {
            add => _presenter.SelectionChanged += value;
            remove => _presenter.SelectionChanged -= value;
        }

        public event Action<bool> ReadyStateChanged
        {
            add => _presenter.ReadyChanged += value;
            remove => _presenter.ReadyChanged -= value;
        }

        /// <summary>
        /// 現在有効なUIManagerとして登録します。
        /// </summary>
        protected virtual void Awake()
        {
            if (ActiveInstance != null &&
                ActiveInstance != this)
            {
                Debug.LogWarning(
                    $"{GetType().Name}が複数存在するため、" +
                    $"{gameObject.name}を破棄します。",
                    this);

                Destroy(
                    gameObject);

                return;
            }

            ActiveInstance =
                this;

            IsPrimaryInstance =
                true;
        }

        /// <summary>
        /// 有効なUIManagerへの参照を解除します。
        /// </summary>
        protected virtual void OnDestroy()
        {
            if (ActiveInstance == this)
            {
                ActiveInstance =
                    null;
            }

            IsPrimaryInstance =
                false;
        }

        /// <summary>
        /// 指定されたアイコンに対応するキャラクターを選択します。
        /// </summary>
        /// <param name="icon">
        /// 選択されたキャラクターアイコンです。
        /// </param>
        /// <param name="characterData">
        /// 選択するキャラクターデータです。
        /// </param>
        /// <returns>
        /// 選択に成功した場合は<c>true</c>です。
        /// </returns>
        public bool TrySelectCharacter(
            CharacterSelectIcon icon,
            UnitParams characterData)
        {
            if (icon == null)
            {
                Debug.LogWarning(
                    $"{GetType().Name}: " +
                    "キャラクターアイコンがnullです。",
                    this);

                return false;
            }

            if (characterData == null)
            {
                Debug.LogWarning(
                    $"{GetType().Name}: " +
                    "キャラクターデータがnullです。",
                    this);

                return false;
            }

            if (!CanSelectCharacter)
            {
                Debug.LogWarning(
                    $"{GetType().Name}: " +
                    "Ready確定後のため、" +
                    "キャラクターを変更できません。",
                    this);

                return false;
            }

            if (!TryApplyCharacterSelection(
                    characterData))
            {
                return false;
            }

            SetCharacterSelected(
                true);

            Select(
                icon);

            return true;
        }

        /// <summary>
        /// 派生クラス固有の方法で
        /// キャラクター選択を反映します。
        /// </summary>
        /// <param name="characterData">
        /// 選択するキャラクターデータです。
        /// </param>
        /// <returns>
        /// 選択情報を反映できた場合は<c>true</c>です。
        /// </returns>
        protected abstract bool TryApplyCharacterSelection(
            UnitParams characterData);

        /// <summary>
        /// キャラクター選択済み状態を設定します。
        /// </summary>
        /// <param name="isSelected">
        /// 選択済みにする場合は<c>true</c>です。
        /// </param>
        public void SetCharacterSelected(
            bool isSelected)
        {
            _presenter.SetSelected(isSelected);
        }

        /// <summary>
        /// Ready確定による選択ロック状態を設定します。
        /// </summary>
        /// <param name="isLocked">
        /// 選択をロックする場合は<c>true</c>です。
        /// </param>
        public void SetReadySelectionLocked(
            bool isLocked)
        {
            if (!_presenter.SetReady(isLocked, CanStartGame))
            {
                Debug.LogWarning($"{GetType().Name}: キャラクターが選択されていないため、Ready状態にできません。", this);
            }
        }

        /// <summary>
        /// 指定されたキャラクターアイコンを
        /// 選択表示へ変更します。
        /// </summary>
        /// <param name="icon">
        /// 選択するキャラクターアイコンです。
        /// </param>
        public void Select(
            CharacterSelectIcon icon)
        {
            if (icon == null)
            {
                return;
            }

            if (_currentIcon ==
                icon)
            {
                icon.ForceSelect();

                return;
            }

            _currentIcon?.ForceDeselect();

            _currentIcon =
                icon;

            _currentIcon.ForceSelect();
        }

        /// <summary>
        /// 現在のキャラクター選択を解除します。
        /// </summary>
        public void ClearSelection()
        {
            if (_presenter.IsReady)
            {
                Debug.LogWarning(
                    $"{GetType().Name}: " +
                    "Ready確定後のため、" +
                    "キャラクター選択を解除できません。",
                    this);

                return;
            }

            _currentIcon?.ForceDeselect();

            _currentIcon =
                null;

            OnSelectionCleared();

            SetCharacterSelected(
                false);
        }

        /// <summary>
        /// キャラクター選択解除時の
        /// 派生クラス固有処理を実行します。
        /// </summary>
        protected virtual void OnSelectionCleared()
        {
        }

        /// <summary>
        /// 現在のキャラクター選択を解除します。
        /// </summary>
        public void Clear()
        {
            ClearSelection();
        }

    }
}
