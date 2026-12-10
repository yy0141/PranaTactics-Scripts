using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Unit.Movement;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 読み取り専用の盤面スナップショットで、全ての有向隣接移動を実地形モーターに通します。
    /// </summary>
    internal sealed class MicroBoardMovementScan : IDisposable
    {
        /// <summary>
        /// 進捗のない移動を停止異常と判定するシミュレーション秒数です。
        /// </summary>
        private const float k_StallSeconds = 2.0f;

        /// <summary>
        /// 開始時点のセル座標、ワールド位置と段数です。
        /// </summary>
        private readonly Dictionary<Vector2Int, (Vector3 Position, int Floor)> _cells = new();

        /// <summary>
        /// 重複せず列挙した移動元と移動先です。往復は別の検証です。
        /// </summary>
        private readonly List<(Vector2Int From, Vector2Int To)> _edges = new();

        /// <summary>
        /// 検証専用のモーター、設定、ログと反復実行です。
        /// </summary>
        private readonly MicroTraversalMotor _motor;
        private readonly MicroTraversalSettings _settings;
        private readonly StreamWriter _report;
        private readonly IEnumerator<int> _execution;
        private readonly float _speed;
        private readonly float _stepSeconds;
        private readonly float _timeoutSeconds;
        private readonly float _jumpClearance;
        private readonly int _normalClimb;
        private readonly int _maximumClimb;
        private bool _disposed;

        public int Total => _edges.Count;
        public int Completed { get; private set; }
        public int Passed { get; private set; }
        public int Recovered { get; private set; }
        public int Failed { get; private set; }
        public int Skipped { get; private set; }
        public string CurrentPair { get; private set; }
        public string ReportPath { get; }

        /// <summary>
        /// 実Unitの設定の複製と全隣接ペアを固定し、結果CSVを開きます。
        /// </summary>
        public MicroBoardMovementScan(BoardManager board, Transform owner, MicroTraversalSettings settings,
            float footOffset, float speed, float jumpClearance, int normalClimb, int maximumClimb,
            float stepSeconds, float timeoutSeconds, string reportPath)
            : this(CaptureCells(board), coordinate => board.GetAdjacentHexCellCoordinates(coordinate.x, coordinate.y),
                owner, settings, footOffset, speed, jumpClearance, normalClimb, maximumClimb, stepSeconds, timeoutSeconds, reportPath)
        {
        }

        /// <summary>
        /// 生成済み盤面と対戦シーンの検証で共通の、独立した移動探索を準備します。
        /// </summary>
        public MicroBoardMovementScan(IReadOnlyDictionary<Vector2Int, (Vector3 Position, int Floor)> cells,
            Func<Vector2Int, IEnumerable<Vector2Int>> neighbors, Transform owner, MicroTraversalSettings settings,
            float footOffset, float speed, float jumpClearance, int normalClimb, int maximumClimb,
            float stepSeconds, float timeoutSeconds, string reportPath)
        {
            if (cells == null || neighbors == null || owner == null || settings == null)
            {
                throw new ArgumentNullException(nameof(cells), "盤面・参照Unit・移動設定が必要です。");
            }
            if (!IsFinite(speed) || speed <= 0.0f || !IsFinite(stepSeconds) || stepSeconds <= 0.0f ||
                !IsFinite(timeoutSeconds) || timeoutSeconds <= k_StallSeconds)
            {
                throw new ArgumentOutOfRangeException(nameof(speed), "速度・更新間隔・制限時間が不正です。");
            }
            _settings = JsonUtility.FromJson<MicroTraversalSettings>(JsonUtility.ToJson(settings));
            float maximumOffset = float.PositiveInfinity;
            _speed = speed;
            _stepSeconds = stepSeconds;
            _timeoutSeconds = timeoutSeconds;
            _jumpClearance = jumpClearance;
            _normalClimb = normalClimb;
            _maximumClimb = maximumClimb;
            foreach (var cell in cells)
            {
                _cells.Add(cell.Key, cell.Value);
            }
            foreach (Vector2Int from in _cells.Keys)
            {
                foreach (Vector2Int to in neighbors(from))
                {
                    if (_cells.ContainsKey(to))
                    {
                        _edges.Add((from, to));
                        maximumOffset = Mathf.Min(maximumOffset, Vector3.Distance(_cells[from].Position, _cells[to].Position) * 0.1f);
                    }
                }
            }
            if (_edges.Count == 0)
            {
                throw new InvalidOperationException("盤面に隣接するセルがありません。");
            }
            _motor = new MicroTraversalMotor(_settings, owner, footOffset, maximumOffset);
            ReportPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            _report = new StreamWriter(ReportPath, false, new System.Text.UTF8Encoding(true));
            _report.WriteLine("from_x,from_y,to_x,to_y,from_floor,to_floor,result,reason,speed,step_seconds,simulated_seconds,last_x,last_y,last_z");
            _execution = Execute().GetEnumerator();
        }

        /// <summary>
        /// 1始まりの盤面座標を最終行・最終列まで漏れなく取得します。
        /// </summary>
        private static Dictionary<Vector2Int, (Vector3 Position, int Floor)> CaptureCells(BoardManager board)
        {
            if (board == null)
            {
                throw new ArgumentNullException(nameof(board));
            }
            var cells = new Dictionary<Vector2Int, (Vector3 Position, int Floor)>();
            for (int y = 1; y <= board.GetBoardHeight(); y++)
            {
                for (int x = 1; x <= board.GetBoardWidth(); x++)
                {
                    HexCell cell = board.GetMicroPhaseHexCell(x, y);
                    if (cell != null && board.ContainsHexCell(x, y))
                    {
                        cells.Add(new Vector2Int(x, y), (board.GetMicroPhaseHexCellPosition(x, y), cell.GetFloor()));
                    }
                }
            }
            return cells;
        }

        /// <summary>
        /// 次の小さなシミュレーション単位を進めます。
        /// </summary>
        public bool MoveNext()
        {
            return !_disposed && _execution.MoveNext();
        }

        /// <summary>
        /// 能力制限と地形失敗を分け、復旧が成功しても通常移動の失敗を残します。
        /// </summary>
        private IEnumerable<int> Execute()
        {
            foreach ((Vector2Int from, Vector2Int to) in _edges)
            {
                CurrentPair = $"{from} → {to}";
                int rise = _cells[to].Floor - _cells[from].Floor;
                if (rise > _maximumClimb)
                {
                    Skipped++;
                    Record(from, to, "Skipped", "ClimbLimit", 0.0f, _cells[from].Position);
                    Completed++;
                    yield return 0;
                    continue;
                }
                _motor.Reset();
                _settings.SetClimbMultiplier(Mathf.Max(1.0f, (float)rise / Mathf.Max(1, _normalClimb)));
                if (!_motor.TryProject(_cells[from].Position, out Vector3 start) ||
                    !_motor.TryProject(_cells[to].Position, out Vector3 target))
                {
                    Failed++;
                    Record(from, to, "Failed", "SourceOrDestinationHasNoStandingSpace", 0.0f, _cells[from].Position);
                    Completed++;
                    yield return 0;
                    continue;
                }

                float elapsed = 0.0f;
                string reason = "PlanRejected";
                bool prepared = _motor.TryPrepare(start, target, Vector3.zero, _speed, _jumpClearance);
                if (prepared)
                {
                    foreach (int step in Advance())
                    {
                        elapsed += _stepSeconds;
                        yield return step;
                    }
                    reason = _motor.IsComplete ? "ArrivalMismatch" : elapsed >= _timeoutSeconds ? "Timeout" : "NoProgress";
                }
                bool arrived = prepared && HasArrived(target);
                if (arrived)
                {
                    Passed++;
                    Record(from, to, "Passed", "Normal", elapsed, _motor.Position);
                }
                else
                {
                    Vector3 recoveryStart = prepared && IsFinite(_motor.Position) ? _motor.Position : start;
                    bool recoveryPrepared = _motor.TryPrepareWithRecovery(recoveryStart, target, Vector3.zero,
                        _speed, _jumpClearance);
                    if (recoveryPrepared)
                    {
                        foreach (int step in Advance())
                        {
                            elapsed += _stepSeconds;
                            yield return step;
                        }
                    }
                    if (recoveryPrepared && HasArrived(target))
                    {
                        Recovered++;
                        Record(from, to, "Recovered", reason, elapsed, _motor.Position);
                    }
                    else
                    {
                        Failed++;
                        Record(from, to, "Failed", reason + ";RecoveryFailed", elapsed, recoveryPrepared ? _motor.Position : recoveryStart);
                    }
                }
                Completed++;
                yield return 0;
            }
        }

        /// <summary>
        /// 描画フレームに依存しない一定刻みで、到着・停止・制限時間まで進めます。
        /// </summary>
        private IEnumerable<int> Advance()
        {
            float stalled = 0.0f;
            for (float elapsed = 0.0f; elapsed < _timeoutSeconds && !_motor.IsComplete; elapsed += _stepSeconds)
            {
                Vector3 previous = _motor.Position;
                _motor.Advance(_stepSeconds, _speed, false);
                stalled = _motor.Position.Equals(previous) ? stalled + _stepSeconds : 0.0f;
                yield return 0;
                if (!IsFinite(_motor.Position) || stalled >= k_StallSeconds)
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// 到着フラグだけでなく、目的地との実際の位置誤差も確認します。
        /// </summary>
        private bool HasArrived(Vector3 target)
        {
            return _motor.IsComplete && IsFinite(_motor.Position) && Vector3.Distance(_motor.Position, target) <= 0.05f;
        }

        /// <summary>
        /// 座標付きログと、成功・能力制限を含む全試行のCSVを記録します。
        /// </summary>
        private void Record(Vector2Int from, Vector2Int to, string result, string reason, float elapsed, Vector3 position)
        {
            _report.WriteLine(string.Join(",", from.x, from.y, to.x, to.y, _cells[from].Floor, _cells[to].Floor,
                result, reason, Format(_speed), Format(_stepSeconds), Format(elapsed),
                Format(position.x), Format(position.y), Format(position.z)));
            string message = $"[Micro移動全探索] {result}: 移動元=({from.x}, {from.y}), 移動先=({to.x}, {to.y}), " +
                $"段数={_cells[from].Floor}→{_cells[to].Floor}, 理由={reason}, 最終位置={position:F3}, " +
                $"速度={_speed:F3}, Δt={_stepSeconds:F5}, 経過={elapsed:F2}s";
            if (result == "Failed")
            {
                Debug.LogError(message);
            }
            else if (result == "Recovered")
            {
                Debug.LogWarning(message);
            }
        }

        /// <summary>
        /// OSの小数点表記に依存しないCSV値を取得します。
        /// </summary>
        private static string Format(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// 不正な座標を到着として扱わないために検査します。
        /// </summary>
        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        /// <summary>
        /// NaNと無限大を除外します。
        /// </summary>
        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        /// <summary>
        /// 中断時も途中結果を保存し、反復処理とファイルを閉じます。
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                _execution.Dispose();
            }
            finally
            {
                _report.Dispose();
            }
        }
    }
}
