using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace PranaTactics.Board
{
    /// <summary>
    /// マクロ盤面と戦術マップで共有する都市地図と建物ごとの高さ表示を生成します。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MacroBoardPresentation : MonoBehaviour
    {
        /// <summary>
        /// 高さ数字のサイズ設定が基準とする描画領域の縦解像度です。
        /// </summary>
        private const float k_HeightReferencePixelHeight = 1080.0f;

        /// <summary>
        /// 地面の後、建物輪郭と経路の前に屋根面を重ねる描画順です。
        /// </summary>
        private const int k_RoofRenderQueue = (int)RenderQueue.Transparent - 20;

        /// <summary>
        /// 生成したメッシュとマテリアルの所有権を保持します。
        /// </summary>
        private readonly List<UnityEngine.Object> _ownedAssets = new();

        /// <summary>
        /// 平面表示へ置き換えた投影元の描画状態を保持します。
        /// </summary>
        private readonly List<(Renderer Renderer, bool WasEnabled)> _sourceRenderers = new();

        /// <summary>
        /// 高さ文字の表示を許可するカメラです。未指定の場合はカメラを制限しません。
        /// </summary>
        private Camera _heightCamera;

        /// <summary>
        /// 全体マップ用の高さ文字を特定カメラだけへ限定します。
        /// </summary>
        private bool _limitHeightCamera;

        /// <summary>
        /// カメラ描画イベントの重複購読を防ぎます。
        /// </summary>
        private bool _isRenderingSubscribed;

        /// <summary>
        /// 高さ文字、字形のローカル寸法と建物中央の固定位置です。
        /// </summary>
        private readonly List<(TextMeshPro Label, Bounds GlyphBounds, Vector3 Anchor)> _heightLabels = new();

        /// <summary>
        /// データアセットから読み取った数字の画面上の高さです。
        /// </summary>
        private float _heightPixelSize;

        /// <summary>
        /// 共通の描画設定データです。
        /// </summary>
        private MacroMapStyle _style;

        /// <summary>
        /// 描画解像度に応じて線幅を補正する輪郭線マテリアルです。
        /// </summary>
        private Material _lineMaterial;

        /// <summary>
        /// 全体マップとミニマップでグリッドの表示を切り替える地面マテリアルです。
        /// </summary>
        private Material _groundMaterial;

        /// <summary>
        /// 都市地図の表示ルートです。
        /// </summary>
        private GameObject _mapRoot;

        /// <summary>
        /// 高さ文字だけの表示ルートです。
        /// </summary>
        private GameObject _heightRoot;

        public bool AreHeightsVisible => _heightRoot != null && _heightRoot.activeSelf;
        public int HeightLabelCount { get; private set; }

        /// <summary>
        /// データアセットと既存の全体マップからマクロ表示を初期化します。
        /// </summary>
        /// <param name="mapSource">
        /// 全体マップの建物ルートです。存在しない場合は床データを使用します。
        /// </param>
        /// <param name="projectionOffset">
        /// 全体マップとマクロ盤面の配置差分です。
        /// </param>
        /// <param name="replaceSourceVisuals">
        /// 投影元の立体建物の描画を平面地図へ置き換える場合は<c>true</c>です。
        /// </param>
        /// <param name="heightCamera">
        /// 高さ数字を表示する全体マップカメラです。置き換え時に未指定の場合は数字を描画しません。
        /// </param>
        public void Initialize(IReadOnlyDictionary<Vector2Int, HexCell> cells, Transform mapSource,
            Vector3 projectionOffset, bool replaceSourceVisuals = false, Camera heightCamera = null)
        {
            if (cells == null)
            {
                throw new ArgumentNullException(nameof(cells));
            }

            Clear();
            _heightCamera = heightCamera;
            _limitHeightCamera = replaceSourceVisuals || heightCamera != null;
            MacroMapStyle style = Resources.Load<MacroMapStyle>("Rendering/Board/MacroMapStyle");
            Material template = Resources.Load<Material>("Rendering/Board/MacroUrbanSurface");
            Material lineTemplate = Resources.Load<Material>("Rendering/Board/MacroUrbanLines");
            if (style == null || template == null || lineTemplate == null)
            {
                Debug.LogError("マクロ地図の配色データまたはマテリアルがありません。", this);
                return;
            }

            if (cells.Count == 0)
            {
                return;
            }

            _style = style;
            _mapRoot = CreateRoot("Macro City Map", transform);
            Material ground = CreateMaterial(template, style.GroundColor, style.GridColor, style.GridWidth);
            _groundMaterial = ground;
            Material roof = CreateMaterial(template, style.RoofColor, style.GridColor, 0.0f);
            roof.SetFloat("_ShowGrid", 0.0f);
            roof.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            roof.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            roof.SetInt("_ZWrite", 0);
            roof.renderQueue = k_RoofRenderQueue;
            Vector2 spacing = ConfigureGrid(cells, ground);
            Bounds? boardBounds = null;
            var properties = new MaterialPropertyBlock();
            foreach (HexCell cell in cells.Values)
            {
                if (cell == null || !cell.TryGetComponent(out MeshRenderer renderer))
                {
                    continue;
                }

                _mapRoot.layer = cell.gameObject.layer;
                Bounds bounds = renderer.bounds;
                Bounds combined = boardBounds ?? bounds;
                combined.Encapsulate(bounds);
                boardBounds = combined;
                renderer.GetPropertyBlock(properties);
                properties.SetVector("_CellFrame", new Vector4(bounds.center.x, bounds.center.z,
                    1.0f / bounds.extents.x, 1.0f / bounds.extents.z));
                renderer.sharedMaterial = ground;
                renderer.SetPropertyBlock(properties);
            }

            if (boardBounds.HasValue)
            {
                CreateBoardFrame(template, style.FrameColor, boardBounds.Value);
                if (spacing.x > 0.0f && spacing.y > 0.0f)
                {
                    CreateGroundUnderlay(cells, ground, spacing, boardBounds.Value.min.y - 0.02f);
                }
            }

            _lineMaterial = new Material(lineTemplate);
            _ownedAssets.Add(_lineMaterial);
            var geometry = new MacroMapGeometry(style);
            geometry.Build(cells, mapSource, projectionOffset);
            CreateMeshObject("Roofs", geometry.RoofMesh, roof);
            CreateMeshObject("Roof Outlines and Details", geometry.LineMesh, _lineMaterial);
            CreateHeightLabels(geometry.Buildings, style);
            SubscribeCameraRendering();
            if (replaceSourceVisuals && mapSource != null)
            {
                foreach (Renderer renderer in mapSource.GetComponentsInChildren<Renderer>(true))
                {
                    _sourceRenderers.Add((renderer, renderer.enabled));
                    renderer.enabled = false;
                }
            }
        }

        /// <summary>
        /// 通常パイプラインとSRPのカメラ描画開始を購読します。
        /// </summary>
        private void OnEnable()
        {
            if (_mapRoot != null)
            {
                SubscribeCameraRendering();
            }
        }

        /// <summary>
        /// 明示初期化するEditor検証でもカメラ描画イベントを購読します。
        /// </summary>
        private void SubscribeCameraRendering()
        {
            if (_isRenderingSubscribed)
            {
                return;
            }

            Camera.onPreCull += PrepareHeightLabels;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            _isRenderingSubscribed = true;
        }

        /// <summary>
        /// カメラ描画開始の購読を解除します。
        /// </summary>
        private void OnDisable()
        {
            UnsubscribeCameraRendering();
        }

        /// <summary>
        /// 再生成、非表示と破棄時にカメラ描画の購読を解除します。
        /// </summary>
        private void UnsubscribeCameraRendering()
        {
            Camera.onPreCull -= PrepareHeightLabels;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            _isRenderingSubscribed = false;
        }

        /// <summary>
        /// SRPの描画対象カメラへ高さ文字の表示条件を適用します。
        /// </summary>
        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            PrepareHeightLabels(camera);
        }

        /// <summary>
        /// 全体マップの高さ文字をミニマップへ描かず、描画直前に画面サイズを補正します。
        /// </summary>
        private void PrepareHeightLabels(Camera camera)
        {
            if (!_limitHeightCamera)
            {
                return;
            }

            bool isHeightCamera = _heightCamera != null && camera == _heightCamera;
            if (_lineMaterial != null && _style != null)
            {
                _lineMaterial.SetFloat("_MinimumOutlinePixels", isHeightCamera ? 0.0f : _style.MinimapOutlinePixelWidth);
                _lineMaterial.SetFloat("_MinimumDetailPixels", isHeightCamera ? 0.0f : _style.MinimapDetailPixelWidth);
            }
            if (_groundMaterial != null)
            {
                _groundMaterial.SetFloat("_ShowGrid", isHeightCamera ? 1.0f : 0.0f);
            }
            foreach ((TextMeshPro label, Bounds glyphBounds, Vector3 anchor) in _heightLabels)
            {
                label.renderer.forceRenderingOff = !isHeightCamera;
            }

            if (isHeightCamera)
            {
                UpdateHeightLabelScale(camera);
            }
        }

        /// <summary>
        /// 六角マスの輪郭が見えるよう、盤面の下に濃色の地図枠を敷きます。
        /// </summary>
        private void CreateBoardFrame(Material template, Color color, Bounds bounds)
        {
            bounds.Expand(new Vector3(6.0f, 0.0f, 6.0f));
            float height = bounds.min.y - 0.04f;
            var mesh = new Mesh
            {
                name = "Tactical Map Frame",
                vertices = new[]
                {
                    new Vector3(bounds.min.x, height, bounds.min.z),
                    new Vector3(bounds.min.x, height, bounds.max.z),
                    new Vector3(bounds.max.x, height, bounds.max.z),
                    new Vector3(bounds.max.x, height, bounds.min.z)
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            mesh.RecalculateBounds();
            Material material = CreateMaterial(template, color, color, 0.0f);
            material.SetFloat("_ShowGrid", 0.0f);
            CreateMeshObject("Board Frame", mesh, material);
        }

        /// <summary>
        /// セルの実配置から隣り合う六角形を敷き、表示用の地面でメッシュ間の隙間を埋めます。
        /// </summary>
        private void CreateGroundUnderlay(IReadOnlyDictionary<Vector2Int, HexCell> cells,
            Material ground, Vector2 spacing, float height)
        {
            float tip = spacing.sqrMagnitude / (2.0f * spacing.x);
            float corner = spacing.x - tip;
            var corners = new Vector3[]
            {
                new(tip, 0, 0), new(corner, 0, -spacing.y), new(-corner, 0, -spacing.y),
                new(-tip, 0, 0), new(-corner, 0, spacing.y), new(corner, 0, spacing.y)
            };
            var vertices = new List<Vector3>(cells.Count * 7);
            var triangles = new List<int>(cells.Count * 18);
            foreach (HexCell cell in cells.Values)
            {
                if (cell == null)
                {
                    continue;
                }

                int centerIndex = vertices.Count;
                Vector3 center = cell.transform.position;
                center.y = height;
                vertices.Add(center);
                for (int index = 0; index < corners.Length; index++)
                {
                    vertices.Add(center + corners[index]);
                    triangles.Add(centerIndex);
                    triangles.Add(centerIndex + 1 + index);
                    triangles.Add(centerIndex + 1 + (index + 1) % corners.Length);
                }
            }

            var mesh = new Mesh { name = "Tactical Map Ground", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            CreateMeshObject("Ground Underlay", mesh, ground);
        }

        /// <summary>
        /// セルの実座標から地面のヘックス線の配置を設定します。
        /// </summary>
        private static Vector2 ConfigureGrid(
            IReadOnlyDictionary<Vector2Int, HexCell> cells, Material ground)
        {
            HexCell reference = null;
            Vector2Int coordinate = default;
            float stepX = 0.0f;
            float stepZ = 0.0f;
            foreach (KeyValuePair<Vector2Int, HexCell> entry in cells)
            {
                if (reference == null)
                {
                    reference = entry.Value;
                    coordinate = entry.Key;
                    continue;
                }

                Vector3 delta = entry.Value.transform.position - reference.transform.position;
                if (entry.Key.x != coordinate.x)
                {
                    stepX = delta.x / (entry.Key.x - coordinate.x);
                }

                if (entry.Key.y != coordinate.y)
                {
                    stepZ = delta.z / (entry.Key.y - coordinate.y);
                }

                if (stepX != 0.0f && stepZ != 0.0f)
                {
                    break;
                }
            }

            if (reference == null || stepX == 0.0f || stepZ == 0.0f)
            {
                return Vector2.zero;
            }

            Vector3 position = reference.transform.position;
            Vector3 extents = reference.GetComponent<MeshRenderer>().bounds.extents;
            var grid = new Vector4(position.x - coordinate.x * stepX,
                position.z - coordinate.y * stepZ, stepX, stepZ);
            ground.SetFloat("_WorldGrid", 1.0f);
            ground.SetVector("_GridFrame", grid);
            ground.SetVector("_HexExtents", new Vector4(extents.x, extents.z, 0, 0));
            ground.SetFloat("_GridParity", (coordinate.x + coordinate.y) & 1);
            return new Vector2(Mathf.Abs(stepX), Mathf.Abs(stepZ));
        }

        /// <summary>
        /// 建物ごとの屋根中央へ数字を1つずつ配置します。
        /// </summary>
        private void CreateHeightLabels(IReadOnlyList<MacroBuildingFootprint> buildings, MacroMapStyle style)
        {
            _heightRoot = CreateRoot("Height Labels", _mapRoot.transform);
            _heightPixelSize = style.HeightPixelSize;
            TMP_FontAsset font = TMP_Settings.defaultFontAsset;
            if (font == null)
            {
                Debug.LogError("マクロ地図の高さ表示に使用する既定フォントがありません。", this);
                _heightRoot.SetActive(false);
                return;
            }

            var heightMaterial = new Material(font.material);
            heightMaterial.renderQueue = (int)RenderQueue.Overlay + 100;
            heightMaterial.EnableKeyword("OUTLINE_ON");
            heightMaterial.SetColor(ShaderUtilities.ID_OutlineColor, style.HeightHaloColor);
            heightMaterial.SetFloat(ShaderUtilities.ID_OutlineWidth, style.HeightHaloWidth);
            _ownedAssets.Add(heightMaterial);
            foreach (MacroBuildingFootprint building in buildings)
            {
                GameObject labelObject = CreateRoot("Roof Height " + building.Name, _heightRoot.transform);
                labelObject.transform.position = new Vector3(building.Center.x, 0.15f, building.Center.z);
                labelObject.transform.rotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);
                TextMeshPro label = labelObject.AddComponent<TextMeshPro>();
                label.text = building.Floor.ToString();
                label.font = font;
                label.fontSharedMaterial = heightMaterial;
                label.renderer.sortingOrder = 10;
                label.fontSize = 32.0f;
                label.fontStyle = FontStyles.Bold;
                label.alignment = TextAlignmentOptions.MidlineGeoAligned;
                label.color = style.HeightColor;
                label.rectTransform.sizeDelta = new Vector2(12.0f, 10.0f);
                label.UpdateMeshPadding();
                label.ForceMeshUpdate();
                Bounds glyphBounds = label.textBounds;
                Vector3 anchor = label.transform.position;
                _heightLabels.Add((label, glyphBounds, anchor));
                label.transform.position = anchor - label.transform.TransformVector(glyphBounds.center);
                HeightLabelCount++;
            }

            _heightRoot.SetActive(false);
        }

        /// <summary>
        /// 高さ文字の表示を切り替えます。
        /// </summary>
        public void ToggleHeights()
        {
            if (_heightRoot != null)
            {
                _heightRoot.SetActive(!AreHeightsVisible);
            }
        }

        /// <summary>
        /// カメラ更新後に投影倍率と解像度を補正し、ズーム値に応じた画面比率へ数字を合わせます。
        /// </summary>
        /// <remarks>
        /// サイズ設定は描画領域の縦1080pxを基準とし、実際の縦解像度に比例させます。
        /// OSのDPI設定や物理画面寸法へ依存せず、高解像度表示でも画面に対する比率を維持します。
        /// </remarks>
        /// <param name="camera">
        /// 現在表示するカメラです。透視投影と正射影の両方に対応します。
        /// </param>
        /// <param name="zoomOut">
        /// マクロのズーム値です。全体マップでは既定の文字サイズを使用します。
        /// </param>
        public void UpdateHeightLabelScale(Camera camera, float zoomOut = 1.0f)
        {
            if (!AreHeightsVisible || camera == null || camera.pixelHeight <= 0)
            {
                return;
            }

            float pixelSize = !_limitHeightCamera && _style != null
                ? _style.GetHeightPixelSize(zoomOut) : _heightPixelSize;
            pixelSize *= camera.pixelHeight / k_HeightReferencePixelHeight;
            foreach ((TextMeshPro label, Bounds glyphBounds, Vector3 anchor) in _heightLabels)
            {
                Vector3 center = camera.WorldToScreenPoint(anchor);
                Vector3 above = camera.WorldToScreenPoint(anchor + label.transform.up);
                float pixelsPerUnit = Vector2.Distance(new Vector2(center.x, center.y),
                    new Vector2(above.x, above.y));
                if (center.z <= 0.0f || pixelsPerUnit <= 0.001f)
                {
                    continue;
                }

                float scale = pixelSize / (Mathf.Max(0.001f, glyphBounds.size.y) * pixelsPerUnit);
                label.transform.localScale = Vector3.one * scale;
                label.transform.position = anchor - label.transform.TransformVector(glyphBounds.center);
            }
        }

        /// <summary>
        /// 所有する描画アセットと生成物を破棄します。
        /// </summary>
        public void Clear()
        {
            UnsubscribeCameraRendering();
            foreach ((Renderer renderer, bool wasEnabled) in _sourceRenderers)
            {
                if (renderer != null)
                {
                    renderer.enabled = wasEnabled;
                }
            }

            _sourceRenderers.Clear();
            _style = null;
            _lineMaterial = null;
            _groundMaterial = null;
            _heightCamera = null;
            _limitHeightCamera = false;
            if (_mapRoot != null)
            {
                _mapRoot.SetActive(false);
                Release(_mapRoot);
            }

            foreach (UnityEngine.Object asset in _ownedAssets)
            {
                Release(asset);
            }

            _ownedAssets.Clear();
            _heightLabels.Clear();
            _mapRoot = null;
            _heightRoot = null;
            HeightLabelCount = 0;
        }

        /// <summary>
        /// コンポーネント破棄時に実行時アセットを解放します。
        /// </summary>
        private void OnDestroy()
        {
            Clear();
        }

        /// <summary>
        /// 実行中は遅延破棄し、Editorのプレビュー検証では即時に解放します。
        /// </summary>
        private static void Release(UnityEngine.Object asset)
        {
            if (asset == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(asset);
            }
            else
            {
                DestroyImmediate(asset);
            }
        }

        /// <summary>
        /// 配色データを適用した専用マテリアルを生成します。
        /// </summary>
        private Material CreateMaterial(Material template, Color surface, Color grid, float width)
        {
            var material = new Material(template);
            material.SetColor("_SurfaceColor", surface);
            material.SetColor("_GridColor", grid);
            material.SetFloat("_GridWidth", width);
            _ownedAssets.Add(material);
            return material;
        }

        /// <summary>
        /// コライダーを追加せず表示用メッシュを配置します。
        /// </summary>
        private void CreateMeshObject(string name, Mesh mesh, Material material)
        {
            _ownedAssets.Add(mesh);
            GameObject child = CreateRoot(name, _mapRoot.transform);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        /// <summary>
        /// 親と同じ描画レイヤーに表示オブジェクトを生成します。
        /// </summary>
        private static GameObject CreateRoot(string name, Transform parent)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            child.layer = parent.gameObject.layer;
            return child;
        }
    }
}
