using UnityEngine;

namespace PranaTactics.Settings
{
    /// <summary>
    /// ビルドに含めるプレイモードの制限を保持します。
    /// </summary>
    [CreateAssetMenu(menuName = "Prana Tactics/Game Build Settings")]
    public sealed class GameBuildSettings : ScriptableObject
    {
        /// <summary>
        /// ソロプレイだけを公開する場合に有効にします。
        /// </summary>
        [SerializeField]
        private bool _soloOnly;

        /// <summary>
        /// Resourcesから読み込んだビルド設定です。
        /// </summary>
        private static GameBuildSettings s_current;

        /// <summary>
        /// Player起動時に保存言語より日本語を優先するかどうかを指定します。
        /// </summary>
        [SerializeField]
        private bool _startInJapanese = true;

        /// <summary>
        /// EditorまたはDevelopment Buildで、進行データを変更せず全ステージを選択可能にします。
        /// </summary>
        [Header("Debug")]
        [SerializeField]
        private bool _unlockAllStagesForDebug;

        /// <summary>
        /// Development Buildの有無にかかわらず、Playerで全ステージを選択可能にします。
        /// </summary>
        /// <remarks>
        /// 既存の全解放セッションを使用するため、通常の進行データへクリア記録は保存しません。
        /// </remarks>
        [Header("Stage Access")]
        [Tooltip("通常ビルドでも全ステージを解放します。クリア記録は保存しません。")]
        [SerializeField]
        private bool _unlockAllStagesInBuild;

        /// <summary>
        /// ソロ対戦でプレイヤー枠もAIが操作し、味方の視点を観戦します。
        /// </summary>
        [Header("Solo Play")]
        [Tooltip("プレイヤー枠をAIが操作します。右クリックで生存している味方AIの視点を切り替えます。")]
        [SerializeField]
        private bool _soloAiSpectatorMode;

        public static bool SoloAiSpectatorMode
        {
            get
            {
                if (s_current == null)
                {
                    s_current = Resources.Load<GameBuildSettings>("GameBuildSettings");
                }

                return s_current != null && s_current._soloAiSpectatorMode;
            }
        }

        public static bool UnlockAllStagesForDebug
        {
            get
            {
                if (s_current == null)
                {
                    s_current = Resources.Load<GameBuildSettings>("GameBuildSettings");
                }

                if (s_current == null)
                {
                    return false;
                }
                bool isUnlockedBuild = !Application.isEditor && s_current._unlockAllStagesInBuild;
                bool isDebugUnlock = (Application.isEditor || Debug.isDebugBuild) &&
                    s_current._unlockAllStagesForDebug;
                return isUnlockedBuild || isDebugUnlock;
            }
        }

        public static bool StartInJapanese
        {
            get
            {
                if (s_current == null)
                {
                    s_current = Resources.Load<GameBuildSettings>("GameBuildSettings");
                }

                return s_current != null && s_current._startInJapanese;
            }
        }

        public static bool IsSoloOnly
        {
            get
            {
                if (s_current == null)
                {
                    s_current = Resources.Load<GameBuildSettings>("GameBuildSettings");
                }

                return s_current != null && s_current._soloOnly;
            }
        }
    }
}
