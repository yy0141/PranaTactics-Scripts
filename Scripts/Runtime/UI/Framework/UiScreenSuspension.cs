using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PranaTactics.UI
{
    public enum UiSuspensionMode
    {
        InputOnly,
        Screen
    }

    /// <summary>
    /// 背面画面だけを停止し、自身が変更した描画・入力とモデル画像を復元します。
    /// </summary>
    public sealed class UiScreenSuspension
    {
        private readonly List<Behaviour> _suspended = new();
        private static readonly UiSuspensionRegistry<Behaviour> s_registry = new(
            behaviour => behaviour != null && behaviour.enabled,
            (behaviour, enabled) =>
            {
                if (behaviour != null)
                {
                    behaviour.enabled = enabled;
                }
            });
        private readonly UiSuspensionMode _mode;
        private readonly bool _preserveHeader;

        /// <summary>
        /// 必要な停止範囲を選び、各画面で使う状態復元を共通化します。
        /// </summary>
        public UiScreenSuspension(UiSuspensionMode mode = UiSuspensionMode.Screen, bool preserveHeader = true)
        {
            _mode = mode;
            _preserveHeader = preserveHeader;
        }

        /// <summary>
        /// 元画面を保持し、モデル表示側が管理する非保存のカメラやライトには干渉しません。
        /// </summary>
        public void Suspend(Scene foreground, params string[] sceneNames)
        {
            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene scene = SceneManager.GetSceneAt(index);
                if (scene == foreground || (_preserveHeader && scene.name == "HeaderUI") || !scene.isLoaded ||
                    (sceneNames.Length > 0 && System.Array.IndexOf(sceneNames, scene.name) < 0))
                {
                    continue;
                }

                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if ((root.hideFlags & HideFlags.HideAndDontSave) == HideFlags.HideAndDontSave)
                    {
                        continue;
                    }

                    foreach (Behaviour behaviour in root.GetComponentsInChildren<Behaviour>(true))
                    {
                        if (!_suspended.Contains(behaviour) &&
                            (behaviour is GraphicRaycaster || (_mode == UiSuspensionMode.Screen &&
                            (behaviour is Canvas || behaviour is Camera || behaviour is Light))) &&
                            s_registry.Acquire(behaviour))
                        {
                            _suspended.Add(behaviour);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 元から無効だったコンポーネントを有効化せず、復元完了後にモデルの照明を再描画します。
        /// </summary>
        public void Resume()
        {
            foreach (Behaviour behaviour in _suspended)
            {
                s_registry.Release(behaviour);
            }

            foreach (Behaviour behaviour in _suspended)
            {
                if (behaviour is Canvas canvas && canvas != null && canvas.enabled)
                {
                    foreach (MonoBehaviour view in canvas.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (view is IUiPresentationRefresh refreshable)
                        {
                            refreshable.RefreshPresentation();
                        }
                    }
                }
            }

            _suspended.Clear();
        }
    }
}
