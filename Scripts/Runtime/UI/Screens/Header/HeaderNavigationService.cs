using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Settings;
using PranaTactics.GameFlow;
using PranaTactics.GameFlow.States;
using PranaTactics.Match.Modes;
using PranaTactics.UI.Screens.PranamProfile;
using PranaTactics.UI.Screens.GamePlayMode;
using PranaTactics.UI.Screens.Formation;

namespace PranaTactics.UI.Screens.Header
{
    /// <summary>
    /// 既存のゲーム開始と画面遷移を実行し、ヘッダーへ現在の状態を提供します。
    /// </summary>
    public sealed class HeaderNavigationService
    {
        private readonly MonoBehaviour _host;
        private readonly Matchmaking _matchmaking;
        private bool _isNavigating;

        /// <summary>
        /// コルーチンの所有者と既存のマッチング処理を接続します。
        /// </summary>
        public HeaderNavigationService(MonoBehaviour host, Matchmaking matchmaking)
        {
            _host = host != null ? host : throw new ArgumentNullException(nameof(host));
            _matchmaking = matchmaking;
        }

        /// <summary>
        /// Unityや既存サービスから取得した状態をPresenterへ渡します。
        /// </summary>
        public HeaderState ReadState()
        {
            bool matching = _matchmaking != null && (_matchmaking.IsReady || _matchmaking.IsMatching);
            bool isSolo = PlayModeSelection.IsSoloPlay;
            bool hasFlow = GameFlowManager.Instance != null;
            bool canPlay = hasFlow && _matchmaking != null && (isSolo || _matchmaking.CanToggleMatching);
            return new HeaderState(SceneManager.GetActiveScene().name, matching,
                (LobbyUIManager.Instance != null && LobbyUIManager.Instance.IsMatchmaking) || matching,
                canPlay, hasFlow, isSolo, GameBuildSettings.IsSoloOnly,
                SettingsUIManager.Instance != null && SettingsUIManager.Instance.IsOpen,
                UiSceneNavigation.IsChanging || PranamProfileNavigation.IsLoading || SoloFormationNavigation.IsLoading, _isNavigating);
        }

        /// <summary>
        /// 画面遷移または設定表示を開始します。
        /// </summary>
        public void Navigate(HeaderDestination destination)
        {
            if (_host == null)
            {
                return;
            }

            if (destination == HeaderDestination.Settings)
            {
                OpenSettings();
                return;
            }

            if (destination == HeaderDestination.Formation)
            {
                SoloFormationNavigation.Open(SceneManager.GetActiveScene().name);
                return;
            }

            if (destination == HeaderDestination.Play && SceneManager.GetActiveScene().name == "LobbyScene")
            {
                StartSelectedGame();
                return;
            }

            _host.StartCoroutine(ChangeScreen(destination));
        }

        /// <summary>
        /// ソロせん滅はステージ選択へ進み、マルチは既存のマッチング操作を実行します。
        /// </summary>
        private void StartSelectedGame()
        {
            if (PlayModeSelection.IsSoloPlay)
            {
                _isNavigating = true;
                try
                {
                    GameFlowManager.Instance.ClearSoloStageSelection();
                    GameState nextState = GameFlowManager.Instance.GameModeId == GameModeRegistry.k_DefaultModeId
                        ? new SoloStageSelectState()
                        : new GameplayState();
                    GameFlowManager.Instance.ChangeState(nextState);
                }
                catch (Exception exception)
                {
                    _isNavigating = false;
                    Debug.LogException(exception);
                }

                return;
            }

            if (!_matchmaking.IsMatching && !_matchmaking.IsReady && !PlayModeSelection.CanPlayOnline)
            {
                LobbyConnectionWarning.Show(_host.transform);
                PlayModeSelection.TryReconnect();
                return;
            }

            _matchmaking.ToggleMatching();
        }

