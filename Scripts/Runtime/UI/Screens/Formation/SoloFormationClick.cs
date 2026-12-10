using UnityEngine;

using PranaTactics.UI.Interaction;

namespace PranaTactics.UI.Screens.Formation
{
    public enum SoloFormationAction
    {
        Preset,
        Member,
        Character,
        Role,
        Promote,
        ReturnToStageSelect
    }

    /// <summary>
    /// 編成操作を既存のクリック・ホバー状態機械へ接続します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoloFormationClick : RepeatClickBehaviorBase, IClickableCondition
    {
        [SerializeField]
        private SoloFormationView _view;
        [SerializeField]
        private SoloFormationAction _action;
        [SerializeField]
        private int _index;

        /// <summary>
        /// 選択済み、設定表示中と画面切り替え中の入力を制限します。
        /// </summary>
        public bool CanClick()
        {
            return _view != null && _view.CanExecute(_action, _index);
        }

        /// <summary>
        /// 許可された操作だけを編成画面へ渡します。
        /// </summary>
        protected override void OnClickEnter()
        {
            if (CanClick())
            {
                _view.Execute(_action, _index);
            }
        }
    }
}
