using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

using PranaTactics.Audio;
using PranaTactics.Board;
using PranaTactics.Board.Networking.Local;
using PranaTactics.Controls;
using PranaTactics.Core;
using PranaTactics.GameFlow;
using PranaTactics.Match;
using PranaTactics.Match.Phases;
using PranaTactics.UI;
using PranaTactics.UI.Gameplay;
using PranaTactics.Unit;
using PranaTactics.Unit.Networking.Local;

namespace PranaTactics.Validation
{
    /// <summary>
    /// 通常試合と同じフィールドで経路編集とモデルの移動確認を繰り返します。
    /// </summary>
    [DefaultExecutionOrder(-31900)]
    [DisallowMultipleComponent]
    public sealed class MovementAnimationPreviewScene : MonoBehaviour
    {
        /// <summary>
        /// 最初に表示するキャラクターです。
        /// </summary>
        [SerializeField]
        private string _initialCharacter = "月白 詩乃";

        /// <summary>
        /// 通常フィールド上の開始座標です。
        /// </summary>
        [SerializeField]
        private Vector2Int _initialCoordinate = new Vector2Int(19, 42);

        /// <summary>
        /// 単独起動した常駐サービスの所有権を保持します。
        /// </summary>
        private readonly List<GameObject> _services = new();
        private readonly List<string> _characters = new();
        /// <summary>
        /// 兵装入力を抑止し、歩行状態だけをモデルに渡します。
        /// </summary>
        private readonly PreviewInput _input = new();
        private UnitBehavior _unit;
        private MovementPreviewCamera _camera;
        private GameObject _traversalPlatform;
        private bool _isReady;
        /// <summary>
        /// モデルの破棄と非同期装備初期化の間は操作を受け付けません。
        /// </summary>
        private bool _isSwitching;
        private bool _showCharacters;
        private int _characterIndex;
        /// <summary>
        /// 再計画ごとに新しい経路編集セッションを識別します。
        /// </summary>
        private int _planningNumber;
        private Vector2 _characterScroll;
        private string _status = "読み込み中...";
        private Font _font;

        public bool IsReady => _isReady && !_isSwitching;
        public UnitBehavior PreviewUnit => _unit;
        public IReadOnlyList<string> Characters => _characters;
        public bool IsWalking
        {
            get => _input.IsWalking;
            set => _input.IsWalking = value;
        }

        public bool UseTraversalPlatform { get; set; }

        /// <summary>
        /// 通常試合の自動起動を止め、単独確認用のサービスを作成します。
        /// </summary>
        private void Awake()
        {
            foreach (MatchManager manager in FindObjectsByType<MatchManager>(FindObjectsInactive.Include))
            {
                manager.enabled = false;
            }
            foreach (GameplayUiSceneLoader loader in FindObjectsByType<GameplayUiSceneLoader>(FindObjectsInactive.Include))
            {
                loader.enabled = false;
            }
            if (GameFlowManager.Instance != null || GameDataRepository.Instance != null || SoundManager.Instance != null)
            {
                _status = "このシーンだけを開いて再生してください。";
                Debug.LogError(_status, this);
                enabled = false;
                return;
            }
            if (UIManager.Instance == null)
            {
                CreateService<UIManager>();
            }
            GameFlowManager flow = CreateService<GameFlowManager>();
            flow.enabled = false;
            flow.SetSoloPlayState(true);
            CreateService<GameDataRepository>();
            CreateService<SoundManager>();
        }

        /// <summary>
        /// シーン終了時に破棄するサービスを生成します。
        /// </summary>
        private T CreateService<T>() where T : Component
        {
            var service = new GameObject("Movement Preview " + typeof(T).Name);
            _services.Add(service);
            return service.AddComponent<T>();
        }

