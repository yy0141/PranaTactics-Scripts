using System;

namespace PranaTactics.UI.Screens.Training
{
    /// <summary>
    /// 訓練中の選択可否と再生成要求を管理します。
    /// </summary>
    public sealed class TrainingCharacterSelectionPresenter
    {
        private readonly Func<string, bool> _requestRespawn;

        public bool IsChanging { get; private set; }
        public string Status { get; private set; }

        /// <summary>
        /// 既存の再生成処理を受け取ります。
        /// </summary>
        public TrainingCharacterSelectionPresenter(Func<string, bool> requestRespawn)
        {
            _requestRespawn = requestRespawn ?? throw new ArgumentNullException(nameof(requestRespawn));
            Reset();
        }

        /// <summary>
        /// 選択の成功時だけ連続入力を停止します。
        /// </summary>
        public bool TrySelect(string character)
        {
            if (IsChanging)
            {
                return false;
            }

            if (!_requestRespawn(character))
            {
                Status = "キャラクターを変更できませんでした。再度選択してください。";
                return false;
            }

            IsChanging = true;
            return true;
        }

        /// <summary>
        /// 再表示に向けて選択状態を戻します。
        /// </summary>
        public void Reset()
        {
            IsChanging = false;
            Status = "使用するキャラクターを選択してください。訓練中は F2 で変更できます。";
        }
    }
}
