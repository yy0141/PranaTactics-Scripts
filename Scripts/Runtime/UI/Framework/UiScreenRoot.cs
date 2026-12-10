using UnityEngine;

namespace PranaTactics.UI
{
    public enum UiScreenCategory
    {
        Screen,
        Shared,
        Gameplay,
        Modal
    }

    /// <summary>
    /// 画面Prefabの参照境界と初期化を統一し、画面Viewを最上位に保持します。
    /// </summary>
    [DefaultExecutionOrder(-500)]
    [DisallowMultipleComponent]
    public sealed class UiScreenRoot : MonoBehaviour
    {
        [SerializeField]
        private string _screenId;
        [SerializeField]
        private UiScreenCategory _category;
        [SerializeField]
        private MonoBehaviour _view;
        [SerializeField]
        private Transform _systems;
        [SerializeField]
        private RectTransform _background;
        [SerializeField]
        private Transform _content;
        [SerializeField]
        private RectTransform _overlay;
        [SerializeField]
        private CanvasGroup _inputGroup;

        private bool _hasBlockedInput;
        private bool _wasInteractable;
        private bool _blockedRaycasts;

        public string ScreenId => _screenId;
        public UiScreenCategory Category => _category;
        public MonoBehaviour View => _view;
        public Transform Systems => _systems;
        public RectTransform Background => _background;
        public Transform Content => _content;
        public RectTransform Overlay => _overlay;

        /// <summary>
        /// 画面固有の処理を始める前に、共通入力の不足分を準備します。
        /// </summary>
        private void Awake()
        {
            UiInputServices.EnsureInitialized();
            if (_inputGroup == null && !TryGetComponent(out _inputGroup))
            {
                _inputGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }

        /// <summary>
        /// 読み込み途中で生成された画面の入力も停止します。
        /// </summary>
        private void OnEnable()
        {
            ApplyInputState();
        }

        /// <summary>
        /// 共通の遷移状態を標準uGUIの入力へ反映します。
        /// </summary>
        private void LateUpdate()
        {
            ApplyInputState();
        }

        /// <summary>
        /// 画面終了時は自身が変更した設定だけを復元します。
        /// </summary>
        private void OnDisable()
        {
            RestoreInput();
        }

        /// <summary>
        /// 表示の透過度を変更せず、遷移中のクリックとナビゲーションを停止します。
        /// </summary>
        private void ApplyInputState()
        {
            if (_inputGroup == null)
            {
                return;
            }

            if (UiSceneNavigation.IsChanging)
            {
                if (!_hasBlockedInput)
                {
                    _wasInteractable = _inputGroup.interactable;
                    _blockedRaycasts = _inputGroup.blocksRaycasts;
                    _hasBlockedInput = true;
                }

                _inputGroup.interactable = false;
                _inputGroup.blocksRaycasts = false;
            }
            else
            {
                RestoreInput();
            }
        }

        /// <summary>
        /// 遷移が完了したときに元の入力設定へ戻します。
        /// </summary>
        private void RestoreInput()
        {
            if (_hasBlockedInput && _inputGroup != null)
            {
                _inputGroup.interactable = _wasInteractable;
                _inputGroup.blocksRaycasts = _blockedRaycasts;
            }

            _hasBlockedInput = false;
        }

        /// <summary>
        /// Prefab内のViewが参照境界を越えていないか確認します。
        /// </summary>
        public bool HasValidView()
        {
            return _view != null && _view.gameObject == gameObject;
        }
    }
}
