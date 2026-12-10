using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;

using PranaTactics.Editor.Validation;
using PranaTactics.Unit.Movement;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 新しい市街地に対して、縮尺変更後の身体寸法で全隣接移動を検証します。
    /// </summary>
    internal static class UrbanBattleMapValidation
    {
        /// <summary>
        /// 検証中に所有する独立地形です。
        /// </summary>
        private static MicroBattleMapFixture s_fixture;

        /// <summary>
        /// 全隣接ペアの反復実行です。
        /// </summary>
        private static MicroBoardMovementScan s_scan;

        /// <summary>
        /// 全7278方向を実地形モーターで検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Buildings/Validate Battle City Movement")]
        internal static void Start()
        {
            Dispose();
            try
            {
                s_fixture = new MicroBattleMapFixture(UrbanMapSurvey.k_ScenePath, LayerMask.GetMask("Wall"));
                s_scan = new MicroBoardMovementScan(s_fixture.Cells, s_fixture.GetNeighbors,
                    s_fixture.Probe, new MicroTraversalSettings(), 2.0f, 20, 2, 3, 3,
                    1f / 60, 8, "Documentation/UrbanBattleMapMovement.csv");
                EditorApplication.update += Update;
                AssemblyReloadEvents.beforeAssemblyReload += Dispose;
                UnityEngine.Debug.Log("[Urban movement] 開始: " + s_fixture.Description);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>
        /// Editorを操作可能に保ちながら小分けに検証を進めます。
        /// </summary>
        private static void Update()
        {
            try
            {
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 10)
                {
                    if (!s_scan.MoveNext())
                    {
                        string result = $"Total={s_scan.Total}, Passed={s_scan.Passed}, Recovered={s_scan.Recovered}, Failed={s_scan.Failed}, Skipped={s_scan.Skipped}";
                        File.WriteAllText("Documentation/UrbanBattleMapMovement.txt", result + Environment.NewLine);
                        UnityEngine.Debug.Log("[Urban movement] 完了: " + result);
                        Dispose();
                        return;
                    }
                }
                if (EditorUtility.DisplayCancelableProgressBar("市街地の全隣接移動検証", s_scan.CurrentPair,
                    (float)s_scan.Completed / s_scan.Total))
                {
                    Dispose();
                }
            }
            catch (Exception exception)
            {
                UnityEngine.Debug.LogException(exception);
                Dispose();
            }
        }

        /// <summary>
        /// 中断・例外・再コンパイルのいずれでも一時物理シーンとログを閉じます。
        /// </summary>
        private static void Dispose()
        {
            EditorApplication.update -= Update;
            AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
            s_scan?.Dispose();
            s_fixture?.Dispose();
            s_scan = null;
            s_fixture = null;
            EditorUtility.ClearProgressBar();
        }
    }
}
