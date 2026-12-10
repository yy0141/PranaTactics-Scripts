using System.Collections.Generic;
using TMPro;
using UnityEngine;

using PranaTactics.AI.Solo;
using PranaTactics.Settings;
using PranaTactics.Unit;

using Outline = PranaTactics.Rendering.Outlines.Outline;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// Macro Phase専用UIの表示と決定待ちの案内を制御します。
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class MacroPlanningUiView : MonoBehaviour
    {
        [SerializeField]
        private GameObject _panel;

        [SerializeField]
        private TMP_Text _statusText;

        [SerializeField]
        private GameObject _confirmationPanel;

        [SerializeField]
        private TMP_Text _confirmationText;

        [SerializeField]
        private TMP_Text _acceptLabel;

        private MacroPlanningPresenter _presenter;

        /// <summary>
        /// 現在、ターゲット指定の枠線を表示しているユニットです。
        /// </summary>
        private UnitBehavior _outlinedTarget;

        private readonly List<Outline> _targetOutlines = new List<Outline>();

        /// <summary>
        /// 確認中のMacroモデルを薄く表示する描画状態です。
        /// </summary>
        private MacroTargetPreview _targetPreview;

        /// <summary>
        /// 確認中のMacroモデルの表示濃度です。
        /// </summary>
        [SerializeField, Range(0.0f, 1.0f)]
        private float _candidateOpacity = 0.5f;

        /// <summary>
        /// ターゲットを示す枠線のピクセル幅です。
        /// </summary>
        [Range(1.0f, 40.0f)]
        [SerializeField]
        private float _targetOutlineWidth = 6.0f;

        [SerializeField]
        private TMP_Text _routePreviewText;

        public int PendingTargetPlayerId => _presenter?.PendingTargetPlayerId ?? -1;
        public int TargetConfirmationCount => _presenter?.TargetConfirmationCount ?? 0;
        public bool IsConfirmationOpen => _presenter?.IsConfirmationOpen == true;
        public bool CanAcceptConfirmation => _presenter?.CanAcceptConfirmation == true;

        /// <summary>
        /// 既存ゲームサービスをPresenterへ接続します。
        /// </summary>
        private void Awake()
        {
            _presenter = new MacroPlanningPresenter(SoloAiDirector.EnsureExists());
            _panel.SetActive(false);
            _confirmationPanel.SetActive(false);
        }

        /// <summary>
        /// 経路の確認入力を通知します。
        /// </summary>
        public void OpenConfirmation(bool isReset)
        {
            _presenter.OpenConfirmation(isReset);
            RenderConfirmation();
        }

        /// <summary>
        /// ターゲット指定の確認入力を通知します。
        /// </summary>
        public void OpenTargetConfirmation(UnitBehavior target)
        {
            _presenter.OpenTargetConfirmation(target);
            RenderConfirmation();
        }

        /// <summary>
        /// 確定入力を通知します。
        /// </summary>
        public void AcceptConfirmation()
        {
            _presenter.AcceptConfirmation();
            RenderConfirmation();
        }

        /// <summary>
        /// キャンセル入力を通知します。
        /// </summary>
        public void CloseConfirmation()
        {
            _presenter?.CloseConfirmation();
            RenderConfirmation();
        }

        /// <summary>
        /// 画面終了時に確認状態と描画を復元します。
        /// </summary>
        private void OnDisable()
        {
            CloseConfirmation();
            ClearTargetOutline();
        }

        /// <summary>
        /// Presenterの表示判断を描画コンポーネントへ反映します。
        /// </summary>
        private void Update()
        {
            _presenter.Refresh();
            _panel.SetActive(_presenter.IsVisible);
            if (_presenter.IsVisible)
            {
                if (_statusText != null)
                {
                    _statusText.text = _presenter.StatusText;
                }

                if (_routePreviewText != null)
                {
                    _routePreviewText.text = _presenter.RoutePreviewText;
                }
            }

            RenderConfirmation();
        }

        /// <summary>
        /// 確認パネルとターゲット描画を更新します。
        /// </summary>
        private void RenderConfirmation()
        {
            _confirmationPanel.SetActive(IsConfirmationOpen);
            if (_presenter != null)
            {
                _confirmationText.text = _presenter.ConfirmationText;
                _acceptLabel.text = _presenter.AcceptLabel;
                RefreshTargetOutline();
            }
        }

        /// <summary>
        /// 確認中はMacroモデルを透過し、確定済みのMacroとMapだけに枠線を適用します。
        /// </summary>
        private void RefreshTargetOutline()
        {
            _presenter.GetTargetPresentation(out bool isVisible, out UnitBehavior pending, out UnitBehavior target);
            if (!isVisible)
            {
                ClearTargetOutline();
                return;
            }

            GetTargetPreview().SetModel(pending?.GetMacroUnitBehavior()?.GetModel(), _candidateOpacity);
            if (_outlinedTarget != target)
            {
                ClearConfirmedOutline();
                _outlinedTarget = target;
                if (target != null)
                {
                    AddTargetOutline(target.GetMacroUnitBehavior()?.GetModel());
                    AddTargetOutline(target.GetTacticalMapUnitBehavior()?.GetModel());
                }
            }

            ColorUtility.TryParseHtmlString(SettingsManager.Current.Appearance.ConfirmedTargetColor, out Color color);
            foreach (Outline outline in _targetOutlines)
            {
                if (outline != null)
                {
                    outline.SetTargetHighlight(true, color, _targetOutlineWidth);
                }
            }
        }

        /// <summary>
        /// スクリプト再読み込み後でも候補表示の描画状態を必要なときに生成します。
        /// </summary>
        private MacroTargetPreview GetTargetPreview()
        {
            _targetPreview ??= new MacroTargetPreview();
            return _targetPreview;
        }

        /// <summary>
        /// チーム色の更新後にも候補の透過度を維持します。
        /// </summary>
        private void LateUpdate()
        {
            _targetPreview?.ApplyOpacity(_candidateOpacity);
        }

        /// <summary>
        /// モデルに存在する枠線を取得し、未設定の場合は描画用コンポーネントを補います。
        /// </summary>
        private void AddTargetOutline(GameObject model)
        {
            if (model == null)
            {
                return;
            }

            Outline outline = model.GetComponentInChildren<Outline>(true);
            if (outline == null)
            {
                outline = model.AddComponent<Outline>();
                outline.enabled = false;
            }

            if (!_targetOutlines.Contains(outline))
            {
                _targetOutlines.Add(outline);
            }
        }

        /// <summary>
        /// ターゲット指定の枠線だけを解除し、通常のハイライト設定へ戻します。
        /// </summary>
        private void ClearTargetOutline()
        {
            _targetPreview?.Clear();
            ClearConfirmedOutline();
        }

        /// <summary>
        /// 確定枠線を解除し、通常のハイライトに戻します。
        /// </summary>
        private void ClearConfirmedOutline()
        {
            foreach (Outline outline in _targetOutlines)
            {
                if (outline != null)
                {
                    outline.SetTargetHighlight(false, Color.clear, 0.0f);
                }
            }

            _targetOutlines.Clear();
            _outlinedTarget = null;
        }
    }
}
