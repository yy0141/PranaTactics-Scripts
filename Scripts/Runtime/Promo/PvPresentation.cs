#if UNITY_EDITOR || PV_CAPTURE
namespace PranaTactics.Promo
{
    /// <summary>
    /// 演出撮影でも通常撮影と共通の照準UIを残す表示制御を使用します。
    /// </summary>
    public sealed class PvPresentation
    {
        private readonly PvGameplayUiVisibility _visibility = new PvGameplayUiVisibility(shouldHideVitals: true);

        public bool IsVisible => _visibility.IsVisible;

        public void SetVisible(bool visible)
        {
            _visibility.SetVisible(visible);
        }

        /// <summary>
        /// 照準を含む撮影UIの一括非表示を切り替えます。
        /// </summary>
        public void ToggleAllUi()
        {
            _visibility.ToggleAllUi();
        }

        public void Refresh(bool isAimVisible = true)
        {
            _visibility.SetAimVisible(isAimVisible);
            _visibility.Refresh();
        }

        public void Restore()
        {
            _visibility.Dispose();
        }
    }
}
#endif
