using UnityEngine;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 標準的な近接攻撃として生成されるプラーナです。
    /// </summary>
    /// <remarks>
    /// 移動、命中、シールド判定および破棄処理は、
    /// <see cref="AttackerPranaBase"/>の実装をそのまま使用します。
    /// </remarks>
    public sealed class AttackerPrana : AttackerPranaBase
    {
        /// <summary>
        /// 武器につながった斬撃VFXと、その軌道上の接触処理を開始します。
        /// </summary>
        protected override void OnInitialized()
        {
            base.OnInitialized();
            AttackerSlashVfx slash = GetComponent<AttackerSlashVfx>();
            if (slash == null)
            {
                throw new MissingComponentException("AttackerにはAttackerSlashVfxが必要です。");
            }

            slash.Initialize(this, Context);
        }
    }
}
