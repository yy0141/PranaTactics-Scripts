using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

using PranaTactics.UI.Screens.SoloStageSelect;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 実際の難易度アイコンの頂点と色を使った比較プレビューを保存します。
    /// </summary>
    public static class DifficultyBadgePreview
    {
        /// <summary>
        /// 4種類のPrefabから描画メッシュを生成し、編集中のシーンを変更せずに描画します。
        /// </summary>
        [MenuItem("Prana Tactics/Preview/Difficulty Badges")]
        public static void SavePreview()
        {
            var preview = new PreviewRenderUtility();
            Material material = null;
            Texture2D texture = null;
            var meshes = new Mesh[4];
            try
            {
                material = new Material(Shader.Find("UI/Default"))
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                MethodInfo populate = typeof(SoloDifficultyIconGraphic).GetMethod(
                    "OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int index = 0; index < 4; index++)
                {
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                        $"Assets/Prefabs/UI/Parts/SoloStageSelectScreen/StageDifficultyView{index + 1:00}.prefab");
                    GameObject instance = Object.Instantiate(prefab);
                    try
                    {
                        SoloDifficultyIconGraphic icon = instance.GetComponent<StageDifficultyView>().Icon as SoloDifficultyIconGraphic;
                        using (var helper = new VertexHelper())
                        {
                            populate.Invoke(icon, new object[] { helper });
                            meshes[index] = new Mesh { name = "Difficulty Badge Preview" };
                            helper.FillMesh(meshes[index]);
                        }
                        Rect rect = icon.rectTransform.rect;
                        float size = Mathf.Min(rect.width, rect.height);
                        var model = new GameObject("Difficulty Badge", typeof(MeshFilter), typeof(MeshRenderer));
                        model.hideFlags = HideFlags.HideAndDontSave;
                        model.GetComponent<MeshFilter>().sharedMesh = meshes[index];
                        model.GetComponent<MeshRenderer>().sharedMaterial = material;
                        model.transform.localScale = Vector3.one / size;
                        model.transform.position = new Vector3(
                            (index - 1.5f) * 1.1f - rect.center.x / size,
                            -rect.center.y / size,
                            0.0f);
                        preview.AddSingleGO(model);
                    }
                    finally
                    {
                        Object.DestroyImmediate(instance);
                    }
                }
                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = new Color(0.025f, 0.04f, 0.055f);
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = 0.60f;
                preview.camera.nearClipPlane = 0.1f;
                preview.camera.farClipPlane = 30.0f;
                preview.camera.transform.position = new Vector3(0.0f, 0.0f, -10.0f);
                preview.camera.transform.rotation = Quaternion.identity;
                preview.BeginStaticPreview(new Rect(0.0f, 0.0f, 1200.0f, 320.0f));
                preview.Render(true);
                texture = preview.EndStaticPreview();
                Directory.CreateDirectory("Documentation/Previews");
                File.WriteAllBytes("Documentation/Previews/DifficultyBadges.png", texture.EncodeToPNG());
                Debug.Log("Difficulty badge preview saved: Documentation/Previews/DifficultyBadges.png");
            }
            finally
            {
                preview.Cleanup();
                foreach (Mesh mesh in meshes)
                {
                    if (mesh != null)
                    {
                        Object.DestroyImmediate(mesh);
                    }
                }
                if (texture != null)
                {
                    Object.DestroyImmediate(texture);
                }
                if (material != null)
                {
                    Object.DestroyImmediate(material);
                }
            }
        }
    }
}
