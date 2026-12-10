using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

using PranaTactics.Match.Solo.Formation;
using PranaTactics.Unit;

namespace PranaTactics.UI.Screens.Formation
{
    /// <summary>
    /// 現在の編成に必要な動画の初回フレームを準備し、ロビーカードのループ再生を管理します。
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class LobbyPortraitPlayback : MonoBehaviour
    {
        /// <summary>
        /// 動画の準備に失敗しても遷移を止めない待機秒数の上限です。
        /// </summary>
        internal const float k_MaximumPreparationSeconds = 2.0f;

        /// <summary>
        /// ロビーを読み込む前に作成し、遷移後も引き継ぐ再生セッションです。
        /// </summary>
        private static LobbyPortraitPlayback s_session;

        /// <summary>
        /// 現編成と切り替え先に必要なプレイヤーです。並べ替えでは停止しません。
        /// </summary>
        private readonly Dictionary<VideoClip, VideoPlayer> _players = new();

        /// <summary>
        /// 再生を開始して最初のフレームが到着したプレイヤーです。
        /// </summary>
        private readonly HashSet<VideoPlayer> _ready = new();

        /// <summary>
        /// 再生に失敗し、静止画へ切り替えたプレイヤーです。
        /// </summary>
        private readonly HashSet<VideoPlayer> _failed = new();

        /// <summary>
        /// カードに表示する現在の編成の動画です。切り替え先は先頭フレームで停止します。
        /// </summary>
        private readonly HashSet<VideoClip> _currentClips = new();

        /// <summary>
        /// 表示を維持したまま準備している保存枠です。
        /// </summary>
        private int _pendingPreset = -1;

        /// <summary>
        /// ロビー内での保存枠切り替えが待機できる期限です。
        /// </summary>
        private float _presetDeadline;

        /// <summary>
        /// 現在の編成の動画を差分更新するための作業用集合です。
        /// </summary>
        private readonly HashSet<VideoClip> _requested = new();

        /// <summary>
        /// 編成から外れた動画の作業用一覧です。
        /// </summary>
        private readonly List<VideoClip> _removed = new();

        /// <summary>
        /// カードが表示されている間だけ、準備済みの動画を再生します。
        /// </summary>
        private bool _visible;

        internal static LobbyPortraitPlayback Session => s_session;
        internal bool IsSettled => _ready.Count + _failed.Count == _players.Count;

        /// <summary>
        /// ロビーのシーン読み込みに先立って、選択中の編成の先頭フレームを要求します。
        /// </summary>
        internal static LobbyPortraitPlayback BeginSession()
        {
            if (s_session == null)
            {
                var host = new GameObject("Lobby Portrait Playback");
                DontDestroyOnLoad(host);
                s_session = host.AddComponent<LobbyPortraitPlayback>();
            }

            return s_session;
        }

        /// <summary>
        /// 編成画面からすぐに戻る場合も、上限時間まで初回フレームを待機します。
        /// </summary>
        internal static IEnumerator WaitForFirstFrames()
        {
            float deadline = Time.realtimeSinceStartup + k_MaximumPreparationSeconds;
            while (s_session != null && !s_session.IsSettled && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
        }

        /// <summary>
        /// ロビーから離れるときに動画の読み込みとデコードを停止します。
        /// </summary>
        internal static void EndSession()
        {
            if (s_session == null)
            {
                return;
            }

            s_session.enabled = false;
            Destroy(s_session.gameObject);
            s_session = null;
        }

        /// <summary>
        /// ロビーを直接開いた場合も、現在の編成から動画の準備を開始します。
        /// </summary>
        private void OnEnable()
        {
            SoloFormationService.Changed += RefreshFormation;
            RefreshFormation();
        }

        /// <summary>
        /// 編成変更の購読と動画リソースを解放します。
        /// </summary>
        private void OnDisable()
        {
            SoloFormationService.Changed -= RefreshFormation;
            foreach (VideoPlayer player in _players.Values)
            {
                ReleasePlayer(player);
            }

            _players.Clear();
            _ready.Clear();
            _failed.Clear();
            _currentClips.Clear();
            _pendingPreset = -1;
            _visible = false;
        }

        /// <summary>
        /// 保存枠の表示を維持したまま、切り替え先の初回フレームを準備します。
        /// </summary>
        internal void RequestPreset(int preset)
        {
            _pendingPreset = preset;
            _presetDeadline = Time.realtimeSinceStartup + k_MaximumPreparationSeconds;
            RefreshFormation();
            ApplyPreparedPreset();
        }

        /// <summary>
        /// 切り替え先の準備後、または待機上限で選択を確定します。
        /// </summary>
        private void Update()
        {
            ApplyPreparedPreset();
        }

        /// <summary>
        /// 準備したカードと編成の保存を同時に切り替えます。
        /// </summary>
        private void ApplyPreparedPreset()
        {
            if (_pendingPreset < 0 || (!IsSettled && Time.realtimeSinceStartup < _presetDeadline))
            {
                return;
            }

            int preset = _pendingPreset;
            _pendingPreset = -1;
            SoloFormationService.SelectPreset(preset);
        }

        /// <summary>
        /// 編成に残る動画は保持し、新しく入った動画だけを非同期で準備します。
        /// </summary>
        private void RefreshFormation()
        {
            SoloFormationCatalog catalog = SoloFormationService.Catalog;
            if (catalog == null || catalog.Characters.Count < SoloFormationBook.k_MemberCount)
            {
                return;
            }

            SoloFormationBook book = SoloFormationService.Book;
            _currentClips.Clear();
            AddClips(book.Members, catalog, _currentClips);
            _requested.Clear();
            _requested.UnionWith(_currentClips);
            if (_pendingPreset >= 0)
            {
                AddClips(book.GetMembers(_pendingPreset), catalog, _requested);
            }

            _removed.Clear();
            foreach (VideoClip clip in _players.Keys)
            {
                if (!_requested.Contains(clip))
                {
                    _removed.Add(clip);
                }
            }

            foreach (VideoClip clip in _removed)
            {
                VideoPlayer player = _players[clip];
                _players.Remove(clip);
                _ready.Remove(player);
                _failed.Remove(player);
                ReleasePlayer(player);
            }

            foreach (VideoClip clip in _requested)
            {
                if (!_players.ContainsKey(clip))
                {
                    Prepare(clip);
                }
            }

            if (_visible)
            {
                PlayCurrentClips();
            }
        }

        /// <summary>
        /// 編成メンバーに登録された動画だけを収集します。
        /// </summary>
        private static void AddClips(
            IReadOnlyList<string> members, SoloFormationCatalog catalog, HashSet<VideoClip> clips)
        {
            foreach (string member in members)
            {
                UnitParams character = catalog.Find(member);
                if (character != null && character.FormationPortraitVideo != null)
                {
                    clips.Add(character.FormationPortraitVideo);
                }
            }
        }

        /// <summary>
        /// VideoClipを無音で準備し、最初のデコード済みフレームを受け取ります。
        /// </summary>
        private void Prepare(VideoClip clip)
        {
            VideoPlayer player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.renderMode = VideoRenderMode.APIOnly;
            player.source = VideoSource.VideoClip;
            player.clip = clip;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.isLooping = true;
            player.waitForFirstFrame = true;
            player.skipOnDrop = true;
            player.sendFrameReadyEvents = true;
            player.prepareCompleted += OnPrepared;
            player.frameReady += OnFirstFrame;
            player.errorReceived += OnError;
            _players.Add(clip, player);
            player.Prepare();
        }

        /// <summary>
        /// デコーダーの準備が終わった動画から、先頭フレームの取得を開始します。
        /// </summary>
        private void OnPrepared(VideoPlayer player)
        {
            player.Play();
        }

        /// <summary>
        /// 先頭フレームを保持し、カードが隠れている間のデコードを止めます。
        /// </summary>
        private void OnFirstFrame(VideoPlayer player, long frameIndex)
        {
            if (player.texture == null)
            {
                return;
            }

            _ready.Add(player);
            player.sendFrameReadyEvents = false;
            if (!_visible || !_currentClips.Contains(player.clip))
            {
                player.Pause();
            }
        }

        /// <summary>
        /// デコードに失敗した動画はカードの静止画へ戻し、遷移を妨げないようにします。
        /// </summary>
        private void OnError(VideoPlayer player, string message)
        {
            _ready.Remove(player);
            _failed.Add(player);
            player.sendFrameReadyEvents = false;
            string clipName = player.clip != null ? player.clip.name : string.Empty;
            player.Stop();
            Debug.LogWarning($"ロビーのカード動画を再生できません: {clipName}: {message}", this);
        }

        /// <summary>
        /// カードの表示に合わせて準備済み動画を再生または一時停止します。
        /// </summary>
        internal void SetVisible(bool visible)
        {
            if (_visible == visible)
            {
                return;
            }

            _visible = visible;
            if (visible)
            {
                PlayCurrentClips();
                return;
            }

            foreach (VideoPlayer player in _ready)
            {
                player.Pause();
            }
        }

        /// <summary>
        /// 初回フレームが用意された表示対象だけを再生します。
        /// </summary>
        private void PlayCurrentClips()
        {
            foreach (VideoPlayer player in _ready)
            {
                if (!player.isPlaying && _currentClips.Contains(player.clip))
                {
                    player.Play();
                }
            }
        }

        /// <summary>
        /// 初回フレームが届くまで静止画を維持できるよう、準備完了時だけテクスチャを返します。
        /// </summary>
        internal Texture GetTexture(VideoClip clip)
        {
            return clip != null && _players.TryGetValue(clip, out VideoPlayer player) && _ready.Contains(player)
                ? player.texture : null;
        }

        /// <summary>
        /// イベントを解除してからプレイヤーを停止し、破棄します。
        /// </summary>
        private void ReleasePlayer(VideoPlayer player)
        {
            player.prepareCompleted -= OnPrepared;
            player.frameReady -= OnFirstFrame;
            player.errorReceived -= OnError;
            player.sendFrameReadyEvents = false;
            player.Stop();
            Destroy(player);
        }
    }
}
