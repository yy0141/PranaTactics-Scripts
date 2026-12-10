using System;

namespace PranaTactics.UI.Screens.Header
{
    public readonly struct HeaderState
    {
        public string SceneName { get; }
        public bool IsMatchingForDisplay { get; }
        public bool IsMatching { get; }
        public bool CanPlay { get; }
        public bool CanTrain { get; }
        public bool IsSoloPlay { get; }
        public bool IsSoloOnly { get; }
        public bool IsModalOpen { get; }
        public bool IsLoading { get; }
        public bool IsNavigating { get; }

        public HeaderState(string sceneName, bool isMatchingForDisplay, bool isMatching, bool canPlay,
            bool canTrain, bool isSoloPlay, bool isSoloOnly, bool isModalOpen, bool isLoading, bool isNavigating)
        {
            SceneName = sceneName;
            IsMatchingForDisplay = isMatchingForDisplay;
            IsMatching = isMatching;
            CanPlay = canPlay;
            CanTrain = canTrain;
            IsSoloPlay = isSoloPlay;
            IsSoloOnly = isSoloOnly;
            IsModalOpen = isModalOpen;
            IsLoading = isLoading;
            IsNavigating = isNavigating;
        }
    }

    public readonly struct HeaderPresentation
    {
        public bool IsVisible { get; }
        public bool IsMatching { get; }
        public bool ShowMode { get; }
        public string PlayLabel { get; }
        public int SelectedMarker { get; }

        public HeaderPresentation(bool isVisible, bool isMatching, bool showMode, string playLabel, int selectedMarker)
        {
            IsVisible = isVisible;
            IsMatching = isMatching;
            ShowMode = showMode;
            PlayLabel = playLabel;
            SelectedMarker = selectedMarker;
        }
    }

    /// <summary>
    /// ヘッダーの表示判断と操作条件を、Unityの描画コンポーネントから分離します。
    /// </summary>
    public sealed class HeaderPresenter
    {
        private readonly Func<HeaderState> _readState;
        private readonly Action<HeaderDestination> _navigate;

        /// <summary>
        /// 状態の取得元と既存の画面操作を受け取ります。
        /// </summary>
        public HeaderPresenter(Func<HeaderState> readState, Action<HeaderDestination> navigate)
        {
            _readState = readState ?? throw new ArgumentNullException(nameof(readState));
            _navigate = navigate ?? throw new ArgumentNullException(nameof(navigate));
        }

        /// <summary>
        /// 現在の画面とマッチング状態を表示データへ変換します。
        /// </summary>
        public HeaderPresentation Present()
        {
            HeaderState state = _readState();
            bool matching = state.SceneName == "LobbyScene" && state.IsMatchingForDisplay;
            int marker = state.SceneName switch
            {
                "CharacterProfile" => 1,
                "PranamProfile" => 2,
                "GamePlayModeUI" => 5,
                "SoloFormationScene" => 6,
                _ => -1
            };
            string label = state.SceneName != "LobbyScene" ? "HOME" : matching ? "PLAY　×" : "PLAY";
            return new HeaderPresentation(IsSupportedScene(state.SceneName), matching, !state.IsSoloOnly, label, marker);
        }

        /// <summary>
        /// 設定・遷移・マッチング状態に基づき、操作可能な遷移を判定します。
        /// </summary>
        public bool CanNavigate(HeaderDestination destination, bool isVisible)
        {
            HeaderState state = _readState();
            bool isLobbyPlay = destination == HeaderDestination.Play && state.SceneName == "LobbyScene";
            return (destination != HeaderDestination.Mode || !state.IsSoloOnly) &&
                (destination != HeaderDestination.Formation || (state.IsSoloPlay && state.SceneName != "SoloFormationScene")) &&
                !state.IsNavigating && !state.IsLoading && isVisible && IsSupportedScene(state.SceneName) &&
                !state.IsModalOpen && (!state.IsMatching || isLobbyPlay) &&
                (!isLobbyPlay || state.CanPlay) && (destination != HeaderDestination.Training || state.CanTrain);
        }

        /// <summary>
        /// 表示から受け取った操作を、条件確認後に画面管理サービスへ渡します。
        /// </summary>
        public void Navigate(HeaderDestination destination, bool isVisible)
        {
            if (CanNavigate(destination, isVisible))
            {
                _navigate(destination);
            }
        }

        /// <summary>
        /// 共通ヘッダーを使用する画面を判定します。
        /// </summary>
        public static bool IsSupportedScene(string sceneName)
        {
            return sceneName == "LobbyScene" || sceneName == "CharacterProfile" || sceneName == "PranamProfile" ||
                sceneName == "GamePlayModeUI" || sceneName == "SoloFormationScene";
        }
    }
}
