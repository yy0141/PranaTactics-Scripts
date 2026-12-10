using TMPro;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.Match.Solo.Formation;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// ステージ選択で使用中の4人編成と保存枠名を表示します。
    /// </summary>
    [ExecuteAlways]
    public sealed class SoloFormationSummary : MonoBehaviour
    {
        [SerializeField]
        private Image[] _portraits;
        [SerializeField]
        private TMP_Text _title;

        /// <summary>
        /// 編成変更を購読し、初期表示を更新します。
        /// </summary>
        private void OnEnable()
        {
            SoloFormationService.Changed += Refresh;
            Refresh();
        }

        /// <summary>
        /// 画面終了時に購読を解除します。
        /// </summary>
        private void OnDisable()
        {
            SoloFormationService.Changed -= Refresh;
        }

        /// <summary>
        /// 使用中の保存枠とキャラ画像を反映します。
        /// </summary>
        private void Refresh()
        {
            if (SoloFormationService.Catalog == null || _portraits == null)
            {
                return;
            }

            SoloFormationBook book = SoloFormationService.Book;
            _title.text = $"FORMATION {book.SelectedPreset + 1:00}  /  PLAYER + 3 AI";
            for (int index = 0; index < _portraits.Length && index < 4; index++)
            {
                PranaTactics.Unit.UnitParams character = SoloFormationService.Catalog.Find(book.Members[index]);
                _portraits[index].sprite = character != null && character.ProfileSelectionSprite != null
                    ? character.ProfileSelectionSprite : character?.PortraitSprite;
                _portraits[index].enabled = _portraits[index].sprite != null;
            }
        }
    }
}
