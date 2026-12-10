using PranaTactics.Match.Solo.Formation;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// 編成の編集状態と操作を管理し、表示に必要な既存サービスのデータを提供します。
    /// </summary>
    public sealed class SoloFormationPresenter
    {
        private readonly bool _isLobby;

        public int SelectedMember { get; private set; }
        public int RoleFilter { get; private set; }
        public SoloFormationBook Book => SoloFormationService.Book;
        public SoloFormationCatalog Catalog => SoloFormationService.Catalog;

        /// <summary>
        /// ロビーと編成編集で共通の表示状態を作成します。
        /// </summary>
        public SoloFormationPresenter(bool isLobby, int selectedMember)
        {
            _isLobby = isLobby;
            Resume(selectedMember);
        }

        /// <summary>
        /// ロールの絞り込みを維持し、遷移元が指定した編集枠を復元します。
        /// </summary>
        public void Resume(int selectedMember)
        {
            SelectedMember = selectedMember >= 0 && selectedMember < SoloFormationBook.k_MemberCount
                ? selectedMember : 0;
        }

        /// <summary>
        /// 保存処理の通知を画面の有効期間に接続します。
        /// </summary>
        public UiSubscription CreateSubscription(System.Action changed)
        {
            return new UiSubscription(handler => SoloFormationService.Changed += handler,
                handler => SoloFormationService.Changed -= handler, changed);
        }

        /// <summary>
        /// 重複登録と選択済み項目への操作を防ぎます。
        /// </summary>
        public bool CanExecute(SoloFormationAction action, int index)
        {
            switch (action)
            {
                case SoloFormationAction.Preset:
                    return index >= 0 && index < SoloFormationBook.k_PresetCount && index != Book.SelectedPreset;
                case SoloFormationAction.Member:
                    return index >= 0 && index < SoloFormationBook.k_MemberCount && (_isLobby || index != SelectedMember);
                case SoloFormationAction.Character:
                    return index >= 0 && index < Catalog.Characters.Count && !HasMember(Catalog.Characters[index].UnitName);
                case SoloFormationAction.Role:
                    return index >= 0 && index <= 6 && index != RoleFilter;
                case SoloFormationAction.Promote:
                    return !_isLobby && index > 0 && index < SoloFormationBook.k_MemberCount;
                case SoloFormationAction.ReturnToStageSelect:
                    return !_isLobby && SoloFormationNavigation.CanReturnToStageSelect;
                default:
                    return false;
            }
        }

        /// <summary>
        /// 入力通知を既存の保存・遷移サービスへ渡します。
        /// </summary>
        public void Execute(SoloFormationAction action, int index)
        {
            if (!CanExecute(action, index))
            {
                return;
            }

            switch (action)
            {
                case SoloFormationAction.Preset:
                    SoloFormationService.SelectPreset(index);
                    break;
                case SoloFormationAction.Member:
                    if (_isLobby)
                    {
                        SoloFormationNavigation.Open("LobbyScene", index);
                    }
                    else
                    {
                        SelectedMember = index;
                    }
                    break;
                case SoloFormationAction.Character:
                    SoloFormationService.SetMember(SelectedMember, Catalog.Characters[index].UnitName);
                    break;
                case SoloFormationAction.Promote:
                    SelectedMember = index;
                    TrySwapMembers(index, 0);
                    break;
                case SoloFormationAction.Role:
                    RoleFilter = index;
                    break;
                case SoloFormationAction.ReturnToStageSelect:
                    SoloFormationNavigation.ReturnToStageSelect();
                    break;
            }
        }

        /// <summary>
        /// キャラクターの移動先へ編集対象を追従させて保存します。
        /// </summary>
        public bool TrySwapMembers(int source, int target)
        {
            if (_isLobby || source < 0 || source >= SoloFormationBook.k_MemberCount ||
                target < 0 || target >= SoloFormationBook.k_MemberCount || source == target)
            {
                return false;
            }

            if (SelectedMember == source)
            {
                SelectedMember = target;
            }
            else if (SelectedMember == target)
            {
                SelectedMember = source;
            }

            SoloFormationService.SwapMembers(source, target);
            return true;
        }

        /// <summary>
        /// 現在の保存枠にキャラクターが登録されているか確認します。
        /// </summary>
        public bool HasMember(string character)
        {
            foreach (string member in Book.Members)
            {
                if (member == character)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
