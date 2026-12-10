using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

using UnityEditor;
using UnityEngine;

using PranaTactics.Board;
using PranaTactics.GameFlow;
using PranaTactics.Match.Phases;
using PranaTactics.Networking;
using PranaTactics.Unit;
using PranaTactics.Unit.Movement;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// ミクロ盤面の全隣接移動検証の開始、中断、進捗表示と一時停止の復元を担当します。
    /// </summary>
    public sealed class MicroBoardMovementValidationWindow : EditorWindow
    {
        /// <summary>
        /// 設定の参照に使うUnitです。検証によってUnit自身は動かしません。
        /// </summary>
        [SerializeField]
        private MicroUnitBehavior _referenceUnit;

        /// <summary>
        /// 固定更新間隔と各移動の制限シミュレーション秒数です。
        /// </summary>
        [SerializeField]
        private float _stepSeconds = 1.0f / 60.0f;
        [SerializeField]
        private float _timeoutSeconds = 30.0f;

        /// <summary>
        /// 再生せずに検証する対戦シーンと、身体寸法の参照Prefabです。
        /// </summary>
        [SerializeField]
        private SceneAsset _battleScene;
        [SerializeField]
        private GameObject _unitPrefab;

        /// <summary>
        /// 対戦マップ単体検証の速度と登坂能力です。
        /// </summary>
        [SerializeField]
        private float _battleSpeed = 20.0f;
        [SerializeField]
        private int _battleClimb = 2;

        /// <summary>
        /// 足場と接触を詳細調査する盤面座標です。
        /// </summary>
        [SerializeField]
        private Vector2Int _diagnosticCell = new Vector2Int(27, 10);

        /// <summary>
        /// 対戦シーンから独立した検証用物理シーンです。
        /// </summary>
        private MicroBattleMapFixture _fixture;

        /// <summary>
        /// 実行中の検証と、実行前のEditor一時停止状態です。
        /// </summary>
        private MicroBoardMovementScan _scan;
        private bool _wasPaused;
        private BoardManager _board;
        private string _status = "未実行";
        private string _reportPath;

        /// <summary>
        /// 全マス移動検証の設定画面を開きます。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Micro All Adjacent Moves")]
        public static void Open()
        {
            GetWindow<MicroBoardMovementValidationWindow>("Micro移動全探索");
        }

        /// <summary>
        /// フレーム分割した検証と終了イベントを購読します。
        /// </summary>
        private void OnEnable()
        {
            minSize = new Vector2(540.0f, 340.0f);
            _battleScene ??= AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/InGameScene.unity");
            _unitPrefab ??= AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Model/Bot.prefab");
            EditorApplication.update += UpdateScan;
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += CancelScan;
        }

        /// <summary>
        /// 画面を閉じた場合や再コンパイル時も検証を中断し、一時停止状態を戻します。
        /// </summary>
        private void OnDisable()
        {
            EditorApplication.update -= UpdateScan;
            EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= CancelScan;
            CancelScan();
        }

        /// <summary>
        /// 検証条件と進捗を描画します。
        /// </summary>
        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "対戦シーンを再生せずに検証するか、ソロ試合・兵装確認シーンのMicro中に実行します。\n" +
                "実Unitの移動設定と実地形を使います。Unit本体・経路・行動力は変更せず、占有・硬直・通信は検証しません。\n" +
                "全マスの隣接6方向を往復別々に検証します。再生中の検証ではゲームを一時停止します。",
                MessageType.Info);
            using (new EditorGUI.DisabledScope(_scan != null))
            {
                _battleScene = (SceneAsset)EditorGUILayout.ObjectField("対戦シーン", _battleScene, typeof(SceneAsset), false);
                _unitPrefab = (GameObject)EditorGUILayout.ObjectField("身体設定のUnit Prefab", _unitPrefab, typeof(GameObject), false);
                _battleSpeed = EditorGUILayout.FloatField("対戦マップ検証の移動速度", _battleSpeed);
                _battleClimb = EditorGUILayout.IntField("対戦マップ検証の登坂段数", _battleClimb);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                {
                    if (GUILayout.Button("対戦マップを読み込んで全探索（再生不要）"))
                    {
                        StartBattleMapScan();
                    }
                    _diagnosticCell = EditorGUILayout.Vector2IntField("調査するマス", _diagnosticCell);
                    if (GUILayout.Button("指定マスの足場・接触を調査"))
                    {
                        AnalyzeCell();
                    }
                }
                EditorGUILayout.Space();
                _referenceUnit = (MicroUnitBehavior)EditorGUILayout.ObjectField("参照Unit（未設定なら操作Unit）", _referenceUnit,
                    typeof(MicroUnitBehavior), true);
                _stepSeconds = EditorGUILayout.FloatField("固定更新間隔（秒）", _stepSeconds);
                _timeoutSeconds = EditorGUILayout.FloatField("1移動の制限時間（秒）", _timeoutSeconds);
                if (GUILayout.Button("全隣接移動を検証"))
                {
                    StartScan();
                }
            }
            EditorGUILayout.LabelField(_status, EditorStyles.wordWrappedLabel);
            if (_scan != null)
            {
                Rect rect = GUILayoutUtility.GetRect(0.0f, 22.0f, GUILayout.ExpandWidth(true));
                EditorGUI.ProgressBar(rect, (float)_scan.Completed / _scan.Total, $"{_scan.Completed} / {_scan.Total}");
                EditorGUILayout.LabelField(_scan.CurrentPair ?? "準備中");
                if (GUILayout.Button("中断（途中結果を保存）"))
                {
                    CancelScan();
                }
            }
            if (!string.IsNullOrEmpty(_reportPath) && GUILayout.Button("結果CSVの場所を表示"))
            {
                EditorUtility.RevealInFinder(_reportPath);
            }
        }

        /// <summary>
        /// 指定マスの元地形と複製を比較し、入力不備もウィンドウとConsoleへ表示します。
        /// </summary>
        private void AnalyzeCell()
        {
            try
            {
                MicroMovementCellDiagnostics.Analyze(_battleScene, _unitPrefab, _diagnosticCell);
                _status = $"調査完了: Logs/MicroMovementCell-{_diagnosticCell.x}-{_diagnosticCell.y}.txt";
            }
            catch (Exception exception)
            {
                _status = exception.Message;
                UnityEngine.Debug.LogException(exception);
            }
        }

        /// <summary>
        /// 対戦用の実シーンと盤面データを使い、編集モードで全探索を開始します。
        /// </summary>
        private void StartBattleMapScan()
        {
            try
            {
                if (EditorApplication.isPlaying || _battleScene == null || _unitPrefab == null)
                {
                    throw new InvalidOperationException("再生を停止し、対戦シーンとUnit Prefabを指定してください。");
                }
                MicroUnitBehavior micro = _unitPrefab.GetComponentInChildren<MicroUnitBehavior>(true);
                if (micro == null || micro.Model == null || _battleClimb < 0)
                {
                    throw new InvalidOperationException("MicroUnitのモデルと有効な登坂段数が必要です。");
                }
                MicroTraversalSettings settings = ReadSettings(micro);
                _fixture = new MicroBattleMapFixture(AssetDatabase.GetAssetPath(_battleScene), settings.TerrainLayers);
                float jump = new SerializedObject(micro).FindProperty("_jumpHeight").floatValue;
                string path = Path.Combine("Logs", $"MicroMovementScan-BattleMap-{_battleScene.name}-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.csv");
                _scan = new MicroBoardMovementScan(_fixture.Cells, _fixture.GetNeighbors, _fixture.Probe, settings,
                    micro.Model.transform.lossyScale.y, _battleSpeed, jump, _battleClimb, _battleClimb,
                    _stepSeconds, _timeoutSeconds, path);
                _reportPath = _scan.ReportPath;
                _status = "対戦マップ検証中: " + _fixture.Description;
                UnityEngine.Debug.Log($"[Micro移動全探索] 開始: {_status}, 全{_scan.Total}ペア, CSV={_reportPath}");
            }
            catch (Exception exception)
            {
                _fixture?.Dispose();
                _fixture = null;
                _status = exception.Message;
                UnityEngine.Debug.LogException(exception);
            }
        }

        /// <summary>
        /// 初期化済みUnitとPrefabから同じ地形移動設定を取得します。
        /// </summary>
        private static MicroTraversalSettings ReadSettings(MicroUnitBehavior micro)
        {
            FieldInfo field = typeof(MicroUnitBehavior).GetField("_traversalSettings", BindingFlags.NonPublic | BindingFlags.Instance);
            return field?.GetValue(micro) as MicroTraversalSettings ?? new MicroTraversalSettings();
        }

        /// <summary>
        /// 現在の地形と参照Unitを固定し、通常のゲーム更新を停止して検証を準備します。
        /// </summary>
        private void StartScan()
        {
            try
            {
                if (!EditorApplication.isPlaying || MatchPhaseManager.Instance?.CurrentPhase != MatchPhase.Micro)
                {
                    throw new InvalidOperationException("マップ生成後のMicroフェイズで実行してください。");
                }
                if (NetworkServiceLocator.Online?.IsInRoom == true && GameFlowManager.Instance?.IsSoloPlay != true)
                {
                    throw new InvalidOperationException("オンライン試合中は実行できません。ソロまたは兵装確認シーンを使ってください。");
                }
                MicroUnitBehavior micro = _referenceUnit != null ? _referenceUnit
                    : UnitManager.Instance?.LocalUnit?.GetMicroUnitBehavior();
                UnitBehavior unit = micro != null ? micro.GetComponentInParent<UnitBehavior>() : null;
                _board = BoardManager.Instance;
                if (micro == null || micro.Model == null || unit?.Status == null || _board == null)
                {
                    throw new InvalidOperationException("初期化されたMicroUnitと盤面が必要です。参照Unitを指定してください。");
                }
                var serialized = new SerializedObject(micro);
                float jumpClearance = serialized.FindProperty("_jumpHeight").floatValue;
                MicroTraversalSettings settings = ReadSettings(micro);
                _wasPaused = EditorApplication.isPaused;
                EditorApplication.isPaused = true;
                try
                {
                    Physics.SyncTransforms();
                    string path = Path.Combine("Logs", $"MicroMovementScan-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.csv");
                    _scan = new MicroBoardMovementScan(_board, micro.transform, settings, micro.Model.transform.lossyScale.y,
                        unit.Status.MoveSpeed, jumpClearance, unit.NormalMaximumClimbStep, unit.MaximumClimbStep,
                        _stepSeconds, _timeoutSeconds, path);
                    _reportPath = _scan.ReportPath;
                    _board.BoardCreated += CancelScan;
                    _status = $"検証中: {unit.Status.UnitName}, 速度={unit.Status.MoveSpeed:F3}, 最大登坂={unit.MaximumClimbStep}段";
                    UnityEngine.Debug.Log($"[Micro移動全探索] 開始: {_status}, 全{_scan.Total}ペア, CSV={_reportPath}");
                }
                catch
                {
                    EditorApplication.isPaused = _wasPaused;
                    throw;
                }
            }
            catch (Exception exception)
            {
                _status = exception.Message;
                UnityEngine.Debug.LogException(exception);
            }
        }

        /// <summary>
        /// Editorの応答を維持しながら、1更新につき約8ミリ秒ずつ探索します。
        /// </summary>
        private void UpdateScan()
        {
            if (_scan == null)
            {
                return;
            }
            try
            {
                if (_fixture != null ? EditorApplication.isPlaying :
                    !EditorApplication.isPlaying || _board == null || BoardManager.Instance != _board ||
                    MatchPhaseManager.Instance?.CurrentPhase != MatchPhase.Micro)
                {
                    CancelScan();
                    return;
                }
                if (_fixture == null && !EditorApplication.isPaused)
                {
                    CancelScan();
                    return;
                }
                var budget = Stopwatch.StartNew();
                while (budget.Elapsed.TotalMilliseconds < 8.0)
                {
                    if (!_scan.MoveNext())
                    {
                        FinishScan("完了");
                        break;
                    }
                }
                Repaint();
            }
            catch (Exception exception)
            {
                UnityEngine.Debug.LogException(exception);
                FinishScan("例外で中断");
            }
        }

        /// <summary>
        /// 再生終了前に途中結果と一時停止状態を復元します。
        /// </summary>
        private void HandlePlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.ExitingEditMode)
            {
                CancelScan();
            }
        }

        /// <summary>
        /// 実行中の探索を安全に中断します。
        /// </summary>
        private void CancelScan()
        {
            FinishScan("中断");
        }

        /// <summary>
        /// 結果件数を出力し、成功・例外・中断のいずれでもファイルと一時停止を復元します。
        /// </summary>
        private void FinishScan(string result)
        {
            MicroBoardMovementScan scan = _scan;
            if (scan == null)
            {
                return;
            }
            _scan = null;
            if (_board != null)
            {
                _board.BoardCreated -= CancelScan;
            }
            try
            {
                _status = $"{result}: {scan.Completed}/{scan.Total}, 正常={scan.Passed}, 復旧のみ成功={scan.Recovered}, " +
                    $"失敗={scan.Failed}, 登坂能力外={scan.Skipped}";
                UnityEngine.Debug.Log($"[Micro移動全探索] {_status}, CSV={scan.ReportPath}");
                scan.Dispose();
            }
            finally
            {
                try
                {
                    if (_fixture == null && EditorApplication.isPlaying)
                    {
                        EditorApplication.isPaused = _wasPaused;
                    }
                }
                finally
                {
                    _fixture?.Dispose();
                    _fixture = null;
                    Repaint();
                }
            }
        }
    }
}
