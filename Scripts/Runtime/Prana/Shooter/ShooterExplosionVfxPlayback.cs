using System;
using UnityEngine;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 爆発粒子とシェーダーの経過時間を固定刻みで進め、描画フレームレートによる差を抑えます。
    /// </summary>
    [DisallowMultipleComponent]
    internal sealed class ShooterExplosionVfxPlayback : MonoBehaviour
    {
        /// <summary>
        /// 全PCで共通に使用する一秒あたりのシミュレーション回数です。
        /// </summary>
        internal const int k_StepsPerSecond = 30;
        private const int k_MaxStepsPerFrame = 3;

        /// <summary>
        /// 描画へ渡す爆発開始からの経過秒数の識別子です。
        /// </summary>
        private static readonly int s_ageId = Shader.PropertyToID("_ExplosionAge");

        /// <summary>
        /// 自動再生せずに更新する爆発粒子です。
        /// </summary>
        private ParticleSystem _sparks;
        private int _sparkEndStep;

        /// <summary>
        /// 粒子ごとの描画設定を保持するレンダラーです。
        /// </summary>
        private Renderer[] _renderers;

        /// <summary>
        /// 色や煙の設定を保持したまま経過時間を更新する描画パラメーターです。
        /// </summary>
        private MaterialPropertyBlock[] _properties;

        /// <summary>
        /// スケール済みゲーム時間での生成時刻です。
        /// </summary>
        private double _startedAt;

        /// <summary>
        /// すでに実行した固定刻みの数です。
        /// </summary>
        private int _simulatedSteps;

        internal double AgeSeconds => Time.timeAsDouble - _startedAt;

        /// <summary>
        /// 粒子の初期状態と描画パラメーターを保存し、手動再生を開始します。
        /// </summary>
        internal void Initialize(ParticleSystem sparks, Renderer[] billboards)
        {
            _sparks = sparks;
            _sparkEndStep = Mathf.CeilToInt(sparks.main.duration * k_StepsPerSecond) + 1;
            _renderers = billboards;
            _properties = new MaterialPropertyBlock[billboards.Length];
            _startedAt = Time.timeAsDouble;
            _simulatedSteps = 0;

            for (int i = 0; i < billboards.Length; i++)
            {
                _properties[i] = new MaterialPropertyBlock();
                _renderers[i].GetPropertyBlock(_properties[i]);
            }

            _sparks.Simulate(0.0f, false, true, false);
            UpdateShaderAge();
        }

        /// <summary>
        /// 描画前に粒子を進め、フレーム停止後も一度に処理する刻み数を制限します。
        /// </summary>
        private void LateUpdate()
        {
            int targetSteps = (int)Math.Floor(AgeSeconds * k_StepsPerSecond);
            AdvanceToStep(Math.Min(targetSteps, _simulatedSteps + k_MaxStepsPerFrame));
        }

        /// <summary>
        /// 指定された経過時間まで未実行の刻みを順番に実行します。
        /// </summary>
        /// <remarks>
        /// Simulateは粒子を一時停止状態にするため、Unityによる自動更新は併用しません。
        /// エディターの検証では、描画フレームの上限を外して任意の時刻へ進めます。
        /// </remarks>
        /// <param name="elapsedSeconds">
        /// 爆発生成からのスケール済みゲーム内秒数です。
        /// </param>
        internal void SimulateTo(double elapsedSeconds)
        {
            AdvanceToStep((int)Math.Floor(Math.Max(0.0, elapsedSeconds) * k_StepsPerSecond));
        }

        /// <summary>
        /// 粒子を指定された刻みまで進め、進捗が変わったときだけ描画を更新します。
        /// </summary>
        private void AdvanceToStep(int targetSteps)
        {
            if (_sparks == null)
            {
                return;
            }

            if (_simulatedSteps >= targetSteps)
            {
                return;
            }

            int sparkTargetStep = Math.Min(targetSteps, _sparkEndStep);
            while (_simulatedSteps < sparkTargetStep)
            {
                _sparks.Simulate(1.0f / k_StepsPerSecond, false, false, false);
                _simulatedSteps++;
            }

            _simulatedSteps = targetSteps;
            UpdateShaderAge();
        }

        /// <summary>
        /// 炎から煙への変化を粒子と同じシミュレーション時刻に合わせます。
        /// </summary>
        private void UpdateShaderAge()
        {
            float age = (float)_simulatedSteps / k_StepsPerSecond;
            for (int i = 0; i < _renderers.Length; i++)
            {
                _properties[i].SetFloat(s_ageId, age);
                _renderers[i].SetPropertyBlock(_properties[i]);
            }
        }
    }
}
