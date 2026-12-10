using TMPro;
using UnityEngine;

using PranaTactics.Audio;
using PranaTactics.GameFlow;
using PranaTactics.Match.Results;
using PranaTactics.Networking;

namespace PranaTactics.UI.Screens
{
    /// <summary>
    /// 共通リザルトのページ、戦績更新、既存処理による復帰を調整します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResultUIManager : MonoBehaviour
    {
        /// <summary>
        /// チーム集計ページです。
        /// </summary>
        [SerializeField]
        private ResultSummaryView _summary;
        /// <summary>
        /// 全Unit戦績ページです。
        /// </summary>
        [SerializeField]
        private ResultUnitRankingView _ranking;
        /// <summary>
        /// 現在のページ名です。
        /// </summary>
        [SerializeField]
        private TMP_Text _pageLabel;
        /// <summary>
        /// データ欠落と復帰中の案内です。
        /// </summary>
        [SerializeField]
        private TMP_Text _status;
        /// <summary>
        /// 現在の一覧範囲です。
        /// </summary>
        [SerializeField]
        private TMP_Text _rangeLabel;
        /// <summary>
        /// 既存のロビー復帰前処理です。
        /// </summary>
        [SerializeField]
        private ReturnAfterResultProcess _returnProcess;
        private ResultPresenter _presenter;
        private readonly ResultNavigationService _navigation = new();

        public bool CanInteract => !UiSceneNavigation.IsChanging && isActiveAndEnabled && _presenter != null && !_presenter.IsReturning;

        /// <summary>
        /// 既存UI入力とレイキャストの基盤を準備します。
        /// </summary>
        private void Awake()
        {
            UiInputServices.EnsureInitialized();
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        /// <summary>
        /// 遅延した戦績通知を購読します。
        /// </summary>
        private void OnEnable()
        {
            _presenter ??= new ResultPresenter(
                GameFlowManager.Instance != null && GameFlowManager.Instance.IsSoloPlay
                    ? null : NetworkServiceLocator.Online, RefreshResult);
            _presenter.Connect();
        }

        /// <summary>
        /// 初期結果を表示します。
        /// </summary>
        private void Start()
        {
            RefreshResult();
        }

        /// <summary>
        /// 通知の購読を解除します。
        /// </summary>
        private void OnDisable()
        {
            _presenter?.Dispose();
        }

        /// <summary>
        /// 保存済みの結果を表示機能へ渡します。
        /// </summary>
        private void RefreshResult()
        {
            MatchResultSnapshot result = _presenter.Refresh();
            if (!_presenter.IsReturning && result != null)
            {
                SoundManager.Instance?.PlayResultBgm(result.Outcome);
            }
            _status.text = result == null ? "戦績データがありません。試合終了後に結果が表示されます。" : string.Empty;
            _summary.Bind(result);
            _ranking.Bind(result);
            RefreshPage();
        }

        /// <summary>
        /// チーム集計またはUnit戦績を選択します。
        /// </summary>
        public void SelectPage(int page)
        {
            if (!CanInteract)
            {
                return;
            }
            _presenter.SelectPage(page);
            RefreshPage();
        }

        /// <summary>
        /// 現在のページの一覧を前後へ送ります。
        /// </summary>
        public void StepRows(int direction)
        {
            if (!CanInteract)
            {
                return;
            }
            if (_presenter.Page == 0)
            {
                _summary.StepRows(direction);
            }
            else
            {
                _ranking.StepRows(direction);
            }
            RefreshPage();
        }

        /// <summary>
        /// 選択ページと一覧範囲を反映します。
        /// </summary>
        private void RefreshPage()
        {
            _summary.gameObject.SetActive(_presenter.Page == 0);
            _ranking.gameObject.SetActive(_presenter.Page == 1);
            _pageLabel.text = _presenter.PageLabel;
            _rangeLabel.text = _presenter.Page == 0 ? _summary.RangeLabel : _ranking.RangeLabel;
        }

        /// <summary>
        /// 既存復帰処理後にプレイ方式に対応した画面へ戻ります。
        /// </summary>
        public void Return()
        {
            GameFlowManager flow = GameFlowManager.Instance;
            if (!CanInteract || flow == null || _returnProcess == null)
            {
                return;
            }
            if (_presenter.TryBeginReturn())
            {
                _status.text = "復帰処理中…";
                _navigation.Return(_returnProcess, () => this != null);
            }
        }
    }
}
