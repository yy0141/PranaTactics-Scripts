using TMPro;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.AI.Solo;

namespace PranaTactics.UI.Screens.SoloStageSelect
{
    /// <summary>
    /// ステージ選択部品の表示参照を保持します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageDifficultyView : MonoBehaviour
    {
        [SerializeField]
        private AiDifficulty _difficulty;
        [SerializeField]
        private Image _background;
        [SerializeField]
        private Graphic _icon;
        [SerializeField]
        private GameObject _selected;
        [SerializeField]
        private GameObject _lock;
        [SerializeField]
        private Color _accentColor;

        public AiDifficulty Difficulty => _difficulty;
        public Image Background => _background;
        public Graphic Icon => _icon;
        public GameObject Selected => _selected;
        public GameObject Lock => _lock;
        public Color AccentColor => _accentColor;
    }
}
