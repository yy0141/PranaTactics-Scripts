using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI.Screens.CharacterProfile
{
    /// <summary>
    /// サムネイル部品のルートで表示と入力の参照を保持します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterThumbnailView : MonoBehaviour
    {
        [SerializeField]
        private CharacterProfileClick _click;
        [SerializeField]
        private Image _image;
        [SerializeField]
        private GameObject _selection;

        public CharacterProfileClick Click => _click;
        public Image Image => _image;
        public GameObject Selection => _selection;
        public Image Background { get; set; }
        public TileBackgroundGradient BackgroundGradient { get; set; }
        public TileBorderGraphic Border { get; set; }
    }
}
