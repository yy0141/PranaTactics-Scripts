using UnityEngine;

using PranaTactics.Pranam;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// ソロ選択の装備表示とプレビューモデルを部品ルートで保持します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoloCharacterLoadoutView : MonoBehaviour
    {
        [SerializeField]
        private SetImage _characterTypeImage;
        [SerializeField]
        private SetTextMeshProUGUI _characterNameText;
        [SerializeField]
        private CharacterModelPreview _characterModelPreview;
        [SerializeField]
        private SetImage _mainPranamTypeImage;
        [SerializeField]
        private SetTextMeshProUGUI _mainPranamNameText;
        [SerializeField]
        private SetImage _subPranamTypeImage;
        [SerializeField]
        private SetTextMeshProUGUI _subPranamNameText;

        /// <summary>
        /// Presenterが解決した表示データを描画します。
        /// </summary>
        public GameObject Render(CharacterLoadoutPresentation presentation)
        {
            _characterTypeImage?.SetSprite(presentation.RoleIcon, 0);
            _characterNameText?.SetText(presentation.Character.UnitName, 0);
            BindWeapons(presentation);
            return _characterModelPreview != null
                ? _characterModelPreview.GenerateCharacter(presentation.Character.ModelPrefab, 0) : null;
        }

        /// <summary>
        /// 画像、装備とプレビューモデルを消去します。
        /// </summary>
        public void Clear(CharacterLoadoutPresentation presentation)
        {
            _characterTypeImage?.HideImage(0);
            _characterNameText?.HideText(0);
            BindWeapons(presentation);
            _characterModelPreview?.ClearCharacters();
        }

        /// <summary>
        /// 欠損があっても装備の位置を維持します。
        /// </summary>
        private void BindWeapons(CharacterLoadoutPresentation presentation)
        {
            for (int slot = 0; slot < presentation.Weapons.Count; slot++)
            {
                bool isMain = slot < 4;
                int index = slot % 4;
                PranamData pranam = presentation.Weapons[slot];
                SetImage image = isMain ? _mainPranamTypeImage : _subPranamTypeImage;
                SetTextMeshProUGUI text = isMain ? _mainPranamNameText : _subPranamNameText;
                image?.SetSprite(pranam != null ? pranam.Icon : null, index);
                text?.SetText(pranam != null ? pranam.DisplayName : "—", index);
            }
        }
    }
}
