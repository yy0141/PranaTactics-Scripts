using System;
using UnityEngine;
using UnityEngine.Rendering;

using PranaTactics.Unit;

namespace PranaTactics.Board
{
    /// <summary>
    /// 味方のマップに同心円、目盛り、時計回りの走査線と扇状の残光を描画します。
    /// </summary>
    internal sealed class RadarMapView : IDisposable
    {
        /// <summary>
        /// マップ空間ごとの描画と専用リソースです。
        /// </summary>
        private readonly GameObject[] _roots = new GameObject[2];
        private readonly Renderer[] _renderers = new Renderer[2];
        private readonly MaterialPropertyBlock _properties = new();
        private readonly Material _material;
        private readonly Mesh _mesh;

        /// <summary>
        /// ビルドに含まれる専用シェーダーで平面の索敵表示を作成します。
        /// </summary>
        public RadarMapView(Transform parent)
        {
            Material source = Resources.Load<Material>("Rendering/EnhancedRadarMap");
            if (source == null)
            {
                Debug.LogError("強化レーダーのマップ用マテリアルがありません。");
                return;
            }
            _material = new Material(source);
            _mesh = new Mesh { name = "Enhanced Radar Map Quad" };
            _mesh.vertices = new[]
            {
                new Vector3(-1.0f, 0.0f, -1.0f), new Vector3(-1.0f, 0.0f, 1.0f),
                new Vector3(1.0f, 0.0f, 1.0f), new Vector3(1.0f, 0.0f, -1.0f)
            };
            _mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            _mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _mesh.RecalculateBounds();
            for (int index = 0; index < _roots.Length; index++)
            {
                var root = new GameObject("Enhanced Radar Map");
                root.transform.SetParent(parent, false);
                root.layer = LayerMask.NameToLayer("Unit");
                root.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var renderer = root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                _roots[index] = root;
                _renderers[index] = renderer;
                root.SetActive(false);
            }
        }

        /// <summary>
        /// 使用者の実際の現在地へ追従し、フレームレートに依存しない走査角度を設定します。
        /// </summary>
        public void Refresh(BoardManager board, RadarScan scan, UnitBehavior owner, bool visible)
        {
            Vector2Int coordinate = owner.MicroUnitBehavior.GetCurrentCoordinate();
            Vector3 offset = owner.MicroUnitBehavior.transform.position -
                board.GetMicroPhaseHexCellPosition(coordinate.x, coordinate.y);
            _properties.SetFloat("_SweepAngle", scan.Elapsed / 2.5f);
            for (int index = 0; index < _roots.Length; index++)
            {
                GameObject root = _roots[index];
                if (root == null)
                {
                    continue;
                }
                root.SetActive(visible);
                if (!visible)
                {
                    continue;
                }
                Vector3 center = index == 0 ? board.GetMapHexCellPosition(coordinate.x, coordinate.y)
                    : board.GetMacroPhaseHexCellPosition(coordinate.x, coordinate.y);
                root.transform.position = center + new Vector3(offset.x, 0.2f, offset.z);
                root.transform.localScale = new Vector3(scan.Radius, 1.0f, scan.Radius);
                _renderers[index].SetPropertyBlock(_properties);
            }
        }

        /// <summary>
        /// 索敵終了時に専用のオブジェクト、メッシュとマテリアルを破棄します。
        /// </summary>
        public void Dispose()
        {
            foreach (GameObject root in _roots)
            {
                if (root != null)
                {
                    UnityEngine.Object.Destroy(root);
                }
            }
            if (_material != null)
            {
                UnityEngine.Object.Destroy(_material);
            }
            if (_mesh != null)
            {
                UnityEngine.Object.Destroy(_mesh);
            }
        }
    }
}