        /// <summary>
        /// 通常フィールド、ローカルプレイヤーとモデル選択肢を準備します。
        /// </summary>
        private async void Start()
        {
            CancellationToken token = destroyCancellationToken;
            try
            {
                float deadline = Time.realtimeSinceStartup + 60.0f;
                while (!GameDataRepository.Instance.IsLoaded)
                {
                    if (GameDataRepository.Instance.InitializationError != null)
                    {
                        throw GameDataRepository.Instance.InitializationError;
                    }
                    CheckDeadline(deadline);
                    await Awaitable.NextFrameAsync(token);
                }
                await GameplayUiSceneLoader.EnsureLoadedAsync(token);
                foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
                {
                    canvas.enabled = false;
                }
                BoardManager board = BoardManager.Instance;
                if (board == null || UnitManager.Instance == null || MatchPhaseManager.Instance == null)
                {
                    throw new InvalidOperationException("確認シーンのマネージャーが不足しています。");
                }
                LocalBoardNetwork network = board.GetComponent<LocalBoardNetwork>();
                board.Initialize(network != null ? network : board.gameObject.AddComponent<LocalBoardNetwork>());
                board.CreateBoard();
                foreach (UnitParams character in GameDataRepository.Instance.GetCharactersData())
                {
                    _characters.Add(character.UnitName);
                }
                _characters.Sort(StringComparer.Ordinal);
                if (_characters.Count == 0)
                {
                    throw new InvalidOperationException("確認できるキャラクターがありません。");
                }
                _characterIndex = Mathf.Max(0, _characters.IndexOf(_initialCharacter));
                if (board.GetMicroPhaseHexCell(_initialCoordinate.x, _initialCoordinate.y) == null)
                {
                    throw new InvalidOperationException("開始マスがフィールドに存在しません。");
                }
                var players = new List<PlayerInfo>
                {
                    new PlayerInfo { PlayerId = 0, TeamId = 0, CharacterName = _characters[_characterIndex], Coordinate = _initialCoordinate }
                };
                var service = new LocalPlayerService();
                service.Initialize(0, players, false);
                UnitManager.Instance.Initialize(service, new LocalUnitFactory());
                var cameraObject = new GameObject("Movement Preview Camera");
                cameraObject.transform.SetParent(transform);
                _camera = cameraObject.AddComponent<MovementPreviewCamera>();
                await ReplaceUnitAsync(_initialCoordinate, token);
                HUDManager.Instance?.EnablePanel(false);
                SoundManager.Instance.StopBGM();
                _isReady = true;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>
        /// 選択モデルを生成し、装備の非同期初期化後に経路編集へ移ります。
        /// </summary>
        private async Awaitable ReplaceUnitAsync(Vector2Int coordinate, CancellationToken token)
        {
            _isSwitching = true;
            if (_unit != null)
            {
                UnitManager.Instance.UnregisterUnit(_unit.PlayerId);
                Destroy(_unit.gameObject);
                _unit = null;
                await Awaitable.NextFrameAsync(token);
            }
            MatchPhaseManager.Instance.ChangePhase(MatchPhase.Macro);
            _unit = UnitManager.Instance.CreateUnit(new UnitInitializeData
            {
                OwnerId = 0, TeamId = 0, LocalTeamId = 0,
                CharacterName = _characters[_characterIndex], StartX = coordinate.x, StartY = coordinate.y
            });
            if (_unit == null)
            {
                throw new InvalidOperationException("確認用モデルを生成できませんでした。");
            }
            _unit.MicroUnitBehavior.SetUnitInput(_input);
            float deadline = Time.realtimeSinceStartup + 60.0f;
            while (!_unit.TacticalMapUnitBehavior.IsPranamInitialized)
            {
                if (_unit.TacticalMapUnitBehavior.HasPranamInitializationFailed)
                {
                    throw new InvalidOperationException("モデルの装備初期化に失敗しました。");
                }
                CheckDeadline(deadline);
                await Awaitable.NextFrameAsync(token);
            }
            _camera.Bind(_unit.MicroUnitBehavior);
            BeginPlanning();
            _isSwitching = false;
        }

        /// <summary>
        /// モデル選択を変更して、現在の確定マスから再生成します。
        /// </summary>
        public async void SelectCharacter(int index)
        {
            if (!IsReady || MatchPhaseManager.Instance.CurrentPhase != MatchPhase.Macro ||
                index < 0 || index >= _characters.Count || index == _characterIndex)
            {
                return;
            }
            _characterIndex = index;
            _showCharacters = false;
            try
            {
                await ReplaceUnitAsync(_unit.MicroUnitBehavior.CurrentCoordinate, destroyCancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>
        /// 経路編集の履歴と確認セッションを更新します。
        /// </summary>
        private void BeginPlanning()
        {
            MatchPhaseManager phase = MatchPhaseManager.Instance;
            phase.ChangePhase(MatchPhase.Macro);
            phase.MacroPlanning = new MacroPlanningSession(null, ++_planningNumber);
            _unit.Status.EndMigrationExecution(true);
            _unit.MacroUnitBehavior.PrepareForMacroPlanning();
            _unit.MacroUnitBehavior.SwitchCamera(true);
            _status = "マスをクリックして経路を設定し、決定してください。";
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// 確定した経路をミクロで実行します。
        /// </summary>
        public bool ConfirmRoute()
        {
            if (!IsReady || !_unit.MacroUnitBehavior.CanEditPath || !_unit.Status.HasMigrationPath)
            {
                return false;
            }
            MatchPhaseManager.Instance.MacroPlanning.Confirm();
            Vector2Int firstCell = _unit.Status.MigrationPath[0];
            Vector3 destination = BoardManager.Instance.GetMicroPhaseHexCellPosition(firstCell.x, firstCell.y);
            _camera.BeginRoute(destination);
            if (UseTraversalPlatform && _camera.SupportsDirectionalPreview)
            {
                PlaceTraversalPlatform(destination);
            }
            _unit.MicroUnitBehavior.PrepareForMicroPhase();
            MatchPhaseManager.Instance.ChangePhase(MatchPhase.Micro);
            _showCharacters = false;
            _status = "移動中・完了後ともに、マクロへ戻って再設定できます。";
            return true;
        }

        /// <summary>
        /// 経路途中に確認専用の段差を置き、通常の地形移動で跳躍と降下を確認します。
        /// </summary>
        private void PlaceTraversalPlatform(Vector3 destination)
        {
            MicroUnitBehavior micro = _unit.MicroUnitBehavior;
            Vector3 start = micro.transform.position;
            Vector3 direction = destination - start;
            direction.y = 0.0f;
            if (direction.sqrMagnitude < 100.0f)
            {
                return;
            }
            _traversalPlatform = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _traversalPlatform.name = "Movement Preview Step";
            _traversalPlatform.layer = LayerMask.NameToLayer("Wall");
            _traversalPlatform.transform.SetParent(transform);
            Vector3 center = start + direction * 0.5f;
            center.y = start.y - Mathf.Abs(micro.Model.transform.lossyScale.y) + 1.25f;
            _traversalPlatform.transform.SetPositionAndRotation(center, Quaternion.LookRotation(direction));
            _traversalPlatform.transform.localScale = new Vector3(direction.magnitude, 2.5f, 5.0f);
            Physics.SyncTransforms();
        }

        /// <summary>
        /// 直前の到着マスで移動を終了して経路を再設定します。
        /// </summary>
        public void ReturnToMacro()
        {
            if (!IsReady || MatchPhaseManager.Instance.CurrentPhase != MatchPhase.Micro)
            {
                return;
            }
            _unit.MicroUnitBehavior.FinalizeMicroMovement();
            if (_traversalPlatform != null)
            {
                _traversalPlatform.SetActive(false);
                Destroy(_traversalPlatform);
                _traversalPlatform = null;
            }
            Vector2Int coordinate = _unit.MicroUnitBehavior.CurrentCoordinate;
            _unit.ApplyTeleportMoveToCoordinate(coordinate.x, coordinate.y);
            BeginPlanning();
        }

        /// <summary>
        /// パネル操作の盤面への透過を防ぎ、キーボードでもフェイズを切り替えます。
        /// </summary>
        private void Update()
        {
            if (!IsReady)
            {
                return;
            }
            MacroPlanningSession planning = MatchPhaseManager.Instance.MacroPlanning;
            if (planning != null)
            {
                planning.IsPlanningConfirmationOpen = GetPanelRect().Contains(
                    new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));
            }
            if (MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro)
            {
                if (Input.GetKeyDown(KeyCode.Tab))
                {
                    ReturnToMacro();
                }
            }
            else if (Input.GetKeyDown(KeyCode.Return))
            {
                ConfirmRoute();
            }
        }

        /// <summary>
        /// 表示中の操作項目に合わせて、描画と入力遮断で共通の範囲を取得します。
        /// </summary>
        private Rect GetPanelRect()
        {
            float height = _camera != null && _camera.SupportsDirectionalPreview ? 355.0f : 300.0f;
            return new Rect(12.0f, 12.0f, 360.0f, _showCharacters ? height + 270.0f : height);
        }

        /// <summary>
        /// モデル選択、経路決定とマクロへ戻る操作を表示します。
        /// </summary>
        private void OnGUI()
        {
            if (_font == null)
            {
                _font = Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo", "Arial" }, 16);
            }
            GUI.skin.font = _font;
            GUILayout.BeginArea(GetPanelRect(), GUI.skin.box);
            GUILayout.Label("移動アニメーション確認");
            GUILayout.Label(_status, GUILayout.Height(44));
            if (IsReady)
            {
                bool isMacro = MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Macro;
                GUILayout.Label($"{(isMacro ? "マクロ：経路設定" : "ミクロ：移動確認")} / {_characters[_characterIndex]}");
                GUILayout.Label($"移動速度 {_unit.Status.CurrentMoveSpeed:0.0} / 残り {_unit.Status.MigrationPath.Count} マス");
                IsWalking = GUILayout.Toggle(IsWalking, "歩行で確認（OFF：走行）");
                if (isMacro)
                {
                    if (_camera.SupportsDirectionalPreview)
                    {
                        UseTraversalPlatform = GUILayout.Toggle(UseTraversalPlatform, "ジャンプ・降下確認用の段差");
                    }
                    if (GUILayout.Button("モデルを切り替える"))
                    {
                        _showCharacters = !_showCharacters;
                    }
                    if (_showCharacters)
                    {
                        _characterScroll = GUILayout.BeginScrollView(_characterScroll, GUILayout.Height(250));
                        int selectedIndex = -1;
                        for (int i = 0; i < _characters.Count; i++)
                        {
                            if (GUILayout.Button(_characters[i]))
                            {
                                selectedIndex = i;
                            }
                        }
                        GUILayout.EndScrollView();
                        if (selectedIndex >= 0)
                        {
                            SelectCharacter(selectedIndex);
                            GUILayout.EndArea();
                            return;
                        }
                    }
                    GUI.enabled = _unit.MacroUnitBehavior.CanEditPath && _unit.Status.HasMigrationPath;
                    if (GUILayout.Button("決定 → ミクロで移動（Enter）"))
                    {
                        ConfirmRoute();
                    }
                    GUI.enabled = _unit.MacroUnitBehavior.CanResetPath;
                    if (GUILayout.Button("経路をリセット"))
                    {
                        _unit.MacroUnitBehavior.ResetPath();
                    }
                    GUI.enabled = true;
                    GUILayout.Label("クリック：経路 / 右ドラッグ：視点 / ホイール：ズーム");
                }
                else
                {
                    if (_camera.SupportsDirectionalPreview)
                    {
                        _camera.IsFirstPerson = GUILayout.Toggle(_camera.IsFirstPerson, "一人称視点");
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button("前進"))
                        {
                            _camera.SetRelativeHeading(0.0f);
                        }
                        if (GUILayout.Button("左移動"))
                        {
                            _camera.SetRelativeHeading(90.0f);
                        }
                        if (GUILayout.Button("右移動"))
                        {
                            _camera.SetRelativeHeading(-90.0f);
                        }
                        if (GUILayout.Button("後退"))
                        {
                            _camera.SetRelativeHeading(180.0f);
                        }
                        GUILayout.EndHorizontal();
                    }
                    if (GUILayout.Button("マクロへ戻る（Tab）"))
                    {
                        ReturnToMacro();
                    }
                    GUILayout.Label("右ドラッグ：モデルの周囲を回転\nホイール：接近・離れる");
                }
            }
            GUILayout.EndArea();
        }

        /// <summary>
        /// 非同期初期化の待機時間を制限します。
        /// </summary>
        private static void CheckDeadline(float deadline)
        {
            if (Time.realtimeSinceStartup > deadline)
            {
                throw new TimeoutException("移動確認シーンの初期化がタイムアウトしました。");
            }
        }

        /// <summary>
        /// 初期化に失敗した理由をパネルとConsoleへ表示します。
        /// </summary>
        private void Fail(Exception exception)
        {
            _isReady = false;
            _status = exception.Message;
            Debug.LogException(exception, this);
        }

        /// <summary>
        /// 単独起動したサービスとフォントを解放します。
        /// </summary>
        private void OnDestroy()
        {
            foreach (GameObject service in _services)
            {
                if (service != null)
                {
                    Destroy(service);
                }
            }
            if (_font != null)
            {
                Destroy(_font);
            }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>
        /// 兵装を操作せず、選択した移動速度だけを入力します。
        /// </summary>
        private sealed class PreviewInput : IUnitInput
        {
            public bool IsWalking { get; set; }

            public UnitInputState CurrentState
            {
                get
                {
                    UnitInputState state = UnitInputState.CreateDefault();
                    state.IsWalking = IsWalking;
                    return state;
                }
            }
        }
    }
}
