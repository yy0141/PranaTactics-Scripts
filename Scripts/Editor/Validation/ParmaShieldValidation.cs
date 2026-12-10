using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// パルマの実メッシュとマテリアルを検証し、透過を確認できる背景付きプレビューを保存します。
    /// </summary>
    public static class ParmaShieldValidation
    {
        /// <summary>
        /// 専用シェーダーの設定と形状を検証し、実アセットをプレビューシーンで描画します。
        /// </summary>
        [MenuItem("Prana Tactics/Validation/Parma Shield")]
        public static void Validate()
        {
            GameObject prefab = Resources.Load<GameObject>("Trion/Defense/Parma");
            Check(prefab != null, "パルマのPrefabがありません。");
            MeshFilter filter = prefab.GetComponentInChildren<MeshFilter>();
            MeshRenderer renderer = prefab.GetComponentInChildren<MeshRenderer>();
            Material material = renderer.sharedMaterial;
            Check(material != null && material.shader.name == "PranaTactics/Parma Shield", "パルマの専用マテリアルが設定されていません。");
            Check(!ShaderUtil.ShaderHasError(material.shader), "パルマのシェーダーにエラーがあります。");
            foreach (string property in new[] { "_BorderWidth", "_BorderEmission", "_InnerEmission", "_BorderColor", "_InnerColor", "_InnerOpacity" })
            {
                Check(material.HasProperty(property), "設定項目がありません: " + property);
            }

            Bounds bounds = filter.sharedMesh.bounds;
            Vector4 configured = material.GetVector("_ShieldBounds");
            Check(Mathf.Abs(bounds.center.x - configured.x) < 0.001f && Mathf.Abs(bounds.center.z - configured.y) < 0.001f &&
                Mathf.Abs(bounds.extents.x - configured.z) < 0.001f && Mathf.Abs(bounds.extents.z - configured.w) < 0.001f,
                $"シェーダーとメッシュの外形が一致しません。actual={bounds}, configured={configured}");
            Check(Mathf.Approximately(material.GetFloat("_InnerOpacity"), 0.3f), "内側の不透明度が0.3ではありません。");
            RenderPreview(prefab);
            Check(!ShaderUtil.ShaderHasError(material.shader), "描画時にシェーダーエラーが発生しました。");
            Debug.Log("PASS: Parma shield shader, six independent material controls, mesh outline bounds, 0.3 inner opacity and actual prefab rendering. Preview: Documentation/Previews/ParmaShield.png");
        }

        /// <summary>
        /// 市松模様を背面へ置き、輪郭と透け方を実シェーダーで描画します。
        /// </summary>
        private static void RenderPreview(GameObject prefab)
        {
            var preview = new PreviewRenderUtility();
            Material light = null;
            Material dark = null;
            Texture2D texture = null;
            try
            {
                GameObject instance = UnityEngine.Object.Instantiate(prefab);
                instance.hideFlags = HideFlags.HideAndDontSave;
                preview.AddSingleGO(instance);
                Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
                light = new Material(unlit) { hideFlags = HideFlags.HideAndDontSave };
                dark = new Material(unlit) { hideFlags = HideFlags.HideAndDontSave };
                light.SetColor("_BaseColor", new Color(0.20f, 0.25f, 0.30f));
                dark.SetColor("_BaseColor", new Color(0.045f, 0.065f, 0.09f));
                for (int row = -5; row <= 5; row++)
                {
                    for (int column = -6; column <= 6; column++)
                    {
                        GameObject tile = GameObject.CreatePrimitive(PrimitiveType.Quad);
                        tile.hideFlags = HideFlags.HideAndDontSave;
                        UnityEngine.Object.DestroyImmediate(tile.GetComponent<Collider>());
                        tile.transform.position = new Vector3(column * 0.65f, row * 0.65f, 1.2f);
                        tile.transform.localScale = Vector3.one * 0.65f;
                        tile.GetComponent<MeshRenderer>().sharedMaterial = (row + column) % 2 == 0 ? light : dark;
                        preview.AddSingleGO(tile);
                    }
                }

                preview.camera.clearFlags = CameraClearFlags.SolidColor;
                preview.camera.backgroundColor = new Color(0.015f, 0.025f, 0.04f);
                preview.camera.orthographic = true;
                preview.camera.orthographicSize = 3.3f;
                preview.camera.nearClipPlane = 0.1f;
                preview.camera.farClipPlane = 30.0f;
                preview.camera.transform.position = new Vector3(0.0f, 0.0f, -10.0f);
                preview.camera.transform.rotation = Quaternion.identity;
                preview.BeginStaticPreview(new Rect(0.0f, 0.0f, 1000.0f, 800.0f));
                preview.Render(true);
                texture = preview.EndStaticPreview();
                Directory.CreateDirectory("Documentation/Previews");
                File.WriteAllBytes("Documentation/Previews/ParmaShield.png", texture.EncodeToPNG());
            }
            finally
            {
                preview.Cleanup();
                if (texture != null)
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                }
                if (light != null)
                {
                    UnityEngine.Object.DestroyImmediate(light);
                }
                if (dark != null)
                {
                    UnityEngine.Object.DestroyImmediate(dark);
                }
            }
        }

        /// <summary>
        /// 設定または描画の不整合を検証失敗として報告します。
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
