using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

using PranaTactics.Board;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 選択したフィールドの地形Prefabから、ミクロの接地高を焼き込みます。
    /// </summary>
    internal static class FieldSurfaceBaker
    {
        private const string k_Menu = "Assets/Prana Tactics/Bake Field Surfaces";

        [MenuItem(k_Menu, true)]
        private static bool CanBakeSelectedField()
        {
            return Selection.activeObject is FieldDefinition && !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        /// <summary>
        /// 全マスの足場を確認できた場合に限り、盤面の接地高アセットを更新します。
        /// </summary>
        [MenuItem(k_Menu)]
        private static void BakeSelectedField()
        {
            var field = (FieldDefinition)Selection.activeObject;
            BoardData board = field.BoardData;
            if (board == null || board.BoardJson == null || field.TerrainPrefab == null)
            {
                throw new InvalidOperationException("盤面JSONと地形Prefabを設定してください。");
            }

            JObject rows = JObject.Parse(board.BoardJson.text);
            JArray[] cells = Enumerable.Range(1, rows.Count)
                .Select(index => rows[index.ToString()] as JArray).ToArray();
            if (cells.Length == 0 || cells[0] == null || cells[0].Count == 0 ||
                cells.Any(row => row == null || row.Count != cells[0].Count))
            {
                throw new InvalidOperationException("盤面JSONは1始まりの連続した行番号と同じ幅の配列で指定してください。");
            }

            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var terrain = (GameObject)PrefabUtility.InstantiatePrefab(field.TerrainPrefab, preview);
                terrain.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Physics.SyncTransforms();
                float[] heights = MeasureSurfaces(board, cells, terrain);
                SaveSurfaces(board, cells[0].Count, heights);
                Debug.Log($"{field.name} の接地高を {heights.Count(height => height >= 0.0f)} マス焼き込みました。", field);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        /// <summary>
        /// 盤面の各セル中心で、Wallレイヤー上の最上面を採寸します。
        /// </summary>
        private static float[] MeasureSurfaces(BoardData board, JArray[] cells, GameObject terrain)
        {
            int wallLayer = LayerMask.NameToLayer("Wall");
            Collider[] colliders = terrain.GetComponentsInChildren<Collider>()
                .Where(collider => collider.enabled && collider.gameObject.layer == wallLayer).ToArray();
            if (colliders.Length == 0)
            {
                throw new InvalidOperationException("地形にWallレイヤーの有効なColliderがありません。");
            }

            float rayTop = colliders.Max(collider => collider.bounds.max.y) + 1.0f;
            float distance = rayTop - colliders.Min(collider => collider.bounds.min.y) + 1.0f;
            float spacingX = BoardCellGeometry.GetHorizontalSpacing(board.Scale);
            float spacingZ = BoardCellGeometry.GetVerticalSpacing(board.Scale);
            int width = cells[0].Count;
            var heights = Enumerable.Repeat(-1.0f, width * cells.Length).ToArray();
            for (int row = 0; row < cells.Length; row++)
            {
                for (int column = 0; column < width; column++)
                {
                    int floor = cells[row][column].Value<int>();
                    if (floor == -1)
                    {
                        continue;
                    }
                    if (board.GetSpacePrefab(floor) == null)
                    {
                        throw new InvalidOperationException($"マス ({column + 1}, {row + 1}) の段数 {floor} に対応するPrefabがありません。");
                    }

                    var ray = new Ray(new Vector3(-column * spacingX, rayTop, -row * spacingZ), Vector3.down);
                    float height = -1.0f;
                    foreach (Collider collider in colliders)
                    {
                        if (collider.Raycast(ray, out RaycastHit hit, distance))
                        {
                            height = Mathf.Max(height, hit.point.y);
                        }
                    }
                    if (height < 0.0f)
                    {
                        throw new InvalidOperationException($"マス ({column + 1}, {row + 1}) の中心に有効な足場がありません。");
                    }
                    heights[row * width + column] = height;
                }
            }
            return heights;
        }

        /// <summary>
        /// 盤面専用の接地高アセットを保存して、盤面に関連付けます。
        /// </summary>
        private static void SaveSurfaces(BoardData board, int width, float[] heights)
        {
            string path = Path.ChangeExtension(AssetDatabase.GetAssetPath(board), null) + "_Surfaces.asset";
            BoardSurfaceData surface = AssetDatabase.LoadAssetAtPath<BoardSurfaceData>(path);
            if (surface == null)
            {
                surface = ScriptableObject.CreateInstance<BoardSurfaceData>();
                AssetDatabase.CreateAsset(surface, path);
            }

            var data = new SerializedObject(surface);
            data.FindProperty("_boardJson").objectReferenceValue = board.BoardJson;
            data.FindProperty("_width").intValue = width;
            SerializedProperty values = data.FindProperty("_heights");
            values.arraySize = heights.Length;
            for (int index = 0; index < heights.Length; index++)
            {
                values.GetArrayElementAtIndex(index).floatValue = heights[index];
            }
            data.ApplyModifiedProperties();
            var boardSettings = new SerializedObject(board);
            boardSettings.FindProperty("_surfaceData").objectReferenceValue = surface;
            boardSettings.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }
    }
}
