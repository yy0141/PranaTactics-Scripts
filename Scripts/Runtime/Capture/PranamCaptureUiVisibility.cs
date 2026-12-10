#if UNITY_EDITOR || PRANAM_CAPTURE
using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Pranam;
using PranaTactics.UI.Gameplay;

namespace PranaTactics.Capture
{
    /// <summary>
    /// 通常のミニマップと狙撃UIだけを残し、共通HUDの他の枝を隠します。
    /// </summary>
    internal sealed class PranamCaptureUiVisibility : IDisposable
    {
        /// <summary>
        /// 元の表示状態と、この撮影シーンが追加したグループを保持します。
        /// </summary>
        private readonly Dictionary<CanvasGroup, (float Alpha, bool Blocks, bool Created)> _groups = new();

        /// <summary>
        /// 残す表示と、その祖先です。
        /// </summary>
        private readonly HashSet<Transform> _preserved = new();
        private readonly HashSet<Transform> _ancestors = new();

        /// <summary>
        /// ゲームプレイと同じ表示部品を使用して、撮影中のUIを選択します。
        /// </summary>
        public void Refresh(Canvas[] canvases, bool showMap, SniperScopeController scope, bool showScope)
        {
            Restore();
            _preserved.Clear();
            _ancestors.Clear();
            HUDManager hud = HUDManager.Instance;
            if (hud != null)
            {
                hud.EnablePanel(true);
                GameObject miniMap = hud.CaptureMiniMapRoot;
                if (miniMap != null)
                {
                    miniMap.SetActive(showMap);
                    if (showMap)
                    {
                        Preserve(miniMap.transform);
                    }
                }
            }

            if (showScope && scope != null)
            {
                if (scope.CaptureAdsRoot != null)
                {
                    Preserve(scope.CaptureAdsRoot.transform);
                }
                if (scope.CaptureScopeRoot != null)
                {
                    Preserve(scope.CaptureScopeRoot.transform);
                }
            }

            foreach (Canvas canvas in canvases)
            {
                if (canvas != null && canvas.isRootCanvas)
                {
                    canvas.enabled = true;
                    HideOtherBranches(canvas.transform);
                }
            }
        }

        /// <summary>
        /// 指定した表示までの階層を残します。
        /// </summary>
        private void Preserve(Transform root)
        {
            _preserved.Add(root);
            for (Transform current = root.parent; current != null; current = current.parent)
            {
                _ancestors.Add(current);
            }
        }

        /// <summary>
        /// 残す部品以外の枝を表示とクリック対象から外します。
        /// </summary>
        private void HideOtherBranches(Transform root)
        {
            if (_preserved.Contains(root))
            {
                return;
            }
            if (_ancestors.Contains(root))
            {
                foreach (Transform child in root)
                {
                    HideOtherBranches(child);
                }
                return;
            }

            CanvasGroup group = root.GetComponent<CanvasGroup>();
            bool created = group == null;
            if (created)
            {
                group = root.gameObject.AddComponent<CanvasGroup>();
            }
            if (!_groups.ContainsKey(group))
            {
                _groups.Add(group, (group.alpha, group.blocksRaycasts, created));
            }
            group.alpha = 0.0f;
            group.blocksRaycasts = false;
        }

        /// <summary>
        /// 前回隠した枝を、設定変更前の値へ戻します。
        /// </summary>
        private void Restore()
        {
            foreach (var entry in _groups)
            {
                if (entry.Key != null)
                {
                    entry.Key.alpha = entry.Value.Alpha;
                    entry.Key.blocksRaycasts = entry.Value.Blocks;
                }
            }
        }

        /// <summary>
        /// 元のUI設定へ戻し、追加したグループだけを破棄します。
        /// </summary>
        public void Dispose()
        {
            Restore();
            foreach (var entry in _groups)
            {
                if (entry.Key != null && entry.Value.Created)
                {
                    UnityEngine.Object.Destroy(entry.Key);
                }
            }
            _groups.Clear();
        }
    }
}
#endif