        /// <summary>
        /// 設定シーンの読み込みを待って既存メニューを開きます。
        /// </summary>
        private async void OpenSettings()
        {
            _isNavigating = true;
            try
            {
                await SettingsUiBootstrap.EnsureLoadedAsync();
                if (_host != null && HeaderPresenter.IsSupportedScene(SceneManager.GetActiveScene().name))
                {
                    SettingsUIManager.Instance.Open();
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            finally
            {
                _isNavigating = false;
            }
        }

        /// <summary>
        /// 上に重ねた兵装画面から順に閉じ、既存ロビーとユニット選択を再利用します。
        /// </summary>
        private IEnumerator ChangeScreen(HeaderDestination destination)
        {
            _isNavigating = true;
            try
            {
                string target = destination == HeaderDestination.Unit ? "CharacterProfile" :
                    destination == HeaderDestination.Pranam ? "PranamProfile" :
                    destination == HeaderDestination.Mode ? "GamePlayModeUI" : "LobbyScene";
                if (SceneManager.GetActiveScene().name == target && destination != HeaderDestination.Training)
                {
                    yield break;
                }

                if (target == "LobbyScene" && PlayModeSelection.IsSoloPlay)
                {
                    yield return LobbyPortraitPlayback.WaitForFirstFrames();
                }

                Scene formation = SceneManager.GetSceneByName("SoloFormationScene");
                if (formation.IsValid() && formation.isLoaded)
                {
                    Scene previous = SceneManager.GetSceneByName(SoloFormationNavigation.ReturnSceneName);
                    if (previous.IsValid() && previous.isLoaded)
                    {
                        UiSceneNavigation.Activate(previous);
                    }

                    yield return UnloadIfLoaded("SoloFormationScene");
                    if (SoloFormationNavigation.ReturnSceneName == "SoloStageSelectScene")
                    {
                        Scene lobby = SceneManager.GetSceneByName("LobbyScene");
                        if (!lobby.isLoaded)
                        {
                            yield return UiSceneNavigation.LoadAdditive("LobbyScene");
                            lobby = SceneManager.GetSceneByName("LobbyScene");
                        }

                        if (lobby.IsValid() && lobby.isLoaded)
                        {
                            UiSceneNavigation.Activate(lobby);
                        }
                    }

                    yield return UnloadIfLoaded("SoloStageSelectScene");
                }

                if (target != "GamePlayModeUI")
                {
                    GamePlayModeView mode = UnityEngine.Object.FindAnyObjectByType<GamePlayModeView>();
                    if (mode != null)
                    {
                        Scene previous = SceneManager.GetSceneByName(mode.ReturnSceneName);
                        if (previous.IsValid() && previous.isLoaded)
                        {
                            UiSceneNavigation.Activate(previous);
                        }
                    }

                    yield return UnloadIfLoaded("GamePlayModeUI");
                }

                if (target != "PranamProfile" && target != "GamePlayModeUI")
                {
                    yield return UnloadIfLoaded("PranamProfile");
                }

                if (target == "LobbyScene")
                {
                    yield return UnloadIfLoaded("CharacterProfile");
                }

                Scene scene = SceneManager.GetSceneByName(target);
                if (!scene.isLoaded)
                {
                    if (target == "PranamProfile")
                    {
                        PranamProfileNavigation.PrepareRequest(null, SceneManager.GetActiveScene().name);
                    }

                    yield return UiSceneNavigation.LoadAdditive(target);
                    scene = SceneManager.GetSceneByName(target);
                }

                if (scene.IsValid() && scene.isLoaded)
                {
                    UiSceneNavigation.Activate(scene);
                }

                if (destination == HeaderDestination.Training && GameFlowManager.Instance != null)
                {
                    GameFlowManager.Instance.ChangeState(new SettingsState());
                }
            }
            finally
            {
                _isNavigating = false;
            }
        }

        /// <summary>
        /// シーン破棄による入力復元が完了するまで待機します。
        /// </summary>
        private static IEnumerator UnloadIfLoaded(string name)
        {
            Scene scene = SceneManager.GetSceneByName(name);
            if (scene.IsValid() && scene.isLoaded)
            {
                yield return UiSceneNavigation.Unload(scene);
            }
        }
    }
}
