using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Match.Results;
using PranaTactics.UI.Screens;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 独立したリザルトUIで操作側の内訳、順位と数値欄の収まりを検証します。
    /// </summary>
    public static class ResultStatisticsValidation
    {
        /// <summary>
        /// 現在編集中のシーンを変更せず、保存済みUIのプレビューを検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Result Statistics %&F10")]
        public static void Run()
        {
            Scene scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/ResultUIScene.unity");
            RenderTexture previous = RenderTexture.active;
            var target = new RenderTexture(1920, 1080, 24);
            var texture = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                var cameraObject = new GameObject("Result Validation Camera");
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
                Camera camera = cameraObject.AddComponent<Camera>();
                camera.scene = scene;
                camera.enabled = false;
                camera.orthographic = true;
                camera.transform.position = Vector3.back * 10.0f;
                camera.targetTexture = target;
                ResultUnitRankingView ranking = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    ranking ??= root.GetComponentInChildren<ResultUnitRankingView>(true);
                    foreach (Canvas canvas in root.GetComponentsInChildren<Canvas>(true))
                    {
                        canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = camera;
                        canvas.planeDistance = 1.0f;
                    }

                    foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (child.name == "03 Team Summary Page")
                        {
                            child.gameObject.SetActive(false);
                        }
                        else if (child.name == "04 Unit Records Page")
                        {
                            child.gameObject.SetActive(true);
                        }
                    }
                }

                if (ranking == null)
                {
                    throw new InvalidOperationException("リザルト一覧がありません。");
                }

                var units = new List<UnitResult>
                {
                    new(0, 0, "Player", "Attacker", 5, 2500, 200, false),
                    new(1, 0, "AI 1", "Shooter", 4, 23850, 1200, false, true, 2, 12340, 800),
                    new(2, 0, "AI 2", "Sniper", 4, 23850, 1200, true, true, 0, 0, 0),
                    new(3, 1, "AI 3", "Gunner", 4, 23850, 1800, false),
                    new(4, 1, "AI 4", "Shooter", 4, 2000, 100, true)
                };
                var result = new MatchResultSnapshot(0, 0, Array.Empty<TeamResult>(), units);
                ranking.Bind(result);
                Canvas.ForceUpdateCanvases();
                var serialized = new SerializedObject(ranking);
                SerializedProperty rows = serialized.FindProperty("_rows");
                string[] expectedRanks = { "01", "02", "02", "04", "05" };
                for (int index = 0; index < result.Units.Count; index++)
                {
                    SerializedProperty row = rows.GetArrayElementAtIndex(index);
                    TMP_Text rank = ReadText(row, "Rank");
                    if (rank.text != expectedRanks[index])
                    {
                        throw new InvalidOperationException("戦績の同順位表示が不正です。");
                    }

                    foreach (string field in new[] { "Kills", "Dealt", "Received" })
                    {
                        TMP_Text text = ReadText(row, field);
                        text.ForceMeshUpdate(true);
                        bool hasParentheses = text.text.Contains("（");
                        if (hasParentheses != result.Units[index].HasPlayerBreakdown || text.isTextOverflowing)
                        {
                            throw new InvalidOperationException($"戦績の内訳表示または文字幅が不正です: {text.text}");
                        }
                    }
                }

                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                texture.Apply();
                Directory.CreateDirectory("output/Results");
                File.WriteAllBytes("output/Results/player-breakdown.png", texture.EncodeToPNG());
                Debug.Log("Result Statistics validation passed: bracketed totals, zero values, tie ranks and text fit.");
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(texture);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        /// <summary>
        /// 保存済みの行設定から実際の文字コンポーネントを取得します。
        /// </summary>
        private static TMP_Text ReadText(SerializedProperty row, string field)
        {
            return (TMP_Text)row.FindPropertyRelative(field).objectReferenceValue;
        }
    }
}
