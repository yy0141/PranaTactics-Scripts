using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Audio
{
    /// <summary>
    /// オペレーターの単一音源と、発話中の効果音・BGMの減衰を管理します。
    /// </summary>
    public sealed partial class SoundManager
    {
        /// <summary>
        /// 他の効果音のプールと独立した2Dの音声再生枠です。
        /// </summary>
        private AudioSource _operatorVoiceSource;

        /// <summary>
        /// 音声再生中に音量を調整する効果音と設定前の基準音量です。
        /// </summary>
        private readonly Dictionary<AudioSource, float> _operatorDuckSources = new();

        /// <summary>
        /// オペレーター音声の基準音量です。
        /// </summary>
        private float _operatorVoiceVolume;

        /// <summary>
        /// 音声の聞き取りを補助する効果音の音量比率です。
        /// </summary>
        private float _operatorWorldGain = 1.0f;

        /// <summary>
        /// 音声の聞き取りを補助するBGMの音量比率です。
        /// </summary>
        private float _operatorBgmGain = 1.0f;

        public bool IsOperatorVoicePlaying => _operatorVoiceSource != null && _operatorVoiceSource.isPlaying;

        /// <summary>
        /// 再生中の音声がない場合に限り、割り当てられた台詞を再生します。
        /// </summary>
        /// <remarks>
        /// 音声は固定ピッチの単一AudioSourceで再生し、PlayOneShotを使用しません。
        /// 命中確認音と被弾の専用警告音は減衰せずに保持します。
        /// </remarks>
        public void PlayOperatorVoice(AudioClip clip, float volume)
        {
            if (!isActiveAndEnabled || clip == null || IsOperatorVoicePlaying ||
                _operatorVoiceSource == null || _masterVolume <= 0.0f || _seMasterVolume <= 0.0f)
            {
                return;
            }
            _operatorVoiceVolume = Mathf.Clamp01(volume);
            _operatorVoiceSource.clip = clip;
            _operatorVoiceSource.pitch = 1.0f;
            _operatorVoiceSource.volume = _operatorVoiceVolume * _masterVolume * _seMasterVolume;
            _operatorVoiceSource.Play();
            ApplyFeedbackVolumes(Time.unscaledTimeAsDouble);
        }

        /// <summary>
        /// 発話を止めて、影響を受けた効果音とBGMの音量を復元します。
        /// </summary>
        public void StopOperatorVoice()
        {
            _operatorVoiceSource?.Stop();
            ApplyFeedbackVolumes(Time.unscaledTimeAsDouble);
        }

        /// <summary>
        /// 現在の発話状態とユーザー音量を、再生中の効果音へ適用します。
        /// </summary>
        private void RefreshOperatorVolumes()
        {
            bool isAudible = IsOperatorVoicePlaying && _operatorVoiceVolume > 0.0f &&
                _masterVolume > 0.0f && _seMasterVolume > 0.0f;
            _operatorWorldGain = isAudible ? 0.5f : 1.0f;
            _operatorBgmGain = isAudible ? 0.35f : 1.0f;
            if (_operatorVoiceSource != null)
            {
                _operatorVoiceSource.volume = _operatorVoiceVolume * _masterVolume * _seMasterVolume;
            }
            foreach (KeyValuePair<AudioSource, float> entry in _operatorDuckSources)
            {
                if (entry.Key != null)
                {
                    entry.Key.volume = entry.Value * _masterVolume * _seMasterVolume * _operatorWorldGain;
                }
            }
        }
    }
}
