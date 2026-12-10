using System.Collections.Generic;

using PranaTactics.Core;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens.Training
{
    /// <summary>
    /// 訓練UIを既存のキャラクターデータと再生成処理へ接続します。
    /// </summary>
    public sealed class TrainingCharacterSelectionService
    {
        public bool IsAvailable => UnitManager.Instance != null;
        public IReadOnlyList<UnitParams> Characters => GameDataRepository.Instance.GetPlayerCharactersData();

        /// <summary>
        /// ローカルプレイヤーのキャラクター変更を要求します。
        /// </summary>
        public bool RequestRespawn(string character)
        {
            UnitManager manager = UnitManager.Instance;
            return manager != null && manager.RequestLocalRespawn(manager.LocalPlayerId, character);
        }
    }
}
