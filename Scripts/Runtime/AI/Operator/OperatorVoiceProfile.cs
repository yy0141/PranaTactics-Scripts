using System;
using UnityEngine;

namespace PranaTactics.AI.Operator
{
    /// <summary>
    /// オペレーターの音声素材と発話間隔を設定します。
    /// </summary>
    [CreateAssetMenu(fileName = "OperatorVoiceProfile", menuName = "Prana Tactics/AI/Operator Voice Profile")]
    public sealed class OperatorVoiceProfile : ScriptableObject
    {
        /// <summary>
        /// 台詞の種類と音声素材の対応です。
        /// </summary>
        [Serializable]
        private sealed class VoiceLine
        {
            /// <summary>
            /// 音声を使用する戦闘通知の種類です。
            /// </summary>
            [SerializeField]
            private OperatorNoticeKind _kind;

            /// <summary>
            /// 通知時に1回再生する音声素材です。
            /// </summary>
            [SerializeField]
            private AudioClip _clip;

            public OperatorNoticeKind Kind => _kind;
            public AudioClip Clip => _clip;
        }

        /// <summary>
        /// 通知の種類ごとに使用する音声です。
        /// </summary>
        [SerializeField]
        private VoiceLine[] _lines = Array.Empty<VoiceLine>();

        /// <summary>
        /// オペレーター音声の基準音量です。
        /// </summary>
        [SerializeField, Range(0.0f, 1.0f)]
        private float _volume = 1.0f;

        public float SpeechGap => (float)OperatorSpeechQueue.MinimumSpeechGapSeconds;
        public float Volume => Mathf.Clamp01(_volume);

        /// <summary>
        /// 指定した通知に対応する音声素材を取得します。
        /// </summary>
        public AudioClip GetClip(OperatorNoticeKind kind)
        {
            return FindLine(kind)?.Clip;
        }

        /// <summary>
        /// 音声が完了するまでの秒数を取得します。
        /// </summary>
        public float GetDuration(OperatorNoticeKind kind)
        {
            AudioClip clip = GetClip(kind);
            return clip != null ? clip.length : 0.0f;
        }

        /// <summary>
        /// 種類と一致する最初の台詞設定を取得します。
        /// </summary>
        private VoiceLine FindLine(OperatorNoticeKind kind)
        {
            if (_lines != null)
            {
                foreach (VoiceLine line in _lines)
                {
                    if (line != null && line.Kind == kind)
                    {
                        return line;
                    }
                }
            }
            return null;
        }
    }
}
