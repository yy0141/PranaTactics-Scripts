using System;

using PranaTactics.Settings;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// メニュー項目の利用条件を画面表示から分離します。
    /// </summary>
    public sealed class SettingsMenuPresenter
    {
        private readonly Func<string> _sceneName;
        private readonly Func<bool> _isSolo;

        public bool CanStartTutorial => MenuScenePolicy.CanStartTutorial(_sceneName());
        public bool CanReturnToLobby => MenuScenePolicy.CanReturnToLobby(_sceneName(), _isSolo());
        public bool CanLeaveGame => MenuScenePolicy.CanLeaveGame(_sceneName(), _isSolo());

        /// <summary>
        /// シーンとプレイ方式の取得元を受け取ります。
        /// </summary>
        public SettingsMenuPresenter(Func<string> sceneName, Func<bool> isSolo)
        {
            _sceneName = sceneName ?? throw new ArgumentNullException(nameof(sceneName));
            _isSolo = isSolo ?? throw new ArgumentNullException(nameof(isSolo));
        }
    }
}
