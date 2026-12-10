using System.Collections.Generic;

using PranaTactics.Match.Modes;

namespace PranaTactics.UI.Screens.GamePlayMode
{
    /// <summary>
    /// プレイ方式の候補、選択状態と接続失敗の案内を管理します。
    /// </summary>
    public sealed class GamePlayModePresenter
    {
        public bool IsClosing { get; private set; }
        public string Status { get; private set; }

        /// <summary>
        /// 現在のビルドで選択可能なモードを列挙します。
        /// </summary>
        public IEnumerable<GameMode> GetModes(PlayCategory category, bool isSoloOnly)
        {
            foreach (GameMode mode in GameModeRegistry.Catalog.Modes)
            {
                if (mode.Supports(category) && !(category == PlayCategory.Online && isSoloOnly))
                {
                    yield return mode;
                }
            }
        }

        /// <summary>
        /// 現在のモードに対応するカードか確認します。
        /// </summary>
        public bool IsSelected(PlayCategory category, string id)
        {
            return category == PlayModeSelection.Category && id == PlayModeSelection.GameModeId;
        }

        /// <summary>
        /// 既存サービスへ選択を保存し、失敗時に再接続を要求します。
        /// </summary>
        public bool TrySelect(PlayCategory category, string id)
        {
            if (IsClosing)
            {
                return false;
            }

            if (!IsSelected(category, id) && !PlayModeSelection.TrySelect(category, id))
            {
                Status = "オンラインサービスに接続できません。接続後にもう一度選択してください。";
                if (category == PlayCategory.Online)
                {
                    PlayModeSelection.TryReconnect();
                }

                return false;
            }

            IsClosing = true;
            return true;
        }

        /// <summary>
        /// 保存済みの選択を案内文へ変換します。
        /// </summary>
        public void Refresh()
        {
            if (GameModeRegistry.Catalog.TryGet(PlayModeSelection.GameModeId, PlayModeSelection.Category, out GameMode mode))
            {
                Status = (PlayModeSelection.IsSoloPlay ? "ローカル" : "オンライン") + " / " + mode.DisplayName +
                    "を選択中です。一覧はマウスホイールでスクロールできます。";
            }
        }
    }
}
