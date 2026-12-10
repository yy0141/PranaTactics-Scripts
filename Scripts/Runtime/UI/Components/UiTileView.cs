using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PranaTactics.UI
{
    /// <summary>
    /// タブ・ロール・顔アイコン・ポートレートの表示参照を部品Prefabのルートに保持します。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class UiTileView : MonoBehaviour
    {
        [SerializeField]
        private Image _background;
        [SerializeField]
        private Image _portrait;
        [SerializeField]
        private TMP_Text _label;
        [SerializeField]
        private TMP_Text _familyName;
        [SerializeField]
        private TileBorderGraphic _border;
        [SerializeField]
        private Image _selectionLine;
        [SerializeField]
        private GameObject _placeholder;
        [SerializeField]
        private TMP_Text _role;
        [SerializeField]
        private CornerTriangleGraphic _registeredMarker;
        [SerializeField]
        private MonoBehaviour _promoteControl;
        [SerializeField]
        private TileBackgroundGradient _nameRule;
        [SerializeField]
        private TileBackgroundGradient _familyRule;

        public Image Background => _background;
        public Image Portrait => _portrait;
        public TMP_Text Label => _label;
        public TMP_Text FamilyName => _familyName;
        public TileBorderGraphic Border => _border;
        public Image SelectionLine => _selectionLine;
        public GameObject Placeholder => _placeholder;
        public TMP_Text Role => _role;
        public CornerTriangleGraphic RegisteredMarker => _registeredMarker;
        public MonoBehaviour PromoteControl => _promoteControl;
        public TileBackgroundGradient NameRule => _nameRule;
        public TileBackgroundGradient FamilyRule => _familyRule;
    }
}
