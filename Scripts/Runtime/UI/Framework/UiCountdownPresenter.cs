using System;

using PranaTactics.Match;

namespace PranaTactics.UI
{
    /// <summary>
    /// UIで共有するカウントダウンの表示値と終了通知を管理します。
    /// </summary>
    public sealed class UiCountdownPresenter
    {
        private readonly Action<string, float> _render;
        private readonly Action<bool> _setEnded;
        private readonly Action _completed;
        private MatchTimer _timer;
        private int _duration;

        public float RemainingSeconds => _timer?.RemainingSeconds ?? 0.0f;

        /// <summary>
        /// 描画、既存ゲーム状態と終了通知の接続先を受け取ります。
        /// </summary>
        /// <param name="render">
        /// 残り秒数の文字列と、開始時に対する残り時間の割合を描画する処理です。
        /// </param>
        public UiCountdownPresenter(Action<string, float> render, Action<bool> setEnded, Action completed)
        {
            _render = render ?? throw new ArgumentNullException(nameof(render));
            _setEnded = setEnded ?? throw new ArgumentNullException(nameof(setEnded));
            _completed = completed ?? throw new ArgumentNullException(nameof(completed));
        }

        /// <summary>
        /// 古いタイマーを解除して残り時間を初期表示します。
        /// </summary>
        public void Set(int duration)
        {
            Stop();
            _setEnded(false);
            _duration = Math.Max(0, duration);
            _timer = new MatchTimer(_duration);
            _timer.TimeEnded += OnCompleted;
            Render();
        }

        /// <summary>
        /// フレームの経過時間を既存タイマーへ渡します。
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (_timer != null)
            {
                _timer.Tick(deltaTime);
                Render();
            }
        }

        /// <summary>
        /// 終了通知を解除し、残っている表示は維持します。
        /// </summary>
        public void Stop()
        {
            if (_timer != null)
            {
                _timer.TimeEnded -= OnCompleted;
                _timer = null;
            }
        }

        /// <summary>
        /// 現在値だけを描画先へ渡します。
        /// </summary>
        private void Render()
        {
            if (_timer != null)
            {
                _render(_timer.RemainingTime.ToString(), _duration > 0 ? _timer.RemainingSeconds / _duration : 0.0f);
            }
        }

        /// <summary>
        /// 表示、ゲーム状態、外部通知の順序を維持して終了します。
        /// </summary>
        private void OnCompleted()
        {
            Stop();
            _render("0", 0.0f);
            _setEnded(true);
            _completed();
        }
    }
}
