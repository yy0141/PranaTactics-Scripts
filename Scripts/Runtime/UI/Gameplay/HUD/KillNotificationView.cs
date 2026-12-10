using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.Unit;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// 同期された致死攻撃を、陣営色・Unit画像・兵装名と画像で表示します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class KillNotificationView : MonoBehaviour
    {
        [Serializable]
        private sealed class NotificationRow
        {
            public CanvasGroup Group;
            public Image AttackerIcon;
            public Image VictimIcon;
            public Graphic AttackerFrame;
            public Graphic VictimFrame;
            public Image WeaponIcon;
            public TextMeshProUGUI WeaponName;
            public float ExpiresAt;
        }

        [SerializeField]
        private NotificationRow[] _rows = Array.Empty<NotificationRow>();

        [SerializeField]
        private UnitParams[] _characters = Array.Empty<UnitParams>();

        [SerializeField, Min(0.1f)]
        private float _displaySeconds = 6.0f;

        [SerializeField]
        private RectTransform _minimap;

        [SerializeField, Min(0.0f)]
        private float _mapGap = 18.0f;

        private readonly Vector3[] _mapCorners = new Vector3[4];

        private KillNotificationPresenter _presenter;

        /// <summary>
        /// ミニマップの拡大設定に追従し、その左側へ通知を配置します。
        /// </summary>
        private void LateUpdate()
        {
            if (_minimap == null || transform.parent == null)
            {
                return;
            }

            _minimap.GetWorldCorners(_mapCorners);
            Vector3 topLeft = transform.parent.InverseTransformPoint(_mapCorners[1]);
            Vector3 position = transform.localPosition;
            position.x = topLeft.x - _mapGap;
            position.y = topLeft.y - 140.0f;
            transform.localPosition = position;
        }

        /// <summary>
        /// 初期状態では通知行の表示と入力を無効にします。
        /// </summary>
        private void Awake()
        {
            _presenter = new KillNotificationPresenter(() => _characters, () => _rows.Length > 0,
                TryShowNotification, ClearRows);
            foreach (NotificationRow row in _rows)
            {
                row.Group.alpha = 0.0f;
                row.Group.interactable = false;
                row.Group.blocksRaycasts = false;
            }
        }

        /// <summary>
        /// 最新の累積戦績を低頻度で確認し、表示期限に応じて通知を消します。
        /// </summary>
        private void Update()
        {
            foreach (NotificationRow row in _rows)
            {
                row.Group.alpha = Mathf.Clamp01((row.ExpiresAt - Time.unscaledTime) / 0.4f);
            }

            _presenter.Refresh(Time.unscaledTime);
        }

        /// <summary>
        /// 試合が切り替わったときに表示済みの行を消去します。
        /// </summary>
        private void ClearRows()
        {
            foreach (NotificationRow row in _rows)
            {
                row.ExpiresAt = 0.0f;
                row.Group.alpha = 0.0f;
            }
        }

        /// <summary>
        /// 最新通知を上へ挿入し、最大行数を超えた古い通知を置き換えます。
        /// </summary>
        /// <returns>
        /// 必要なキャラクター・兵装情報が揃い、通知を表示できた場合は<c>true</c>です。
        /// </returns>
        private bool TryShowNotification(KillNotificationPresentation notification)
        {
            if (_rows.Length == 0)
            {
                return false;
            }

            NotificationRow row = _rows[_rows.Length - 1];
            for (int index = _rows.Length - 1; index > 0; index--)
            {
                _rows[index] = _rows[index - 1];
            }

            _rows[0] = row;
            for (int index = 0; index < _rows.Length; index++)
            {
                RectTransform rect = (RectTransform)_rows[index].Group.transform;
                Vector2 position = rect.anchoredPosition;
                position.y = -index * (rect.rect.height + 8.0f);
                rect.anchoredPosition = position;
            }

            SetIcon(row.AttackerIcon, notification.AttackerIcon);
            SetIcon(row.VictimIcon, notification.VictimIcon);
            row.AttackerFrame.color = GameplayColorSettings.GetTeamColor(notification.AttackerTeam);
            row.VictimFrame.color = GameplayColorSettings.GetTeamColor(notification.VictimTeam);

            SetIcon(row.WeaponIcon, notification.WeaponIcon);
            row.WeaponName.text = notification.WeaponName;
            row.ExpiresAt = Time.unscaledTime + _displaySeconds;
            row.Group.alpha = 1.0f;
            return true;
        }

        /// <summary>
        /// 欠損画像は白い矩形を描画せず非表示にします。
        /// </summary>
        private static void SetIcon(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite != null;
            image.preserveAspect = true;
        }
    }
}
