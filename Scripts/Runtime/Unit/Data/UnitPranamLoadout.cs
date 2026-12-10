using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Pranam;

namespace PranaTactics.Unit
{
    /// <summary>
    /// 生成するUnitだけに適用する装備を保持し、キャラクターアセットを変更せずに差し替えます。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UnitPranamLoadout : MonoBehaviour
    {
        /// <summary>
        /// MainとSubの兵装を保持する生成時の装備です。
        /// </summary>
        private List<List<PranamData>> _pranams;

        /// <summary>
        /// 兵装の初期化前にMainとSubの先頭スロットを指定します。
        /// </summary>
        public void Configure(PranamData main, PranamData sub)
        {
            _pranams = new List<List<PranamData>>
            {
                new List<PranamData> { main },
                new List<PranamData> { sub }
            };
        }

        /// <summary>
        /// 複数スロットの撮影装備をコピーし、呼び出し元の一覧から独立して保持します。
        /// </summary>
        public void ConfigureSlots(IReadOnlyList<PranamData> main, IReadOnlyList<PranamData> sub)
        {
            if (main == null || sub == null || main.Count == 0 || sub.Count == 0)
            {
                throw new System.ArgumentException("MainとSubには1個以上のスロットが必要です。");
            }
            _pranams = new List<List<PranamData>>
            {
                new List<PranamData>(main),
                new List<PranamData>(sub)
            };
        }

        /// <summary>
        /// 初期化用の独立した装備一覧を取得します。
        /// </summary>
        public List<List<PranamData>> CreatePranamLists()
        {
            if (_pranams == null)
            {
                throw new System.InvalidOperationException("Unit生成前に装備を設定してください。");
            }

            return new List<List<PranamData>>
            {
                new List<PranamData>(_pranams[0]),
                new List<PranamData>(_pranams[1])
            };
        }
    }
}
