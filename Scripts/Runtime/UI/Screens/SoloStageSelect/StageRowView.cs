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
    public sealed class StageRowView : MonoBehaviour
    {
        [SerializeField]
        private GameObject _root;
        [SerializeField]
        private TMP_Text _title;
        [SerializeField]
        private TMP_Text _status;
        [SerializeField]
        private Image _background;
        [SerializeField]
        private GameObject _selected;

        public GameObject Root => _root;
        public TMP_Text Title => _title;
        public TMP_Text Status => _status;
        public Image Background => _background;
        public GameObject Selected => _selected;
    }
}
