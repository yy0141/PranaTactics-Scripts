#if UNITY_EDITOR || PV_CAPTURE
using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Pranam;
using PranaTactics.UI.Gameplay;

namespace PranaTactics.Promo
{
    /// <summary>
    /// 通常UIの有効状態を変更せず、撮影用CanvasGroupで表示とクリック受付を抑制します。
    /// </summary>
    public sealed class PvGameplayUiVisibility : IDisposable
    {
        private readonly Dictionary<Transform, HiddenGroup> _groups = new Dictionary<Transform, HiddenGroup>();

        /// <summary>
        /// 撮影が所有するGroupと既存Groupを区別し、借用した表示状態を復元します。
        /// </summary>
        private sealed class HiddenGroup
        {
            private readonly CanvasGroup _group;
            private readonly bool _isOwned;
            private float _originalAlpha;
            private bool _originalBlocksRaycasts;

            public bool IsAlive => _group != null;

            public HiddenGroup(CanvasGroup group, bool isOwned)
            {
                _group = group;
                _isOwned = isOwned;
                _originalAlpha = group.alpha;
                _originalBlocksRaycasts = group.blocksRaycasts;
            }

            /// <summary>
            /// 非表示中にUI側が更新した値を保存し、撮影用の非表示を維持します。
            /// </summary>
            public void Hide()
            {
                if (_group == null)
                {
                    return;
                }
                if (_group.alpha != 0.0f)
                {
                    _originalAlpha = _group.alpha;
                }
                if (_group.blocksRaycasts)
                {
                    _originalBlocksRaycasts = true;
                }
                _group.alpha = 0.0f;
                _group.blocksRaycasts = false;
            }

            /// <summary>
            /// 借用した状態を戻し、撮影側で追加したコンポーネントだけを破棄します。
            /// </summary>
            public void Restore()
            {
                if (_group == null)
                {
                    return;
                }
                _group.alpha = _originalAlpha;
                _group.blocksRaycasts = _originalBlocksRaycasts;
                if (_isOwned)
                {
                    UnityEngine.Object.Destroy(_group);
                }
            }
        }

        private readonly Dictionary<GameObject, bool> _vitals = new();

        private readonly bool _shouldHideVitals;
        private readonly bool _shouldPreserveScope;
        private bool _isRenderSubscribed;

        /// <summary>
        /// HP・行動力の常時非表示と、スコープ表示を優先する撮影モードの方針を設定します。
        /// </summary>
        public PvGameplayUiVisibility(bool shouldHideVitals = false, bool shouldPreserveScope = false)
        {
            _shouldHideVitals = shouldHideVitals;
            _shouldPreserveScope = shouldPreserveScope;
        }

        public bool IsVisible { get; private set; } = true;

        private bool _isAllUiHidden;

        /// <summary>
        /// 演出の表示設定を保持したまま、照準を含めたUI全体の非表示を切り替えます。
        /// </summary>
        public void ToggleAllUi()
        {
            _isAllUiHidden = !_isAllUiHidden;
            Refresh();
        }

        private bool _isAimVisible = true;

        /// <summary>
        /// HUDの表示設定とは独立して、レティクルとADSの描画抑制を切り替えます。
        /// </summary>
        public void SetAimVisible(bool isVisible)
        {
            _isAimVisible = isVisible;
        }

        public void SetVisible(bool visible)
        {
            IsVisible = visible;

            if (visible)
            {
                Restore();
            }
            else
            {
                Refresh();
            }
        }

        /// <summary>
        /// フェイズ切替や遅延ロードで増えたCanvasにも非表示設定を適用します。
        /// </summary>
        public void Refresh()
        {
            if (!_isRenderSubscribed)
            {
                Canvas.willRenderCanvases += ApplyHiddenGroups;
                _isRenderSubscribed = true;
            }
            if (_shouldHideVitals)
            {
                HideVitals();
            }
            var preserved = new HashSet<Transform>();
            var scopeRoots = new HashSet<Transform>();

            foreach (MicroReticleView reticle in UnityEngine.Object.FindObjectsByType<MicroReticleView>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None))
            {
                preserved.Add(reticle.transform);
            }

            foreach (SniperScopeController scope in UnityEngine.Object.FindObjectsByType<SniperScopeController>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None))
            {
                if (scope.CaptureAdsRoot != null)
                {
                    preserved.Add(scope.CaptureAdsRoot.transform);
                    scopeRoots.Add(scope.CaptureAdsRoot.transform);
                }

                if (scope.CaptureScopeRoot != null)
                {
                    preserved.Add(scope.CaptureScopeRoot.transform);
                    scopeRoots.Add(scope.CaptureScopeRoot.transform);
                }
            }

