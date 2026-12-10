using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

using PranaTactics.Audio;
using PranaTactics.Combat;
using PranaTactics.Unit;
using PranaTactics.UI.Gameplay;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// Unityに読み込まれた確認音、シーン参照、マーカー形状を検証します。
    /// </summary>
    public static class CombatFeedbackValidation
    {
        /// <summary>
        /// 兵装確認シーンで致死ダメージから撃破音の実際の出力までを検証します。
        /// </summary>
        /// <remarks>
        /// GetOutputDataは最初の呼び出しから記録するため、出力取得を開始してから実時間で待機します。
        /// 設定パネルでゲーム時間が停止していても検証を継続します。
        /// </remarks>
        [MenuItem("Prana Tactics/Validation/Capture Kill Feedback")]
        public static async void ValidateCaptureKillFeedback()
        {
            try
            {
                Check(EditorApplication.isPlaying, "兵装確認シーンをPlayしてから実行してください。");
                Check(UnityEngine.Object.FindAnyObjectByType<PranaTactics.Capture.PranamCaptureScene>() != null,
                    "この検証は兵装確認シーン専用です。ボットへ致死ダメージを適用します。");
                UnitManager units = UnitManager.Instance;
                Check(units != null && units.TryGetUnit(1, out _), "兵装確認シーンのボットが必要です。");
                units.TryGetUnit(1, out UnitBehavior target);
                SoundManager sound = SoundManager.Instance;
                FieldInfo profileField = typeof(SoundManager).GetField("_combatFeedbackProfile", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo sourceField = typeof(SoundManager).GetField("_combatFeedbackSource", BindingFlags.NonPublic | BindingFlags.Instance);
                Check(sound != null && profileField.GetValue(sound) != null, "生成されたSoundManagerに確認音設定がありません。");
                Check(target.Status.CurrentHealth > 0.0f, "生存中のボットが必要です。");
                target.ApplyCombatDamage(0, target.Status.CurrentHealth, CombatFeedbackSide.Main);
                await Awaitable.NextFrameAsync();
                await Awaitable.NextFrameAsync();
                AudioSource source = (AudioSource)sourceField.GetValue(sound);
                Check(source != null && source.isPlaying && source.clip != null && source.clip.name == "Kill_Unit",
                    "致死ダメージの直後にKill_Unitが再生されていません。");
                var samples = new float[1024];
                source.GetOutputData(samples, 0);
                CombatFeedbackEvents.Publish(new CombatFeedbackResult(0, 1, CombatFeedbackKind.UnitHit, CombatFeedbackSide.Main));
                float outputCheckTime = Time.realtimeSinceStartup + 0.25f;
                while (Time.realtimeSinceStartup < outputCheckTime)
                {
                    await Awaitable.NextFrameAsync();
                }
                Check(source == sourceField.GetValue(sound) && source.isPlaying && source.clip.name == "Kill_Unit" && source.time > 0.0f,
                    "通常ヒット確認音が撃破音を中断しました。");
                source.GetOutputData(samples, 0);
                bool hasOutput = Array.Exists(samples, sample => Mathf.Abs(sample) > 0.00001f);
                Debug.Log($"Kill feedback output: time={source.time}, volume={source.volume}, mute={source.mute}, virtual={source.isVirtual}, " +
                    $"listenerPause={AudioListener.pause}, listenerVolume={AudioListener.volume}, loadState={source.clip.loadState}, " +
                    $"listeners={UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length}, timeScale={Time.timeScale}");
                Check(hasOutput, "Kill_Unitの音声出力が無音です。Gameビューのミュート設定も確認してください。");
                Debug.Log("PASS: capture scene fatal damage -> Kill_Unit, nonzero AudioSource output, normal-hit suppression and uninterrupted playback.");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        /// <summary>
        /// Editorメニューまたはバッチモードから演出アセットの整合性を検証します。
        /// </summary>
        [MenuItem("Prana Tactics/Validation/Combat Feedback")]
        public static void Validate()
        {
            CombatFeedbackProfile profile = AssetDatabase.LoadAssetAtPath<CombatFeedbackProfile>(
                "Assets/Datas/Sound/CombatFeedback.asset");
            Check(profile != null, "CombatFeedback profile must import successfully.");
            var clips = new HashSet<AudioClip>();
            foreach (CombatFeedbackKind kind in new[]
                { CombatFeedbackKind.UnitHit, CombatFeedbackKind.DefenseHit, CombatFeedbackKind.Elimination })
            {
                SoundCue cue = profile.GetCue(kind);
                Check(cue != null, $"Cue missing for {kind}.");
                AudioClip clip = cue.GetRandomClip();
                Check(clip != null && clips.Add(clip), $"Distinct imported audio is required for {kind}.");
                Check(clip.length > 0.0f && !float.IsNaN(clip.length) && !float.IsInfinity(clip.length),
                    $"Imported cue must have a valid duration: {kind}.");
                Check(cue.SpatialBlend == 0.0f, $"Confirmation must use 2D audio: {kind}.");
            }

            ValidateSceneReferences(profile, clips);
            ValidateMarkerGeometry();
            Debug.Log("PASS: CombatFeedback imported cues, distinct damage audio, TitleScene profile wiring, marker geometry and elimination protection.");
        }

        /// <summary>
        /// TitleSceneの音声設定が有効なアセットを参照するか検証します。
        /// </summary>
        private static void ValidateSceneReferences(CombatFeedbackProfile profile, HashSet<AudioClip> clips)
        {
            Scene scene = SceneManager.GetSceneByPath("Assets/Scenes/TitleScene.unity");
            bool wasLoaded = scene.isLoaded;
            if (!wasLoaded)
            {
                scene = EditorSceneManager.OpenScene("Assets/Scenes/TitleScene.unity", OpenSceneMode.Additive);
            }

            try
            {
                SoundManager manager = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    manager = root.GetComponentInChildren<SoundManager>(true);
                    if (manager != null)
                    {
                        break;
                    }
                }

                Check(manager != null, "TitleScene must contain SoundManager.");
                var settings = new SerializedObject(manager);
                Check(settings.FindProperty("_combatFeedbackProfile").objectReferenceValue == profile,
                    "TitleScene must reference the combat profile.");
                SoundCue damage = settings.FindProperty("_damageReceivedCue").objectReferenceValue as SoundCue;
                AudioClip clip = damage != null ? damage.GetRandomClip() : null;
                Check(clip != null && !clips.Contains(clip), "Damage received must have its own audio.");
            }
            finally
            {
                if (!wasLoaded)
                {
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        /// <summary>
        /// 実際のUIメッシュと、撃破表示の上書き防止を検証します。
        /// </summary>
        private static void ValidateMarkerGeometry()
        {
            MicroReticleProfile profile = AssetDatabase.LoadAssetAtPath<MicroReticleProfile>(
                "Assets/Datas/HudProfiles/MicroReticle.asset");
            Check(profile != null, "MicroReticle profile must import successfully.");
            var markerObject = new GameObject("CombatFeedbackValidation", typeof(RectTransform));
            try
            {
                CombatFeedbackMarker marker = markerObject.AddComponent<CombatFeedbackMarker>();
                MethodInfo populate = typeof(CombatFeedbackMarker).GetMethod(
                    "OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (CombatFeedbackKind kind in new[]
                    { CombatFeedbackKind.UnitHit, CombatFeedbackKind.DefenseHit, CombatFeedbackKind.Elimination })
                {
                    marker.ResetResult();
                    marker.ShowResult(kind, profile);
                    using (var vertices = new VertexHelper())
                    {
                        populate.Invoke(marker, new object[] { vertices });
                        Check(vertices.currentVertCount == (kind == CombatFeedbackKind.Elimination ? 24 : 16),
                            $"Unexpected marker geometry: {kind}.");
                    }

                    Check(!marker.raycastTarget, "Feedback must not intercept input.");
                }

                marker.ShowResult(CombatFeedbackKind.UnitHit, profile);
                Check(marker.color == profile.GetFeedbackColor(CombatFeedbackKind.Elimination),
                    "Normal hits must not overwrite elimination feedback.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(markerObject);
            }
        }

        /// <summary>
        /// 検証失敗の理由をEditorまたはバッチログへ報告します。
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
