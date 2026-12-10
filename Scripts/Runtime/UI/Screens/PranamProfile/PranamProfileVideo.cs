using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// 兵装の使用動画を縦横比を維持して無音でループ再生します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PranamProfileVideo : MonoBehaviour
    {
        /// <summary>
        /// 動画フレームを表示する画像です。
        /// </summary>
        [SerializeField]
        private RawImage _image;

        /// <summary>
        /// 未登録、読み込み中、再生失敗の状態を表示します。
        /// </summary>
        [SerializeField]
        private TMP_Text _status;

        /// <summary>
        /// この画面だけで使用する動画プレイヤーです。
        /// </summary>
        private VideoPlayer _player;

        /// <summary>
        /// 動画を枠内へ収める縦横比設定です。
        /// </summary>
        private AspectRatioFitter _aspect;

        /// <summary>
        /// 現在選択されている動画です。
        /// </summary>
        private VideoClip _clip;

        /// <summary>
        /// 表示を再開した場合、選択済みの動画を再準備します。
        /// </summary>
        private void OnEnable()
        {
            if (_image == null || _status == null)
            {
                Debug.LogError("兵装動画の画像または状態表示が設定されていません。", this);
                enabled = false;
                return;
            }

            if (_player == null)
            {
                _player = gameObject.AddComponent<VideoPlayer>();
                _player.playOnAwake = false;
                _player.renderMode = VideoRenderMode.APIOnly;
                _player.source = VideoSource.VideoClip;
                _player.audioOutputMode = VideoAudioOutputMode.None;
                _player.isLooping = true;
                _player.waitForFirstFrame = true;
                _aspect = _image.GetComponent<AspectRatioFitter>();
                if (_aspect == null)
                {
                    _aspect = _image.gameObject.AddComponent<AspectRatioFitter>();
                }

                _aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            }

            BeginPlayback();
        }

        /// <summary>
        /// 選択した動画へ切り替え、同じ動画の再選択では再生を維持します。
        /// </summary>
        public void Show(VideoClip clip)
        {
            if (_clip == clip)
            {
                return;
            }

            _clip = clip;
            if (isActiveAndEnabled && _player != null)
            {
                BeginPlayback();
            }
        }

        /// <summary>
        /// 前の動画を停止し、登録されている動画を非同期で準備します。
        /// </summary>
        private void BeginPlayback()
        {
            StopPlayback();
            SetStatus(_clip == null ? "動画未登録" : "読み込み中…");
            if (_clip == null)
            {
                return;
            }

            _player.clip = _clip;
            _player.prepareCompleted += OnPrepared;
            _player.frameReady += OnFrameReady;
            _player.errorReceived += OnError;
            _player.sendFrameReadyEvents = true;
            _player.Prepare();
        }

        /// <summary>
        /// 準備した動画を先頭から再生します。
        /// </summary>
        private void OnPrepared(VideoPlayer player)
        {
            if (isActiveAndEnabled && player.clip == _clip)
            {
                player.Play();
            }
        }

        /// <summary>
        /// 最初のフレームが届いてから画像を表示し、以前の兵装の映像を残しません。
        /// </summary>
        private void OnFrameReady(VideoPlayer player, long frameIndex)
        {
            Texture texture = player.texture;
            if (!isActiveAndEnabled || player.clip != _clip || texture == null)
            {
                return;
            }

            _aspect.aspectRatio = texture.width / (float)Mathf.Max(1, texture.height);
            _image.texture = texture;
            _image.enabled = true;
            _status.gameObject.SetActive(false);
            player.sendFrameReadyEvents = false;
        }

        /// <summary>
        /// 動画の読み込みまたは再生に失敗した場合は状態表示へ戻します。
        /// </summary>
        private void OnError(VideoPlayer player, string message)
        {
            StopPlayback();
            SetStatus("動画を再生できません");
            Debug.LogWarning($"兵装の使用動画を再生できません: {message}", this);
        }

        /// <summary>
        /// 画面を閉じた場合に動画を停止し、イベント購読と画像参照を解除します。
        /// </summary>
        private void OnDisable()
        {
            StopPlayback();
        }

        /// <summary>
        /// 動画の切り替えや画面終了に伴う再生状態を破棄します。
        /// </summary>
        private void StopPlayback()
        {
            if (_player != null)
            {
                _player.prepareCompleted -= OnPrepared;
                _player.frameReady -= OnFrameReady;
                _player.errorReceived -= OnError;
                _player.sendFrameReadyEvents = false;
                _player.Stop();
                _player.clip = null;
            }

            if (_image != null)
            {
                _image.enabled = false;
                _image.texture = null;
            }
        }

        /// <summary>
        /// 動画の代わりに現在の状態を表示します。
        /// </summary>
        private void SetStatus(string text)
        {
            _status.text = text;
            _status.gameObject.SetActive(true);
        }
    }
}