            var ancestors = new HashSet<Transform>();

            foreach (Transform root in preserved)
            {
                for (Transform parent = root.parent; parent != null; parent = parent.parent)
                {
                    ancestors.Add(parent);
                }
            }

            var hidden = new HashSet<Transform>();

            foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None))
            {
                if ((!IsVisible || _isAllUiHidden) && canvas.isRootCanvas)
                {
                    CollectHiddenBranches(canvas.transform, preserved, ancestors, hidden);
                }
            }

            if (!IsVisible || _isAllUiHidden)
            {
                foreach (GameplayUiView view in UnityEngine.Object.FindObjectsByType<GameplayUiView>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (view.CaptureWeaponsRoot != null)
                    {
                        CollectHiddenBranches(view.CaptureWeaponsRoot.transform, preserved, ancestors, hidden);
                    }
                }
            }

            if (!_isAimVisible || _isAllUiHidden)
            {
                foreach (Transform root in preserved)
                {
                    if (!_shouldPreserveScope || !scopeRoots.Contains(root))
                    {
                        hidden.Add(root);
                    }
                }
            }

            var removed = new List<Transform>();

            foreach (var entry in _groups)
            {
                if (!hidden.Contains(entry.Key) || entry.Key == null)
                {
                    entry.Value.Restore();
                    removed.Add(entry.Key);
                }
            }

            foreach (Transform root in removed)
            {
                _groups.Remove(root);
            }

            foreach (Transform root in hidden)
            {
                if (root == null)
                {
                    continue;
                }
                if (!_groups.TryGetValue(root, out HiddenGroup hiddenGroup) || !hiddenGroup.IsAlive)
                {
                    CanvasGroup group = root.GetComponent<CanvasGroup>();
                    bool isOwned = group == null;
                    if (isOwned)
                    {
                        group = root.gameObject.AddComponent<CanvasGroup>();
                    }
                    if (group == null)
                    {
                        continue;
                    }
                    hiddenGroup = new HiddenGroup(group, isOwned);
                    _groups[root] = hiddenGroup;
                }
                hiddenGroup.Hide();
            }
        }

        /// <summary>
        /// 兵装UIのホバー透過やフェイズ表示が更新された後、描画直前に撮影の非表示を適用します。
        /// </summary>
        private void ApplyHiddenGroups()
        {
            foreach (HiddenGroup group in _groups.Values)
            {
                group.Hide();
            }
        }

        /// <summary>
        /// 通常HUDの表示切り替えとは独立して、撮影中のHPと行動力を隠します。
        /// </summary>
        private void HideVitals()
        {
            foreach (GameplayUiView view in UnityEngine.Object.FindObjectsByType<GameplayUiView>(
                FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                HideVitalRoot(view.CaptureHealthRoot);
                HideVitalRoot(view.CaptureActionPointsRoot);
            }
        }

        /// <summary>
        /// 元の有効状態を保存し、UI側の表示更新によって撮影中に再表示されることを防ぎます。
        /// </summary>
        private void HideVitalRoot(GameObject root)
        {
            if (root == null)
            {
                return;
            }
            if (!_vitals.ContainsKey(root))
            {
                _vitals.Add(root, root.activeSelf);
            }
            if (root.activeSelf)
            {
                root.SetActive(false);
            }
        }

        /// <summary>
        /// 照準UIとその祖先を隠さず、同じCanvas内の通常HUDを枝ごとに分離します。
        /// </summary>
        private static void CollectHiddenBranches(Transform root, HashSet<Transform> preserved,
            HashSet<Transform> ancestors, HashSet<Transform> hidden)
        {
            if (preserved.Contains(root))
            {
                return;
            }

            if (!ancestors.Contains(root))
            {
                hidden.Add(root);

                return;
            }

            foreach (Transform child in root)
            {
                CollectHiddenBranches(child, preserved, ancestors, hidden);
            }
        }

        private void Restore()
        {
            foreach (HiddenGroup group in _groups.Values)
            {
                group.Restore();
            }

            _groups.Clear();
        }

        public void Dispose()
        {
            Canvas.willRenderCanvases -= ApplyHiddenGroups;
            _isRenderSubscribed = false;
            Restore();
            foreach (KeyValuePair<GameObject, bool> entry in _vitals)
            {
                if (entry.Key != null)
                {
                    entry.Key.SetActive(entry.Value);
                }
            }
            _vitals.Clear();
        }
    }
}
#endif
