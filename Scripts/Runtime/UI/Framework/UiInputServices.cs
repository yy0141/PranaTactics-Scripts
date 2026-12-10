using UnityEngine;
using UnityEngine.EventSystems;

namespace PranaTactics.UI
{
    /// <summary>
    /// 画面ごとに入力基盤を生成せず、既存のUIManagerとEventSystemを共有します。
    /// </summary>
    public static class UiInputServices
    {
        /// <summary>
        /// シーン内に配置済みの基盤を優先し、不足するものだけを準備します。
        /// </summary>
        public static void EnsureInitialized()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            if (UIManager.Instance == null)
            {
                UIManager manager = Object.FindAnyObjectByType<UIManager>();
                if (manager == null)
                {
                    manager = new GameObject("UI Input Services", typeof(UIManager)).GetComponent<UIManager>();
                }

                manager.Initialize();
            }

            if (EventSystem.current != null)
            {
                return;
            }

            EventSystem eventSystem = Object.FindAnyObjectByType<EventSystem>();
            if (eventSystem != null)
            {
                return;
            }

            var input = new GameObject("UI Event System", typeof(EventSystem), typeof(StandaloneInputModule));
            Object.DontDestroyOnLoad(input);
        }
    }
}
