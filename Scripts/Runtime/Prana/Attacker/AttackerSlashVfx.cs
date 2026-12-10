using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

using PranaTactics.Combat;
using PranaTactics.Match.Phases;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Prana
{
    /// <summary>
    /// 短剣・鞭・刀の刃と残像を生成し、同じ中心線上で近接接触を確認します。
    /// </summary>
    [DefaultExecutionOrder(32100)]
    [DisallowMultipleComponent]
    public sealed class AttackerSlashVfx : MonoBehaviour
    {
        private const int k_SegmentCount = 32;
        private const int k_LayerCount = 4;
        private const int k_VertexCount = (k_SegmentCount + 1) * 4 * k_LayerCount;
        private const float k_CollisionStep = 1.0f / 90.0f;

        /// <summary>
        /// 移動したUnitのColliderを同じ描画フレーム内で同期済みか確認します。
        /// </summary>
        private static int s_lastContactSyncFrame = -1;

        private int SlashLayerCount => _isKatana ? 1 : k_LayerCount;

        /// <summary>
        /// 有効な場合は刀、無効な場合は距離に応じた短剣と鞭を描画します。
        /// </summary>
        [SerializeField]
        private bool _isKatana;

        /// <summary>
        /// ビルドに含める斬撃専用の加算描画マテリアルです。
        /// </summary>
        [SerializeField]
        private Material _material;

        /// <summary>
        /// 刃の外縁と残像の発光色です。
        /// </summary>
        [ColorUsage(true, true)]
        [SerializeField]
        private Color _color = new Color(0.7f, 0.8f, 1.5f, 1.0f);

        private readonly Vector3[] _points = new Vector3[k_SegmentCount + 1];
        private readonly Vector3[] _vertices = new Vector3[k_VertexCount];
        private readonly Color[] _colors = new Color[k_VertexCount];
        private Collider[] _overlaps = new Collider[32];
        /// <summary>
        /// 前進する斬撃波の更新間を掃引し、薄いシールドへの接触を取りこぼさないためのバッファです。
        /// </summary>
        private RaycastHit[] _sweepHits = new RaycastHit[32];
        private AttackerSlashShape _shape;
        private AttackerPranaBase _owner;
        private PranamContext _context;
        private Mesh _mesh;
        private float _duration;
        private float _elapsed;
        private bool _isReady;
        private bool _hasFinished;
        private PhysicsScene _physics;
        private UnbraArmPose _armPose;
        private UnbraFirstPersonArm _firstPersonArm;
        private Transform _katana;

        public AttackerSlashMode Mode => _shape.Mode;
        public bool HasArmPose => _armPose != null;
        internal bool IsFirstPersonArmActive => _isReady && !_hasFinished &&
            MatchPhaseManager.Instance != null && MatchPhaseManager.Instance.CurrentPhase == MatchPhase.Micro &&
            IsAttackFrame(_elapsed / _duration);

        /// <summary>
        /// 一人称の腕を描画する攻撃区間かを判定します。
        /// </summary>
        public static bool IsAttackFrame(float normalizedTime)
        {
            return normalizedTime > 0.0f && normalizedTime < 1.0f;
        }

        /// <summary>
        /// 同期された発動情報から、途中で変化しない斬撃形状を作成します。
        /// </summary>
        public void Initialize(AttackerPranaBase owner, PranamContext context)
        {
            _owner = owner != null ? owner : throw new ArgumentNullException(nameof(owner));
            Configure(context);
            if ((string.Equals(context.DefinitionId, "Unbra", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(context.DefinitionId, "Zephyr", StringComparison.OrdinalIgnoreCase)) &&
                UnitManager.Instance != null && UnitManager.Instance.TryGetUnit(context.PlayerId, out UnitBehavior unit) &&
                unit.Status != null && unit.Status.UnitName != "Bot")
            {
                SetArmModel(unit.MicroUnitBehavior?.Model?.transform, unit.Status.UnitName);
                if (_armPose != null)
                {
                    _firstPersonArm = UnbraFirstPersonArm.Create(unit, context.IsMain,
                        () => IsFirstPersonArmActive, RenderCurrentPose);
                }
            }
        }

        /// <summary>
        /// 斬撃の描画をモデルの使用側の腕へ接続します。
        /// </summary>
        public void SetArmModel(Transform model, string characterName = null)
        {
            _armPose?.Restore();
            _armPose = _context != null ? UnbraArmPose.Create(model, _context.IsMain, characterName == "影山 朔") : null;
            if (_armPose != null && Mode == AttackerSlashMode.Katana && _katana == null)
            {
                GameObject prefab = Resources.Load<GameObject>("Model/Presentation/SakuZephyrKatana");
                if (prefab != null)
                {
                    _katana = Instantiate(prefab, transform).transform;
                }
            }
            if (_katana != null)
            {
                _katana.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// Editorのプレビュー用に、接触処理を持たない同じ描画を準備します。
        /// </summary>
        public void PreparePreview(PranamContext context)
        {
            _owner = null;
            Configure(context);
        }

        /// <summary>
        /// 距離・マス寸法・再生時間を検証し、描画バッファを準備します。
        /// </summary>
        private void Configure(PranamContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _armPose?.Restore();
            _armPose = null;
            if (_katana != null)
            {
                _katana.gameObject.SetActive(false);
            }
            _firstPersonArm?.Dispose();
            _firstPersonArm = null;
            _shape = new AttackerSlashShape(_isKatana, context.MeleeStartDistance,
                context.MeleeRange, context.MeleeCellSpacing, context.MeleeLungeDistance, context.IsMain);
            if (float.IsNaN(context.MeleeDuration) || float.IsInfinity(context.MeleeDuration) || context.MeleeDuration <= 0.0f)
            {
                throw new ArgumentOutOfRangeException(nameof(context), "斬撃の再生時間が不正です。");
            }

            _duration = context.MeleeDuration;
            _elapsed = 0.0f;
            _hasFinished = false;
            _physics = _owner != null ? gameObject.scene.GetPhysicsScene() : default;
            CreateMesh();
            _isReady = true;
            RenderPreview(0.0f);
        }

        /// <summary>
        /// 色、刃の芯、二段階の残像を保持するメッシュを一度確保します。
        /// </summary>
        private void CreateMesh()
        {
            if (_mesh != null)
            {
                return;
            }

            Material material = _material != null ? _material : Resources.Load<Material>("VFX/AttackerSlash");
            if (material == null)
            {
                throw new MissingReferenceException("斬撃VFXのマテリアルが設定されていません。");
            }

            _mesh = new Mesh { name = "Procedural Attacker Slash" };
            _mesh.MarkDynamic();
            var uv = new Vector2[k_VertexCount];
            int planeCount = _isKatana ? 1 : 2;
            var indices = new int[k_SegmentCount * 6 * planeCount * SlashLayerCount];
            int triangle = 0;
            for (int layer = 0; layer < SlashLayerCount; layer++)
            {
                int offset = layer * (k_SegmentCount + 1) * 4;
                for (int index = 0; index <= k_SegmentCount; index++)
                {
                    for (int plane = 0; plane < planeCount; plane++)
                    {
                        int vertex = offset + index * 4 + plane * 2;
                        uv[vertex] = new Vector2(index / (float)k_SegmentCount, 0.0f);
                        uv[vertex + 1] = new Vector2(index / (float)k_SegmentCount, 1.0f);
                        if (index == k_SegmentCount)
                        {
                            continue;
                        }

                        indices[triangle++] = vertex;
                        indices[triangle++] = vertex + 4;
                        indices[triangle++] = vertex + 1;
                        indices[triangle++] = vertex + 1;
                        indices[triangle++] = vertex + 4;
                        indices[triangle++] = vertex + 5;
                    }
                }
            }

            _mesh.vertices = _vertices;
            _mesh.uv = uv;
            _mesh.triangles = indices;
            var visual = new GameObject("Blade and Afterimage", typeof(MeshFilter), typeof(MeshRenderer));
            visual.layer = gameObject.layer;
            visual.transform.SetParent(transform, false);
            visual.GetComponent<MeshFilter>().sharedMesh = _mesh;
            MeshRenderer renderer = visual.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>
        /// Animatorの次の評価前に腕の姿勢を戻します。
        /// </summary>
        private void Update()
        {
            _armPose?.Restore();
        }

        /// <summary>
        /// Unitの移動後に、描画と同じ軌道で接触を判定して斬撃を描画します。
        /// </summary>
        private void LateUpdate()
        {
            if (!_isReady || _owner == null || _hasFinished ||
                MatchPhaseManager.Instance == null || MatchPhaseManager.Instance.CurrentPhase != MatchPhase.Micro)
            {
                return;
            }

            float next = Mathf.Min(_duration, _elapsed + Time.deltaTime);
            while (_elapsed < next)
            {
                float previousTime = _elapsed / _duration;
                _elapsed = Mathf.Min(next, _elapsed + k_CollisionStep);
                float time = _elapsed / _duration;
                if (_shape.HasActiveContact(time))
                {
                    CheckContacts(time, previousTime);
                }
            }

            RenderPreview(_elapsed / _duration);
            if (_elapsed >= _duration)
            {
                _hasFinished = true;
                _owner.DestroyPrana();
            }
        }

        /// <summary>
        /// 任意の正規化時刻で、当たり判定なしに実際の斬撃メッシュを描画します。
        /// </summary>
        public void RenderPreview(float time, Camera firstPersonCamera = null)
        {
            if (!_isReady)
            {
                return;
            }

            Transform katana = _armPose != null && Mode == AttackerSlashMode.Katana ? _katana : null;
            if (katana != null)
            {
                katana.gameObject.SetActive(IsAttackFrame(time));
            }
            Vector3? hand = _armPose != null
                ? transform.InverseTransformPoint(_armPose.Apply(transform, _shape.Mode, time, firstPersonCamera, katana))
                : null;
            for (int layer = 0; layer < SlashLayerCount; layer++)
            {
                float delay = layer < 2 ? 0.0f : (layer - 1) * 0.07f;
                float sampleTime = Mathf.Max(0.0f, time - delay);
                FillPoints(sampleTime, hand);
                float widthScale = layer == 1 ? 0.22f : 1.0f;
                float strength = layer == 1 ? 1.0f : layer == 0 ? 0.65f : layer == 2 ? 0.20f : 0.08f;
                Color color = layer == 1 ? new Color(1.8f, 1.9f, 2.0f, 1.0f) : _color;
                color.a = AttackerSlashShape.GetOpacity(sampleTime) * strength * AttackerSlashShape.GetOpacity(time);
                if (_isKatana)
                {
                    float formation = Mathf.SmoothStep(0.0f, 1.0f,
                        Mathf.InverseLerp(AttackerSlashShape.KatanaWaveStart, 0.40f, time));
                    color.a = formation * AttackerSlashShape.GetOpacity(time);
                }
                WriteRibbon(layer, widthScale, color);
            }

            _mesh.vertices = _vertices;
            _mesh.colors = _colors;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (_shape.Reach * 2.0f + _shape.CellSpacing));
        }

        /// <summary>
        /// 現在の攻撃フレームを、指定された描画視点で更新します。
        /// </summary>
        internal void RenderCurrentPose(Camera firstPersonCamera)
        {
            if (!_hasFinished)
            {
                RenderPreview(_elapsed / _duration, firstPersonCamera);
            }
        }

        /// <summary>
        /// 四角い板に見えないよう、二方向へ薄い刃を組み合わせます。
        /// </summary>
        private void WriteRibbon(int layer, float widthScale, Color color)
        {
            int offset = layer * (k_SegmentCount + 1) * 4;
            for (int index = 0; index <= k_SegmentCount; index++)
            {
                Vector3 tangent = _points[Mathf.Min(index + 1, k_SegmentCount)] - _points[Mathf.Max(index - 1, 0)];
                Vector3 side = Vector3.Cross(Vector3.up, tangent).normalized;
                if (side.sqrMagnitude < 0.0001f)
                {
                    side = Vector3.right;
                }
                if (_isKatana)
                {
                    side = (side + Vector3.up).normalized;
                }

                float width = _shape.GetHalfWidth(index / (float)k_SegmentCount) * widthScale;
                int vertex = offset + index * 4;
                _vertices[vertex] = Vector3.ClampMagnitude(_points[index] - side * width, _shape.Reach);
                _vertices[vertex + 1] = Vector3.ClampMagnitude(_points[index] + side * width, _shape.Reach);
                _vertices[vertex + 2] = Vector3.ClampMagnitude(_points[index] - Vector3.up * width * 0.6f, _shape.Reach);
                _vertices[vertex + 3] = Vector3.ClampMagnitude(_points[index] + Vector3.up * width * 0.6f, _shape.Reach);
                for (int corner = 0; corner < 4; corner++)
                {
                    _colors[vertex + corner] = color;
                }
            }
        }

        /// <summary>
        /// 描画と物理問い合わせが共有する中心線を取得します。
        /// </summary>
        private void FillPoints(float time, Vector3? hand)
        {
            Vector3 offset = hand.HasValue && Mode != AttackerSlashMode.Katana
                ? hand.Value - _shape.GetPoint(time, 0.0f) : Vector3.zero;
            for (int index = 0; index <= k_SegmentCount; index++)
            {
                float along = index / (float)k_SegmentCount;
                _points[index] = Vector3.ClampMagnitude(_shape.GetPoint(time, along) + offset * (1.0f - along), _shape.Reach);
            }
        }

        /// <summary>
        /// 刃の中心線に沿うカプセルで接触を調べ、シールドを先に処理します。
        /// </summary>
        private void CheckContacts(float time, float previousTime)
        {
            if (s_lastContactSyncFrame != Time.frameCount)
            {
                Physics.SyncTransforms();
                s_lastContactSyncFrame = Time.frameCount;
            }

            Vector3? hand = _armPose != null && Mode != AttackerSlashMode.Katana
                ? transform.InverseTransformPoint(_armPose.Apply(transform, Mode, time, null, null))
                : null;
            FillPoints(time, hand);
            for (int index = 1; index <= k_SegmentCount; index++)
            {
                if (_shape.Mode == AttackerSlashMode.Katana && previousTime >= 0.40f)
                {
                    int sweptCount = FindWaveContacts(index, previousTime);
                    ApplyContacts(sweptCount);
                    Array.Clear(_overlaps, 0, sweptCount);
                }

                int count = FindContacts(index);
                ApplyContacts(count);
                Array.Clear(_overlaps, 0, count);
            }
        }

        /// <summary>
        /// 形成を終えた斬撃波の平行移動をカプセルで掃引し、描画更新間の接触も取得します。
        /// </summary>
        private int FindWaveContacts(int index, float previousTime)
        {
            Vector3 from = transform.TransformPoint(_shape.GetPoint(previousTime, (index - 1) / (float)k_SegmentCount));
            Vector3 to = transform.TransformPoint(_shape.GetPoint(previousTime, index / (float)k_SegmentCount));
            Vector3 delta = transform.TransformPoint(_points[index]) - to;
            float distance = delta.magnitude;
            if (distance <= 0.00001f)
            {
                return 0;
            }

            float radius = Mathf.Max(_shape.GetHalfWidth(index / (float)k_SegmentCount),
                _shape.GetHalfWidth((index - 1) / (float)k_SegmentCount));
            int count;
            while (true)
            {
                count = _physics.CapsuleCast(from, to, radius, delta / distance,
                    _sweepHits, distance, ~0, QueryTriggerInteraction.Collide);
                if (count < _sweepHits.Length)
                {
                    break;
                }
                Array.Resize(ref _sweepHits, _sweepHits.Length * 2);
            }

            if (_overlaps.Length < count)
            {
                Array.Resize(ref _overlaps, count);
            }
            for (int hitIndex = 0; hitIndex < count; hitIndex++)
            {
                _overlaps[hitIndex] = _sweepHits[hitIndex].collider;
            }
            Array.Clear(_sweepHits, 0, count);
            return count;
        }

        /// <summary>
        /// 刃の一区間に重なるColliderを欠落なく取得します。
        /// </summary>
        private int FindContacts(int index)
        {
            Vector3 from = transform.TransformPoint(_points[index - 1]);
            Vector3 to = transform.TransformPoint(_points[index]);
            float radius = Mathf.Max(_shape.GetHalfWidth(index / (float)k_SegmentCount),
                _shape.GetHalfWidth((index - 1) / (float)k_SegmentCount));
            while (true)
            {
                int count = _physics.OverlapCapsule(from, to, radius, _overlaps, ~0, QueryTriggerInteraction.Collide);
                if (count < _overlaps.Length)
                {
                    return count;
                }

                Array.Resize(ref _overlaps, _overlaps.Length * 2);
            }
        }

        /// <summary>
        /// 味方を除外し、選択対象と先に接触した敵シールドへ既存の近接処理を適用します。
        /// </summary>
        private void ApplyContacts(int count)
        {
            UnitManager units = UnitManager.Instance;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int colliderIndex = 0; colliderIndex < count; colliderIndex++)
                {
                    Collider collider = _overlaps[colliderIndex];
                    if (collider == null || collider.transform.IsChildOf(transform))
                    {
                        continue;
                    }

                    ShieldPranaBase shield = collider.GetComponentInParent<ShieldPranaBase>();
                    if ((shield != null) != (pass == 0))
                    {
                        continue;
                    }

                    int playerId = shield != null ? shield.OwnerPlayerId :
                        collider.GetComponentInParent<IDamageable>()?.PlayerId ?? -1;
                    if (playerId < 0 || playerId == _context.PlayerId ||
                        (shield == null && playerId != _context.TargetPlayerId) ||
                        (units != null && units.GetTeamId(playerId) == units.GetTeamId(_context.PlayerId)))
                    {
                        continue;
                    }

                    _owner.HandleHit(collider);
                }
            }
        }

        /// <summary>
        /// 腕の姿勢を戻し、一人称用の描画を終了します。
        /// </summary>
        private void OnDisable()
        {
            _armPose?.Restore();
            if (_katana != null)
            {
                _katana.gameObject.SetActive(false);
            }
            _firstPersonArm?.Dispose();
            _firstPersonArm = null;
        }

        /// <summary>
        /// 斬撃用の一時メッシュを解放します。
        /// </summary>
        private void OnDestroy()
        {
            if (_mesh != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_mesh);
                }
                else
                {
                    DestroyImmediate(_mesh);
                }
            }
        }
    }
}
