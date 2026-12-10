using System;
using System.Collections.Generic;
using UnityEngine;

using PranaTactics.Pranam;

namespace PranaTactics.UI.Screens.PranamProfile
{
    /// <summary>
    /// Editorで自動収集した兵装データをビルド環境のプロフィールへ提供します。
    /// </summary>
    public sealed class PranamProfileRegistry : ScriptableObject
    {
        /// <summary>
        /// 自動生成カタログを読み込むResources内のパスです。
        /// </summary>
        public const string ResourcePath = "UI/PranamProfileRegistry";

        /// <summary>
        /// プロジェクト内の兵装データへの参照です。
        /// </summary>
        [SerializeField]
        private PranamData[] _weapons = Array.Empty<PranamData>();

        public IReadOnlyList<PranamData> Weapons => _weapons;
    }
}
