using System;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Board;
using PranaTactics.Match.Phases;
using PranaTactics.Validation;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// InGameSceneを複製して移動確認シーンを生成し、往復操作を検証します。
    /// </summary>
    [InitializeOnLoad]
    public static class MovementAnimationPreviewBuilder
    {
        private const string k_ScenePath = "Assets/Scenes/MovementAnimationPreview.unity";
        private const string k_WorkRoot = "Artifacts/MovementAnimationPreview";
        private const string k_TestKey = "MovementAnimationPreview.Test";
        private const string k_RestoreKey = "MovementAnimationPreview.Restore";
        private static double s_nextPoll;

        /// <summary>
        /// 専用要求ファイルと検証用の再生状態を監視します。
        /// </summary>
        static MovementAnimationPreviewBuilder()
        {
            EditorApplication.update += Poll;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += Unsubscribe;
        }

        /// <summary>
        /// ドメイン再読み込み前に購読を解除します。
        /// </summary>
        private static void Unsubscribe()
        {
            EditorApplication.update -= Poll;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= Unsubscribe;
        }

        /// <summary>
        /// Editor待機中に生成または検証の要求を一度だけ実行します。
        /// </summary>
        private static void Poll()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
                EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.timeSinceStartup < s_nextPoll)
            {
                return;
            }
            s_nextPoll = EditorApplication.timeSinceStartup + 1.0;
            string request = k_WorkRoot + "/scene.request";
            if (!File.Exists(request))
            {
                return;
            }
            string operation = File.ReadAllText(request).Trim();
            File.Move(request, request + ".started-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"));
            try
            {
                if (operation == "validate")
                {
                    Validate();
                }
                else if (operation == "open")
                {
                    OpenScene();
                }
                else
                {
                    CreateScene();
                }
            }
            catch (Exception exception)
            {
                Directory.CreateDirectory(k_WorkRoot);
                File.WriteAllText(k_WorkRoot + "/error.txt", exception.ToString());
                Debug.LogException(exception);
            }
        }

        /// <summary>
        /// 現在開いているシーンを維持したまま、同じフィールドの確認シーンを保存します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Create Movement Animation Preview")]
        public static void CreateScene()
        {
            Scene original = SceneManager.GetActiveScene();
            Scene copy = default;
            try
            {
                if (!AssetDatabase.CopyAsset("Assets/Scenes/InGameScene.unity", k_ScenePath))
                {
                    throw new InvalidOperationException("移動確認シーンの保存先が既に存在するか、複製に失敗しました。");
                }
                copy = EditorSceneManager.OpenScene(k_ScenePath, OpenSceneMode.Additive);
                var root = new GameObject("Movement Animation Preview");
                SceneManager.MoveGameObjectToScene(root, copy);
                root.AddComponent<MovementAnimationPreviewScene>();
                EditorSceneManager.SaveScene(copy);
                Directory.CreateDirectory(k_WorkRoot);
                File.WriteAllText(k_WorkRoot + "/created.txt", k_ScenePath);
            }
            finally
            {
                if (copy.IsValid() && copy.isLoaded)
                {
                    EditorSceneManager.CloseScene(copy, true);
                }
                if (original.IsValid() && original.isLoaded)
                {
                    SceneManager.SetActiveScene(original);
                }
            }
        }

        /// <summary>
        /// 確認シーンを単独で開きます。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Open Movement Animation Preview")]
        public static void OpenScene()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(k_ScenePath);
            }
        }

        /// <summary>
        /// 保存済みの単独シーンから確認シーンへ移り、自動操作を開始します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Validate Movement Animation Preview")]
        public static void Validate()
        {
            Scene current = SceneManager.GetActiveScene();
            if (SceneManager.sceneCount != 1 || current.isDirty || string.IsNullOrEmpty(current.path))
            {
                throw new InvalidOperationException("自動検証は保存済みシーンを1つ開いた状態で実行してください。");
            }
            SessionState.SetString(k_RestoreKey, current.path);
            SessionState.SetBool(k_TestKey, true);
            EditorSceneManager.OpenScene(k_ScenePath);
            EditorApplication.isPlaying = true;
        }

        /// <summary>
        /// 再生開始後に実動作を検証し、終了後は元のシーンを復元します。
        /// </summary>
        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(k_TestKey, false))
            {
                return;
            }
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                ValidatePlaybackAsync();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetBool(k_TestKey, false);
                string restore = SessionState.GetString(k_RestoreKey, string.Empty);
                if (!string.IsNullOrEmpty(restore))
                {
                    EditorSceneManager.OpenScene(restore);
                }
            }
        }

        /// <summary>
        /// 実際の経路追加、移動、途中復帰とモデル交換を確認します。
        /// </summary>
        private static async void ValidatePlaybackAsync()
        {
            try
            {
                MovementAnimationPreviewScene preview = null;
                await WaitUntilAsync(() =>
                {
                    preview = UnityEngine.Object.FindAnyObjectByType<MovementAnimationPreviewScene>();
                    return preview != null && preview.IsReady;
                });
                await WaitUntilAsync(() => preview.PreviewUnit.MacroUnitBehavior.CanEditPath);
                await AppendRouteAsync(preview);
                Vector3 start = preview.PreviewUnit.MicroUnitBehavior.transform.position;
                Quaternion aimRotation = preview.PreviewUnit.MicroUnitBehavior.transform.rotation;
                Check(preview.ConfirmRoute(), "ミクロへ決定できません。");
                await WaitUntilAsync(() => Vector3.Distance(start, preview.PreviewUnit.MicroUnitBehavior.transform.position) > 0.5f);
                await Task.Delay(500);
                MicroUnitFacingValidation.CheckMovement(preview.PreviewUnit.MicroUnitBehavior, start, aimRotation);
                ScreenCapture.CaptureScreenshot(k_WorkRoot + "/micro.png");
                await Awaitable.EndOfFrameAsync();
                preview.ReturnToMacro();
                await WaitUntilAsync(() => preview.PreviewUnit.MacroUnitBehavior.CanEditPath);
                Check(MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Macro, "マクロに戻っていません。");
                Check(!preview.PreviewUnit.Status.HasMigrationPath, "復帰後に古い経路が残っています。");
                Check(preview.PreviewUnit.MacroUnitBehavior.CurrentCoordinate == preview.PreviewUnit.MicroUnitBehavior.CurrentCoordinate,
                    "復帰時の座標が一致していません。");
                preview.IsWalking = true;
                await AppendRouteAsync(preview);
                Check(preview.ConfirmRoute(), "歩行の経路を決定できません。");
                await WaitUntilAsync(() => preview.PreviewUnit.Status.IsMovable);
                await Task.Delay(300);
                Animator animator = preview.PreviewUnit.MicroUnitBehavior.Model.GetComponentInChildren<Animator>();
                Check(animator != null && animator.GetFloat("Speed") > 0.1f && animator.GetFloat("Speed") < 0.8f,
                    "歩行アニメーションのブレンド値が不正です。");
                await WaitUntilAsync(() => !preview.PreviewUnit.Status.HasMigrationPath && !preview.PreviewUnit.Status.IsMovable);
                await MicroUnitFacingValidation.CheckHeadAsync(preview.PreviewUnit.MicroUnitBehavior);
                preview.ReturnToMacro();
                await WaitUntilAsync(() => preview.PreviewUnit.MacroUnitBehavior.CanEditPath);
                for (int i = 0; i < preview.Characters.Count; i++)
                {
                    preview.SelectCharacter(i);
                    await WaitUntilAsync(() => preview.IsReady && preview.PreviewUnit.MacroUnitBehavior.CanEditPath);
                    Check(preview.PreviewUnit.Status != null, "交換後のモデルがありません。");
                    if (preview.Characters[i] == "影山 朔")
                    {
                        await CheckSakuDirectionAsync(preview, 90.0f, "Left");
                        await CheckSakuDirectionAsync(preview, -90.0f, "Right");
                        await CheckSakuDirectionAsync(preview, 180.0f, "Backward");
                    }
                }
                preview.IsWalking = false;
                await AppendRouteAsync(preview);
                Check(preview.ConfirmRoute(), "交換後の経路を決定できません。");
                await WaitUntilAsync(() => !preview.PreviewUnit.Status.HasMigrationPath && !preview.PreviewUnit.Status.IsMovable);
                preview.ReturnToMacro();
                Directory.CreateDirectory(k_WorkRoot);
                File.WriteAllText(k_WorkRoot + "/validation.txt",
                    "PASS: standalone initialization, macro route, micro displacement, mid-move return, coordinate sync, route reset, walking blend, route completion, model switching: " +
                    preview.Characters.Count + " characters, movement after model switch, body facing, independent head view, neck limits, no correction drift. Saku: left, right and backward ground, jump and fall on the normal route.");
            }
            catch (Exception exception)
            {
                Directory.CreateDirectory(k_WorkRoot);
                File.WriteAllText(k_WorkRoot + "/error.txt", exception.ToString());
                Debug.LogException(exception);
            }
            finally
            {
                EditorApplication.isPlaying = false;
            }
        }

        /// <summary>
        /// 確認用の段差を通る経路で、地上・上昇・降下の方向別クリップを実際に再生します。
        /// </summary>
        private static async Task CheckSakuDirectionAsync(MovementAnimationPreviewScene preview, float offset, string direction)
        {
            MovementPreviewCamera camera = UnityEngine.Object.FindAnyObjectByType<MovementPreviewCamera>();
            Check(camera != null && camera.SupportsDirectionalPreview, "影山 朔の方向別Animatorがありません。");
            preview.IsWalking = direction == "Left";
            preview.UseTraversalPlatform = true;
            await AppendRouteAsync(preview);
            Check(preview.ConfirmRoute(), "方向別動作を確認する経路が確定できません。");
            camera.SetRelativeHeading(offset);
            Animator animator = preview.PreviewUnit.MicroUnitBehavior.Model.GetComponentInChildren<Animator>();
            bool ground = false;
            bool jump = false;
            bool fall = false;
            float deadline = Time.realtimeSinceStartup + 20.0f;
            while (Time.realtimeSinceStartup < deadline && !(ground && jump && fall))
            {
                await Awaitable.NextFrameAsync();
                foreach (AnimatorClipInfo info in animator.GetCurrentAnimatorClipInfo(0))
                {
                    if (info.weight < 0.25f)
                    {
                        continue;
                    }
                    ground |= info.clip.name == "Walk" + direction || info.clip.name == "Run" + direction;
                    jump |= info.clip.name == "Jump" + direction;
                    if (!fall && info.clip.name == "Fall" + direction)
                    {
                        fall = true;
                        ScreenCapture.CaptureScreenshot(k_WorkRoot + "/saku-" + direction.ToLowerInvariant() + "-fall.png");
                    }
                }
            }
            Check(ground && jump && fall, $"影山 朔 {direction}: 地上={ground} 上昇={jump} 降下={fall}");
            await WaitUntilAsync(() => !preview.PreviewUnit.Status.HasMigrationPath && !preview.PreviewUnit.Status.IsMovable);
            preview.ReturnToMacro();
            preview.UseTraversalPlatform = false;
            await WaitUntilAsync(() => preview.PreviewUnit.MacroUnitBehavior.CanEditPath);
        }

        /// <summary>
        /// 経路探索が更新された後、隣接する通行可能なマスを一度だけ経路へ追加します。
        /// </summary>
        private static async Task AppendRouteAsync(MovementAnimationPreviewScene preview)
        {
            await Task.Delay(1500);
            Vector2Int origin = preview.PreviewUnit.MacroUnitBehavior.CurrentCoordinate;
            bool appended = false;
            System.Collections.Generic.List<Vector2Int> neighbors = BoardManager.Instance.GetAdjacentHexCellCoordinates(origin.x, origin.y);
            neighbors.Sort((left, right) => Mathf.Abs(right.x - origin.x).CompareTo(Mathf.Abs(left.x - origin.x)));
            foreach (Vector2Int neighbor in neighbors)
            {
                if (preview.PreviewUnit.MacroUnitBehavior.TryAppendRoute(neighbor))
                {
                    appended = true;
                    break;
                }
            }
            Check(appended, "経路を追加できません。");
            await WaitUntilAsync(() => preview.PreviewUnit.MacroUnitBehavior.CanEditPath);
        }

        /// <summary>
        /// 状態の取得だけを待機し、初期化停止や再生終了を検出します。
        /// </summary>
        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            double deadline = EditorApplication.timeSinceStartup + 90.0;
            while (!condition())
            {
                if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup > deadline)
                {
                    throw new TimeoutException("移動確認の検証が完了しませんでした。");
                }
                await Task.Delay(50);
            }
        }

        /// <summary>
        /// 検証条件が満たされない場合に失敗理由を通知します。
        /// </summary>
        private static void Check(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
