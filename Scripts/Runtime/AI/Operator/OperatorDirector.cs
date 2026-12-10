using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Audio;
using PranaTactics.GameFlow;
using PranaTactics.Match;
using PranaTactics.Match.Phases;
using PranaTactics.Networking;
using PranaTactics.Unit;

namespace PranaTactics.AI.Operator
{
    /// <summary>
    /// Micro中のチーム専属オペレーターと、ローカルの音声再生を管理します。
    /// </summary>
    /// <remarks>
    /// オンラインの判断はホストだけが行い、クライアントは確定した発話だけを再生します。
    /// ソロでは操作中のプレイヤーを支援対象とし、味方AIの視認情報も利用します。
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class OperatorDirector : MonoBehaviour
    {
        /// <summary>
        /// 通知の種類に対応する音声素材と再生設定です。
        /// </summary>
        [SerializeField]
        private OperatorVoiceProfile _voiceProfile;

        /// <summary>
        /// チームごとに1体だけ割り当てるオペレーターです。
        /// </summary>
        private readonly Dictionary<int, TeamOperatorAgent> _operators = new();

        /// <summary>
        /// 視認、命中予測、兵装と潜伏推定を読み取る境界です。
        /// </summary>
        private readonly OperatorObservationProvider _observations = new();

        /// <summary>
        /// 受信した発話とローカルでの有効期限です。
        /// </summary>
        private readonly Queue<(OperatorNotice Notice, double ExpiresAt)> _playback = new();

        /// <summary>
        /// 発話内容の配送とホスト権限の確認を担当します。
        /// </summary>
        private OperatorNoticeTransport _transport;

        /// <summary>
        /// 次に戦術判断を更新する時刻です。
        /// </summary>
        private double _nextEvaluation;

        /// <summary>
        /// ローカルの発話と間隔が終了する時刻です。
        /// </summary>
        private double _playbackUntil;

        /// <summary>
        /// 実際の音声終了を検出して、終了後6秒を確保するための状態です。
        /// </summary>
        private bool _wasVoicePlaying;

        /// <summary>
        /// 最後に処理した戦闘のターンです。
        /// </summary>
        private int _turn = -1;

        /// <summary>
        /// ソロの支援対象です。
        /// </summary>
        private int _focusId = -1;

        /// <summary>
        /// ローカルが所属するチームです。
        /// </summary>
        private int _listenerTeam = -1;

        /// <summary>
        /// ホストが発話に割り当てる連番です。
        /// </summary>
        private int _sequence;

        /// <summary>
        /// 最後に受信した連番とホストです。
        /// </summary>
        private int _lastSequence;
        private int _lastSourceId = int.MinValue;

        /// <summary>
        /// 前フレームに戦闘支援を実行していた状態です。
        /// </summary>
        private bool _wasActive;
        private bool _hadAuthority;

        /// <summary>
        /// 通信と戦闘観測の受信を開始します。
        /// </summary>
        private void OnEnable()
        {
            if (_voiceProfile == null)
            {
                _voiceProfile = Resources.Load<OperatorVoiceProfile>("Operator/DefaultOperatorVoiceProfile");
            }
            _transport = new OperatorNoticeTransport();
            _transport.NoticeReceived += OnNoticeReceived;
        }

        /// <summary>
        /// すべての受信購読と再生を終了します。
        /// </summary>
        private void OnDisable()
        {
            if (_transport != null)
            {
                _transport.NoticeReceived -= OnNoticeReceived;
                _transport.Dispose();
                _transport = null;
            }
            ResetSession();
        }

        /// <summary>
        /// フェイズと操作対象を確認し、チーム単位の判断と直列再生を進めます。
        /// </summary>
        private void Update()
        {
            _transport.Refresh();
            UnitManager units = UnitManager.Instance;
            MatchPhaseManager phases = MatchPhaseManager.Instance;
            bool active = _voiceProfile != null && units != null &&
                phases != null && phases.CurrentPhase == MatchPhase.Micro;
            if (!active)
            {
                if (_wasActive)
                {
                    ResetSession();
                }
                return;
            }

            int turn = MatchManager.Instance != null ? MatchManager.Instance.CurrentTurn : 0;
            int focus = GameFlowManager.Instance != null && GameFlowManager.Instance.IsSoloPlay
                ? units.ControlledUnitId : -1;
            int listenerTeam = units.LocalUnit != null ? units.LocalUnit.GetTeamId() : _listenerTeam;
            if (listenerTeam < 0 && NetworkServiceLocator.Online != null)
            {
                listenerTeam = OnlinePlayerUtility.GetTeamId(units.LocalPlayerId);
            }
            if (!_wasActive || _turn != turn || _focusId != focus || _listenerTeam != listenerTeam ||
                _hadAuthority != _transport.HasAuthority)
            {
                ResetSession();
                _turn = turn;
                _focusId = focus;
                _listenerTeam = listenerTeam;
                _hadAuthority = _transport.HasAuthority;
                _wasActive = true;
            }

            double now = Time.unscaledTimeAsDouble;
            if (now >= _nextEvaluation)
            {
                _nextEvaluation = now + 0.2;
                if (_transport.HasAuthority)
                {
                    EvaluateTeams(units, now);
                }
                else if (_listenerTeam >= 0)
                {
                    _observations.Build(units, _listenerTeam, _focusId, now);
                }
            }
            PlayNext(now);
        }

        /// <summary>
        /// 各チームへ1体ずつ担当を割り当て、共有情報を渡します。
        /// </summary>
        private void EvaluateTeams(UnitManager units, double now)
        {
            foreach (UnitBehavior unit in units.GetAllUnitBehaviors())
            {
                if (unit == null || (_focusId >= 0 && unit.GetTeamId() != _listenerTeam))
                {
                    continue;
                }
                int teamId = unit.GetTeamId();
                if (!_operators.ContainsKey(teamId))
                {
                    _operators.Add(teamId, new TeamOperatorAgent(teamId, _focusId));
                }
            }
            foreach (var pair in _operators)
            {
                TeamOperatorAgent agent = pair.Value;
                agent.Evaluate(_observations.Build(units, pair.Key, _focusId, now), now);
                if (agent.TryTake(now, kind => _voiceProfile.GetClip(kind) != null, out OperatorNotice notice))
                {
                    notice.Turn = _turn;
                    notice.Sequence = ++_sequence;
                    agent.Reserve(now, _voiceProfile.GetDuration(notice.Kind));
                    _transport.Broadcast(notice, units);
                }
            }
        }

        /// <summary>
        /// 自チームの現在のターンに属する通知だけを重複なく受信します。
        /// </summary>
        private void OnNoticeReceived(OperatorNotice notice)
        {
            if (!_wasActive || notice.TeamId != _listenerTeam || notice.Turn != _turn ||
                MatchPhaseManager.Instance == null || MatchPhaseManager.Instance.CurrentPhase != MatchPhase.Micro)
            {
                return;
            }
            if (notice.SourceId == _lastSourceId && notice.Sequence <= _lastSequence)
            {
                return;
            }
            _lastSourceId = notice.SourceId;
            _lastSequence = notice.Sequence;
            if (_playback.Count >= 8)
            {
                _playback.Dequeue();
            }
            _playback.Enqueue((notice, Time.unscaledTimeAsDouble + 4.0));
        }

        /// <summary>
        /// 1つの専用音源から、前の発話が完了した後に次の音声を再生します。
        /// </summary>
        private void PlayNext(double now)
        {
            SoundManager sound = SoundManager.Instance;
            if (sound == null || !sound.isActiveAndEnabled)
            {
                return;
            }
            if (sound.IsOperatorVoicePlaying)
            {
                _wasVoicePlaying = true;
                return;
            }
            if (_wasVoicePlaying)
            {
                _wasVoicePlaying = false;
                _playbackUntil = System.Math.Max(_playbackUntil, now + _voiceProfile.SpeechGap);
            }
            if (now < _playbackUntil)
            {
                return;
            }
            while (_playback.Count > 0)
            {
                var pending = _playback.Dequeue();
                if (pending.ExpiresAt <= now || !IsPlaybackRelevant(pending.Notice, now))
                {
                    continue;
                }
                float duration = _voiceProfile.GetDuration(pending.Notice.Kind);
                sound?.PlayOperatorVoice(_voiceProfile.GetClip(pending.Notice.Kind), _voiceProfile.Volume);
                _wasVoicePlaying = sound.IsOperatorVoicePlaying;
                _playbackUntil = now + duration + _voiceProfile.SpeechGap;
                break;
            }
        }

        /// <summary>
        /// 配送後や音声待機中に解消した危険を、実際の再生直前にも除外します。
        /// </summary>
        private bool IsPlaybackRelevant(OperatorNotice notice, double now)
        {
            UnitManager units = UnitManager.Instance;
            if (units == null || _voiceProfile.GetClip(notice.Kind) == null)
            {
                return false;
            }
            List<OperatorRisk> risks = _observations.Build(units, _listenerTeam, _focusId, now);
            return risks.Exists(risk => risk.Notice.Kind == notice.Kind && risk.Notice.SubjectId == notice.SubjectId) &&
                !risks.Exists(risk => _voiceProfile.GetClip(risk.Notice.Kind) != null &&
                    OperatorSpeechQueue.GetPriority(risk.Notice.Kind) > OperatorSpeechQueue.GetPriority(notice.Kind));
        }

        /// <summary>
        /// フェイズをまたぐ発話と観測履歴を破棄し、音量を復元します。
        /// </summary>
        private void ResetSession()
        {
            _operators.Clear();
            _observations.Reset();
            _playback.Clear();
            _nextEvaluation = 0.0;
            _playbackUntil = 0.0;
            _wasVoicePlaying = false;
            _lastSequence = 0;
            _lastSourceId = int.MinValue;
            _wasActive = false;
            _listenerTeam = -1;
            SoundManager.Instance?.StopOperatorVoice();
        }
    }
}
