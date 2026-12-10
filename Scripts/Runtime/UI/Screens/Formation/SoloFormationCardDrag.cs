using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

using PranaTactics.Match.Solo.Formation;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// ポートレートカードのドラッグ表示とドロップ先の判定を担当します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoloFormationCardDrag : MonoBehaviour
    {
        [SerializeField]
        private SoloFormationView _view;
        [SerializeField]
        private RectTransform[] _cards;
        [SerializeField]
        private CanvasGroup[] _cardGroups;
        [SerializeField]
        private RectTransform[] _promotionControls;
        [SerializeField]
        private RectTransform _dragLayer;
        [SerializeField]
        private RectTransform _preview;
        [SerializeField]
        private Image _previewPortrait;
        [SerializeField]
        private TMP_Text _previewName;
        [SerializeField]
        private GameObject _previewPlaceholder;
        [SerializeField]
        private TileBorderGraphic _dropHighlight;

        private readonly FormationCardDragGesture _gesture = new();
        private readonly List<RaycastResult> _hits = new();
        private readonly string[] _membersAtPress = new string[SoloFormationBook.k_MemberCount];
        private SoloFormationBook _book;
        private SoloFormationCatalog _catalog;
        private Canvas _canvas;
        private int _presetAtPress;
        private float _sourceAlpha;

        public bool IsDragging => _gesture.IsDragging;

        /// <summary>
        /// 表示とデータの依存を一度だけ取得します。
        /// </summary>
        private void Awake()
        {
            if (!HasValidReferences())
            {
                Debug.LogError("編成カードのドラッグ表示・操作参照が不足しています。", this);
                enabled = false;
                return;
            }

            _catalog = SoloFormationService.Catalog;
            _book = SoloFormationService.Book;
            _canvas = _dragLayer.GetComponentInParent<Canvas>();
            if (_canvas == null)
            {
                Debug.LogError("編成カードのドラッグ表示には親Canvasが必要です。", this);
                enabled = false;
                return;
            }

            HidePreview();
        }

        /// <summary>
        /// 必須の4カード・3操作と描画参照を、入力の開始前に検証します。
        /// </summary>
        private bool HasValidReferences()
        {
            if (_view == null || _cards == null || _cards.Length != 4 || _cardGroups == null || _cardGroups.Length != 4 ||
                _promotionControls == null || _promotionControls.Length != 3 || _dragLayer == null || _preview == null ||
                _previewPortrait == null || _previewName == null || _previewPlaceholder == null || _dropHighlight == null)
            {
                return false;
            }

            for (int index = 0; index < 4; index++)
            {
                if (_cards[index] == null || _cardGroups[index] == null)
                {
                    return false;
                }
            }

            foreach (RectTransform control in _promotionControls)
            {
                if (control == null)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 既存UIと同じマウス入力を使い、解放フレームまでドラッグ位置を反映します。
        /// </summary>
        private void LateUpdate()
        {
            if (!_view.CanReorderCards || !Application.isFocused || Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                CancelGesture();
                return;
            }

            Vector2 screen = Input.mousePosition;
            if (!_gesture.IsPressed && Input.GetMouseButtonDown(0))
            {
                int source = FindCard(screen, true);
                if (source >= 0)
                {
                    BeginGesture(source, screen);
                }
            }

            if (!_gesture.IsPressed)
            {
                return;
            }

            if (!HasUnchangedFormation() || (!Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0)))
            {
                CancelGesture();
                return;
            }

            MoveGesture(screen);
            if (Input.GetMouseButtonUp(0))
            {
                CompleteGesture(FindCard(screen, false));
            }
        }

        /// <summary>
        /// モーダルや他画面に覆われていないカードだけをヒット対象にします。
        /// </summary>
        private int FindCard(Vector2 screen, bool excludePromotion)
        {
            Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            if (excludePromotion)
            {
                foreach (RectTransform control in _promotionControls)
                {
                    if (RectTransformUtility.RectangleContainsScreenPoint(control, screen, camera))
                    {
                        return -1;
                    }
                }
            }

            _hits.Clear();
            if (EventSystem.current != null)
            {
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = screen }, _hits);
            }

            for (int index = 0; index < _cards.Length; index++)
            {
                if (RectTransformUtility.RectangleContainsScreenPoint(_cards[index], screen, camera) &&
                    (_hits.Count == 0 || _hits[0].gameObject.transform.IsChildOf(_cards[index])))
                {
                    return index;
                }
            }

            return -1;
        }

        /// <summary>
        /// 押下時の編成を保存し、途中の外部変更による別編成への交換を防ぎます。
        /// </summary>
        private void BeginGesture(int source, Vector2 screen)
        {
            _gesture.Begin(source, screen.x, screen.y);
            _presetAtPress = _book.SelectedPreset;
            _sourceAlpha = _cardGroups[source].alpha;
            IReadOnlyList<string> members = _book.Members;
            for (int index = 0; index < _membersAtPress.Length; index++)
            {
                _membersAtPress[index] = members[index];
            }
        }

        /// <summary>
        /// ドラッグ元を薄く残し、ポインターに追従するカードと交換先の枠線を表示します。
        /// </summary>
        private void MoveGesture(Vector2 screen)
        {
            _gesture.Move(screen.x, screen.y);
            if (!_gesture.IsDragging)
            {
                return;
            }

            if (!_preview.gameObject.activeSelf)
            {
                UnitParams character = _catalog.Find(_membersAtPress[_gesture.SourceIndex]);
                _previewName.text = character.FormationGivenName;
                _previewPortrait.sprite = character.FormationPortrait;
                _previewPortrait.enabled = character.FormationPortrait != null;
                if (character.FormationPortrait != null && _previewPortrait.TryGetComponent(out AspectRatioFitter fitter))
                {
                    Rect spriteRect = character.FormationPortrait.rect;
                    fitter.aspectRatio = spriteRect.width / Mathf.Max(1.0f, spriteRect.height);
                }

                _previewPlaceholder.SetActive(character.FormationPortrait == null);
                _preview.gameObject.SetActive(true);
                _cardGroups[_gesture.SourceIndex].alpha = 0.3f;
                _view.Refresh();
            }

            Camera camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(_dragLayer, screen, camera, out Vector3 position))
            {
                _preview.position = position;
            }

            int target = FindCard(screen, false);
            bool hasTarget = target >= 0 && target != _gesture.SourceIndex;
            _dropHighlight.gameObject.SetActive(hasTarget);
            if (hasTarget)
            {
                RectTransform card = _cards[target];
                RectTransform border = _dropHighlight.rectTransform;
                Vector3 size = _dragLayer.InverseTransformVector(card.TransformVector(card.rect.size));
                border.sizeDelta = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y));
                border.position = card.TransformPoint(new Vector3(card.rect.xMin, card.rect.yMax));
                _dropHighlight.Thickness = Vector2.one * 4.0f;
            }
        }

        /// <summary>
        /// 有効なカードへ解放した場合だけ一度交換し、保存対象の変化があればキャンセルします。
        /// </summary>
        private void CompleteGesture(int target)
        {
            bool unchanged = HasUnchangedFormation();
            RestoreSourceAlpha();
            bool canSwap = _gesture.TryComplete(target, out int source);
            HidePreview();
            if (unchanged && canSwap)
            {
                _view.TrySwapMembers(source, target);
            }

            _view.Refresh();
        }

        /// <summary>
        /// 押下時と同じ保存枠・編成が表示されていることを確認します。
        /// </summary>
        private bool HasUnchangedFormation()
        {
            if (_book.SelectedPreset != _presetAtPress)
            {
                return false;
            }

            IReadOnlyList<string> members = _book.Members;
            for (int index = 0; index < _membersAtPress.Length; index++)
            {
                if (members[index] != _membersAtPress[index])
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 解放前の中断では編成を変更せず、元の表示状態へ戻します。
        /// </summary>
        private void CancelGesture()
        {
            bool pressed = _gesture.IsPressed;
            RestoreSourceAlpha();
            _gesture.Reset();
            HidePreview();
            if (pressed && _view != null && _view.isActiveAndEnabled)
            {
                _view.Refresh();
            }
        }

        /// <summary>
        /// 元カードに設定されていた透明度を復元します。
        /// </summary>
        private void RestoreSourceAlpha()
        {
            if (_gesture.IsPressed && _cardGroups[_gesture.SourceIndex] != null)
            {
                _cardGroups[_gesture.SourceIndex].alpha = _sourceAlpha;
            }
        }

        /// <summary>
        /// 表示専用のプレビューと交換先枠線を隠します。
        /// </summary>
        private void HidePreview()
        {
            if (_preview != null)
            {
                _preview.gameObject.SetActive(false);
            }

            if (_dropHighlight != null)
            {
                _dropHighlight.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// 画面破棄や無効化で未完了の操作をキャンセルします。
        /// </summary>
        private void OnDisable()
        {
            CancelGesture();
        }
    }
}
