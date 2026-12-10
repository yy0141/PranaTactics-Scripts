using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Networking;
using PranaTactics.UI.Screens.Formation;
using PranaTactics.UI.Screens.GamePlayMode;

namespace PranaTactics.GameFlow.States
{
    /// <summary>
    /// ロビーの読み込みとカーソルの表示を管理します。
    /// </summary>
    public sealed class LobbyState : GameState
    {
        private const string k_LobbySceneName = "LobbyScene";

        /// <summary>
        /// シーン読み込みより先に開始したロビーカード動画の準備です。
        /// </summary>
        private LobbyPortraitPlayback _portraitPlayback;

        /// <summary>
        /// ゲームの時間倍率に依存しない動画の準備期限です。
        /// </summary>
        private float _videoWaitDeadline;

        /// <summary>
        /// シーン読み込みをまだ要求していない状態です。
        /// </summary>
        private bool _isWaitingForVideos;

        private bool _isLeaving;

        /// <summary>
        /// 動画の先頭フレームを準備してからロビーの読み込みを要求します。
        /// </summary>
        public override void Enter()
        {
            _isLeaving = false;
            _isWaitingForVideos = false;
            SceneManager.sceneLoaded += OnSceneLoaded;

            if (SceneManager.GetActiveScene().name == k_LobbySceneName)
            {
                OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
                return;
            }

            _portraitPlayback = LobbyPortraitPlayback.BeginSession();
            if (PlayModeSelection.IsSoloPlay && !_portraitPlayback.IsSettled)
            {
                _videoWaitDeadline = Time.realtimeSinceStartup + LobbyPortraitPlayback.k_MaximumPreparationSeconds;
                _isWaitingForVideos = true;
                return;
            }

            NetworkSceneLoader.LoadScene(k_LobbySceneName);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (_isLeaving || scene.name != k_LobbySceneName)
            {
                return;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// 先頭フレームが揃うか待機期限に達したら、ロビーを読み込みます。
        /// </summary>
        public override void UpdateState()
        {
            if (!_isWaitingForVideos ||
                (!_portraitPlayback.IsSettled && Time.realtimeSinceStartup < _videoWaitDeadline))
            {
                return;
            }

            _isWaitingForVideos = false;
            NetworkSceneLoader.LoadScene(k_LobbySceneName);
        }

        public override void Exit()
        {
            _isLeaving = true;
            _isWaitingForVideos = false;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            HideLobby();
            LobbyPortraitPlayback.EndSession();
            _portraitPlayback = null;
        }

        /// <remarks>
        /// <para>非同期の次シーン準備中も、ロビーを描画・操作させない。</para>
        /// </remarks>
        private static void HideLobby()
        {
            Scene scene = SceneManager.GetSceneByName(k_LobbySceneName);

            if (!scene.IsValid() || !scene.isLoaded)
            {
                return;
            }

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Canvas canvas in root.GetComponentsInChildren<Canvas>(true))
                {
                    canvas.gameObject.SetActive(false);
                }
            }
        }
    }
}
