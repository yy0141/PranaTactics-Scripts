using UnityEngine;
using UnityEngine.UI;

using PranaTactics.Combat;

namespace PranaTactics.UI.Gameplay
{
    /// <summary>
    /// ローカルプレイヤーのMicro視点に照準と敵への命中フィードバックを表示します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MicroReticleView : MonoBehaviour
    {
        /// <summary>
        /// 通常レティクルを表示する画像です。
        /// </summary>
        [SerializeField]
        private Image _image;

        /// <summary>
        /// レティクルと攻撃結果の表示設定です。
        /// </summary>
        [SerializeField]
        private MicroReticleProfile _profile;

        private MicroReticlePresenter _presenter;

        /// <summary>
        /// 発動元別の結果マーカーです。
        /// </summary>
        private readonly CombatFeedbackMarker[] _markers = new CombatFeedbackMarker[3];

        /// <summary>
        /// ダメージ確定通知を購読し、初期表示を隠します。
        /// </summary>
        private void OnEnable()
        {
            CreateFeedbackMarkers();
            _presenter ??= new MicroReticlePresenter(() => _profile, () => Time.unscaledTime, ShowFeedback, ResetFeedbackMarkers);
            _presenter.Connect();

            if (_image != null)
            {
                _image.enabled = false;
            }
        }

        /// <summary>
        /// シーンの終了時に購読と表示状態を解除します。
        /// </summary>
        private void OnDisable()
        {
            _presenter?.Dispose();

            if (_image != null)
            {
                _image.enabled = false;
            }
        }

        /// <summary>
        /// 実際に表示しているMicroカメラとスナイパー照準に合わせて表示を更新します。
        /// </summary>
        private void LateUpdate()
        {
            if (_image == null)
            {
                return;
            }

            if (_profile == null)
            {
                _image.enabled = false;
                ResetFeedbackMarkers();

                return;
            }

            MicroReticlePresentation state = _presenter.Present();
            bool isVisible = state.IsVisible;
            bool isAiming = state.IsAiming;
            _image.enabled = isVisible && !isAiming;
            _image.raycastTarget = false;
            _image.sprite = _profile.Sprite;
            _image.preserveAspect = true;
            _image.rectTransform.sizeDelta = _profile.Size;
            _image.color = state.IsHit ? _profile.HitColor : _profile.NormalColor;

            for (int index = 0; index < _markers.Length; index++)
            {
                if (_markers[index] != null)
                {
                    float offset = index == (int)CombatFeedbackSide.Main ? -_profile.FeedbackSideOffset :
                        index == (int)CombatFeedbackSide.Sub ? _profile.FeedbackSideOffset : 0.0f;
                    _markers[index].rectTransform.anchoredPosition = new Vector2(offset, 0.0f);
                    _markers[index].RefreshVisibility(isVisible);
                }
            }

        }

        /// <summary>
        /// Presenterが許可した攻撃結果を対応する発動元のマーカーへ描画します。
        /// </summary>
        private void ShowFeedback(CombatFeedbackResult result)
        {
            int index = (int)result.Side;
            if (index >= 0 && index < _markers.Length && _markers[index] != null)
            {
                _markers[index].ShowResult(result.Kind, _profile);
            }
        }

        /// <summary>
        /// 画像の子として非操作型の結果マーカーを作成します。
        /// </summary>
        private void CreateFeedbackMarkers()
        {
            if (_image == null)
            {
                return;
            }

            for (int index = 0; index < _markers.Length; index++)
            {
                if (_markers[index] != null)
                {
                    continue;
                }

                var markerObject = new GameObject(
                    $"Feedback_{(CombatFeedbackSide)index}", typeof(RectTransform));
                markerObject.transform.SetParent(_image.transform, false);
                Canvas canvas = markerObject.AddComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = 150;
                CombatFeedbackMarker marker = markerObject.AddComponent<CombatFeedbackMarker>();
                marker.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                marker.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                marker.rectTransform.sizeDelta = new Vector2(28.0f, 28.0f);
                marker.raycastTarget = false;
                marker.ResetResult();
                _markers[index] = marker;
            }
        }

        /// <summary>
        /// 全発動元のマーカーを解除します。
        /// </summary>
        private void ResetFeedbackMarkers()
        {
            foreach (CombatFeedbackMarker marker in _markers)
            {
                marker?.ResetResult();
            }
        }
    }
}
