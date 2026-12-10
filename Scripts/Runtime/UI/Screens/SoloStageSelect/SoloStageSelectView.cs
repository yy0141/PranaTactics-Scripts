using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.AI.Solo;
using PranaTactics.GameFlow;
using PranaTactics.Match.Solo.Formation;
using PranaTactics.UI.Interaction;
using PranaTactics.UI.Screens.Formation;

namespace PranaTactics.UI.Screens.SoloStageSelect
{
    /// <summary>
    /// ステージ選択の参照と表示を保持し、入力をPresenterへ通知します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoloStageSelectView : MonoBehaviour
    {
        [SerializeField]
        private StageRowView[] _rows = Array.Empty<StageRowView>();

        [SerializeField]
        private TMP_Text _title;

        [SerializeField]
        private TMP_Text _description;

        [SerializeField]
        private TMP_Text _composition;

        [SerializeField]
        private TMP_Text _status;

        [SerializeField]
        private TMP_Text _pageLabel;

        [SerializeField]
        private TMP_Text _beginLabel;

        [SerializeField]
        private Image _beginBackground;

        /// <summary>
        /// 難易度を切り替える4つのアイコンです。
        /// </summary>
        [SerializeField]
        private StageDifficultyView[] _categories = Array.Empty<StageDifficultyView>();

        /// <summary>
        /// 選択した難易度名と、そのカテゴリのクリア数です。
        /// </summary>
        [SerializeField]
        private TMP_Text _difficultyName;

        [SerializeField]
        private TMP_Text _categoryProgress;

        private SoloStageSelectPresenter _presenter;
        private SoloStageNavigationService _navigation;
        private UiSubscription _formationChanges;

        /// <summary>
        /// 前回描画時のデバッグ解放状態です。
        /// </summary>
        private bool _wasDebugUnlockEnabled;

        /// <summary>
        /// Inspectorでデバッグ解放を切り替えた場合に表示を更新します。
        /// </summary>
        private void Update()
        {
            if (_presenter != null && _presenter.IsInitialized &&
                _navigation.Session.IsDebugUnlockEnabled != _wasDebugUnlockEnabled)
            {
                RefreshView();
            }
        }

        /// <summary>
        /// 既存サービスと共通入力を準備します。
        /// </summary>
        private void Awake()
        {
            UiInputServices.EnsureInitialized();
            _navigation = new SoloStageNavigationService(GameFlowManager.Instance);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// 画面を再開した場合は、同じ選択状態で通知を再接続します。
        /// </summary>
        private void OnEnable()
        {
            _formationChanges?.Connect();
        }

        /// <summary>
        /// 無効な画面へデータ更新が通知されないようにします。
        /// </summary>
        private void OnDisable()
        {
            _formationChanges?.Dispose();
        }

        /// <summary>
        /// Inspectorの表示枠とデータ処理を接続して、最初の表示を描画します。
        /// </summary>
        private void Start()
        {
            try
            {
                _presenter = new SoloStageSelectPresenter(_navigation.Session,
                    Array.ConvertAll(_categories, category => category.Difficulty), _rows.Length,
                    () => SoloFormationService.Book.Members, _navigation.Navigate,
                    () => _navigation.IsAvailable, () => _navigation.IsChanging,
                    () => SoloFormationNavigation.Open("SoloStageSelectScene"));
                if (_difficultyName == null || _categoryProgress == null)
                {
                    throw new InvalidOperationException("難易度の表示先が未設定です。");
                }

                _presenter.Initialize();
                RefreshView();
                _formationChanges = new UiSubscription(handler => SoloFormationService.Changed += handler,
                    handler => SoloFormationService.Changed -= handler, RefreshView);
                _formationChanges.Connect();
            }
            catch (Exception exception)
            {
                _presenter?.MarkUnavailable();
                _status.text = "ステージ設定を読み込めませんでした。ロビーへ戻って設定を確認してください。";
                _beginLabel.text = "設定エラー";
                Debug.LogException(exception, this);
            }
        }

        /// <summary>
        /// 画面の入力状態を確認し、データに依存する操作条件をPresenterへ委ねます。
        /// </summary>
        public bool CanExecute(StageSelectAction action, int rowIndex)
        {
            return !UiSceneNavigation.IsChanging && isActiveAndEnabled && !SoloFormationNavigation.IsLoading &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "SoloStageSelectScene" &&
                (SettingsUIManager.Instance == null || !SettingsUIManager.Instance.IsOpen) &&
                _presenter != null && _presenter.CanExecute(action, rowIndex);
        }

        /// <summary>
        /// 既存クリックからの入力を通知し、選択が変わった場合だけ表示を更新します。
        /// </summary>
        public void Execute(StageSelectAction action, int rowIndex)
        {
            if (!CanExecute(action, rowIndex))
            {
                return;
            }

            try
            {
                _presenter.Execute(action, rowIndex);
                if (action != StageSelectAction.Begin && action != StageSelectAction.Home && action != StageSelectAction.Formation)
                {
                    RefreshView();
                }
            }
            catch (Exception exception)
            {
                _status.text = "画面を開けませんでした。設定を確認してください。";
                Debug.LogException(exception, this);
            }
        }

        /// <summary>
        /// 表示データを保存済みの行、詳細、難易度アイコンへ反映します。
        /// </summary>
        private void RefreshView()
        {
            if (_presenter == null || !_presenter.IsInitialized)
            {
                return;
            }

            StagePagePresentation page = _presenter.Present();
            _wasDebugUnlockEnabled = _navigation.Session.IsDebugUnlockEnabled;
            for (int index = 0; index < _rows.Length; index++)
            {
                StageRowView row = _rows[index];
                StageRowPresentation state = page.Rows[index];
                row.Root.SetActive(state.IsVisible);
                if (!state.IsVisible)
                {
                    continue;
                }

                row.Title.text = state.Title;
                row.Status.text = state.Status;
                row.Background.color = state.IsUnlocked ? new Color(0.075f, 0.12f, 0.15f) : new Color(0.05f, 0.065f, 0.08f);
                row.Selected.SetActive(state.IsSelected);
            }

            for (int index = 0; index < _categories.Length; index++)
            {
                StageDifficultyView category = _categories[index];
                bool selected = index == page.SelectedCategory;
                bool unlocked = page.CategoryUnlocked[index];
                MouseOverAlphaChanger hover = category.Background.GetComponent<MouseOverAlphaChanger>();
                if (hover != null)
                {
                    hover.enabled = false;
                }

                category.Background.color = Color.clear;
                Color iconColor = category.AccentColor;
                iconColor.a *= unlocked ? 1.0f : 0.45f;
                category.Icon.color = iconColor;
                category.Selected.SetActive(selected);
                category.Lock.SetActive(!unlocked);
            }

            _title.text = page.Title;
            _description.text = page.Description;
            _composition.text = page.Composition;
            _pageLabel.text = page.PageLabel;
            _beginLabel.text = page.CanBegin ? "出撃する" : "未解放";
            _beginBackground.color = page.CanBegin ? new Color(0.42f, 0.86f, 0.9f) : new Color(0.25f, 0.3f, 0.33f);
            _status.text = page.Status;
            _difficultyName.text = page.Difficulty;
            _difficultyName.color = _categories[page.SelectedCategory].AccentColor;
            _categoryProgress.text = page.CategoryProgress;
        }

    }
}
