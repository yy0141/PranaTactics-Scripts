namespace PranaTactics.Unit.Movement
{
    /// <summary>
    /// 同じ目的地への移動が進まない時間を計測し、復旧の実行間隔を制限します。
    /// </summary>
    internal sealed class MicroMovementRecovery
    {
        /// <summary>
        /// 復旧を開始するまでの停止時間です。
        /// </summary>
        private const float k_StallTimeoutSeconds = 2.0f;

        /// <summary>
        /// 停止時間を計測中の目的地です。
        /// </summary>
        private long? _destination;

        /// <summary>
        /// 有効な移動条件で進捗がなかった累積時間です。
        /// </summary>
        private float _stalledSeconds;

        /// <summary>
        /// 移動可能な更新の経過時間から、同じ目的地への復旧が必要か判定します。
        /// </summary>
        /// <param name="madeProgress">
        /// 前回の更新から身体位置が変化したかどうかです。
        /// </param>
        public bool ShouldRecover(long destination, bool madeProgress, float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0.0f)
            {
                return false;
            }

            if (_destination != destination || madeProgress)
            {
                _destination = destination;
                _stalledSeconds = 0.0f;
            }

            if (madeProgress)
            {
                return false;
            }

            _stalledSeconds += seconds;
            if (_stalledSeconds < k_StallTimeoutSeconds)
            {
                return false;
            }

            _stalledSeconds = 0.0f;
            return true;
        }

        /// <summary>
        /// 停止・硬直・占有待ち・フェイズ終了の際に計測を破棄します。
        /// </summary>
        public void Reset()
        {
            _destination = null;
            _stalledSeconds = 0.0f;
        }
    }
}
