using UnityEngine;

using PranaTactics.Pranam;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// ロール選択の表示参照を保持します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PranamRoleFilterView : MonoBehaviour
    {
        [SerializeField]
        private PranamRole _role;

        [SerializeField]
        private GameObject _selection;

        /// <summary>
        /// 選択中のロールだけを強調します。
        /// </summary>
        public void Show(PranamRole selected)
        {
            _selection.SetActive(_role == selected);
        }
    }
}
