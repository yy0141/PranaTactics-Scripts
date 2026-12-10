using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

using PranaTactics.Pranam;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// シーンに配置した兵装一覧、説明および性能を実データから更新します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PranamProfileView : MonoBehaviour
    {
        [SerializeField]
        private PranamData[] _weapons = Array.Empty<PranamData>();

        [SerializeField]
        private TMP_Text _name;

        [SerializeField]
        private TMP_Text _englishName;

        [SerializeField]
        private TMP_Text _number;

        [SerializeField]
        private TMP_Text _category;

        [SerializeField]
        private TMP_Text _summary;

        [SerializeField]
        private TMP_Text _description;

        [SerializeField]
        private Image _artwork;

        /// <summary>
        /// 選択した兵装の使用動画を表示します。
        /// </summary>
        [SerializeField]
        private PranamProfileVideo _video;

        /// <summary>
        /// 動画拡大中の背面操作を制限します。
        /// </summary>
        [SerializeField]
        private PranamVideoExpansion _videoExpansion;

        [SerializeField]
        private TMP_Text _listStatus;

        [SerializeField]
        private PranamProfileRowView[] _rows = Array.Empty<PranamProfileRowView>();

        [SerializeField]
        private RectTransform _listContent;

        [SerializeField]
        private PranamListScroll _scroll;

        [SerializeField]
        private PranamRoleFilterView[] _roleFilters = Array.Empty<PranamRoleFilterView>();

        [Min(1.0f)]
        [SerializeField]
        private float _rowSpacing = 96.0f;

        private readonly List<PranamProfileRowView> _listRows = new();

        private PranamProfilePresenter _presenter;

        [SerializeField]
        private PranamMetricView[] _metrics = Array.Empty<PranamMetricView>();

        private readonly UiScreenSuspension _suspension = new(UiSuspensionMode.InputOnly);

        private string _returnSceneName;

        private bool _isClosing;

        public bool CanInteract => !UiSceneNavigation.IsChanging && isActiveAndEnabled &&
            (_videoExpansion == null || !_videoExpansion.IsBlockingInput) &&
            !SceneManager.GetSceneByName("GamePlayModeUI").isLoaded &&
            (SettingsUIManager.Instance == null || !SettingsUIManager.Instance.IsOpen) && !_isClosing;

        /// <summary>
        /// 共通サービスで背面入力を停止します。
        /// </summary>
        private void OnEnable()
        {
            _suspension.Suspend(gameObject.scene, "LobbyScene", "CharacterProfile");
        }

        /// <summary>
        /// 自身が停止した入力だけを復元します。
        /// </summary>
        private void OnDisable()
        {
            _suspension.Resume();
        }

        /// <summary>
        /// データを検証し、遷移時に指定された兵装を初期選択します。
        /// </summary>
        private void Awake()
        {
            _returnSceneName = PranamProfileNavigation.ReturnSceneName;

            var catalog = new List<PranamData>(_weapons);
            PranamProfileRegistry registry = Resources.Load<PranamProfileRegistry>(PranamProfileRegistry.ResourcePath);
            if (registry != null)
            {
                catalog.AddRange(registry.Weapons);
            }

            _presenter = new PranamProfilePresenter(catalog, PranamProfileNavigation.RequestedWeapon);
            PrepareInput();
            PrepareRows();
            RefreshFilter();
        }

        /// <summary>
        /// 既存UI入力を使用し、背面のロビーとキャラクター画面への入力を停止します。
        /// </summary>
        private void PrepareInput()
        {
            UiInputServices.EnsureInitialized();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// 表示中のリスト行が有効な兵装に対応するか確認します。
        /// </summary>
        public bool CanSelectRow(int row)
        {
            return row >= 0 && row < _listRows.Count && row < _presenter.Visible.Count;
        }

        /// <summary>
        /// 表示中の行に対応する兵装へ説明を切り替えます。
        /// </summary>
        public void SelectRow(int row)
        {
            if (!CanInteract || !CanSelectRow(row))
            {
                return;
            }

            _presenter.SelectRow(row);
            Refresh();
        }

        /// <summary>
        /// 行の左押下をスクロール処理へ渡し、クリックとドラッグの判定後に選択します。
        /// </summary>
        public void BeginRowPress(int row)
        {
            if (CanInteract && CanSelectRow(row))
            {
                _scroll.BeginRowPress(row, _listRows[row].Rect);
            }
        }

        /// <summary>
        /// カタログ全体に必要な行を用意し、既存UIへの登録前に参照を設定します。
        /// </summary>
        private void PrepareRows()
        {
            _listRows.AddRange(_rows);

            if (_listRows.Count == 0)
            {
                Debug.LogError("兵装一覧の行が設定されていません。", this);
                return;
            }

            while (_listRows.Count < _presenter.Count)
            {
                PranamProfileRowView row = Instantiate(_rows[0], _listContent);
                row.name = "Weapon Row " + (_listRows.Count + 1);
                _listRows.Add(row);
            }

            for (int index = 0; index < _listRows.Count; index++)
            {
                _listRows[index].Configure(this, index, _rowSpacing);
            }
        }

        /// <summary>
        /// ロールで絞り込み、同じロールの再クリックで全兵装表示へ戻します。
        /// </summary>
        public void SelectRole(PranamRole role)
        {
            if (!CanInteract || role < PranamRole.Attacker || role > PranamRole.Option)
            {
                return;
            }

            if (_presenter.SelectRole(role))
            {
                RefreshFilter();
            }
        }

        /// <summary>
        /// 該当する兵装へ一覧を置き換え、選択を維持できる場合は表示枠内へ移動します。
        /// </summary>
        private void RefreshFilter()
        {
            Refresh();
            float rowHeight = _listRows.Count == 0 ? _rowSpacing : _listRows[0].Rect.rect.height;
            float height = _presenter.Visible.Count == 0 ? 0.0f : (_presenter.Visible.Count - 1) * _rowSpacing + rowHeight;
            _scroll.SetContentHeight(height);

            if (_presenter.Visible.Count > 0 && _presenter.SelectedIndex < _listRows.Count)
            {
                _scroll.EnsureVisible(_listRows[_presenter.SelectedIndex].Rect);
            }

            foreach (PranamRoleFilterView filter in _roleFilters)
            {
                filter.Show(_presenter.ActiveRole);
            }
        }

        /// <summary>
        /// 選択中の兵装に対応する情報と選択枠を描画します。
        /// </summary>
        private void Refresh()
        {
            PranamData weapon = _presenter.Selected;
            PranamProfileMetrics metrics = weapon == null ? null : PranamProfileMetrics.Create(weapon);
            _name.text = weapon != null ? weapon.DisplayName : "該当する兵装はありません";
            _englishName.text = weapon != null ? weapon.ProfileEnglishName : string.Empty;
            _number.text = weapon != null ? $"WEAPON / {_presenter.SelectedNumber:00}" : "WEAPON / --";
            _category.text = metrics?.Category ?? "—";
            _summary.text = weapon != null ? weapon.ProfileSummary : string.Empty;
            _description.text = weapon != null && !string.IsNullOrWhiteSpace(weapon.Description)
                ? weapon.Description : "この兵装の説明は未登録です。";
            _artwork.sprite = weapon != null ? weapon.ProfileSprite : null;
            _artwork.enabled = _artwork.sprite != null;
            if (_video != null)
            {
                _video.Show(weapon != null ? weapon.ProfileVideo : null);
            }
            _listStatus.text = $"{_presenter.ActiveRole.ToString().ToUpperInvariant()} / {_presenter.Visible.Count:00}";

            for (int index = 0; index < _metrics.Length; index++)
            {
                float? value = metrics != null && index < metrics.Values.Count ? metrics.Values[index] : null;
                _metrics[index].Show(value);

                if (index == 2)
                {
                    _metrics[index].SetLabel(metrics?.PowerLabel ?? "攻撃力");
                }
            }

            for (int row = 0; row < _listRows.Count; row++)
            {
                _listRows[row].Show(row < _presenter.Visible.Count ? _presenter.Visible[row] : null, row == _presenter.SelectedIndex);
            }
        }

        /// <summary>
        /// 遷移元のシーンを再利用し、兵装プロフィールだけを閉じます。
        /// </summary>
        public void Close()
        {
            if (!CanInteract)
            {
                return;
            }

            _isClosing = true;
            UiSceneNavigation.Return(gameObject.scene, _returnSceneName);
        }

    }
}
