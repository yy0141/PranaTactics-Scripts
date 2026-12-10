using System.Linq;
using UnityEditor;
using UnityEngine;

using PranaTactics.Editor.Characters;
using PranaTactics.Prana;
using PranaTactics.Pranam;
using PranaTactics.Unit;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 実際の斬撃Prefabを使い、距離による形状変更と左右の振りを確認します。
    /// </summary>
    public sealed class AttackerSlashPreviewWindow : EditorWindow
    {
        private static readonly (string Category, string Name, string Label)[] s_weapons =
        {
            ("Attacker", "Unbra", "ウンブラ"),
            ("Attacker", "Zephyr", "ゼファー"),
            ("Shooter", "Gerade", "ゲラーデ"),
            ("Shooter", "Erupt", "イラプト"),
            ("Shooter", "Captare", "カプターレ"),
            ("Shooter", "Arcus", "アルクス"),
            ("Gunner", "Orbis_Gerade", "オルビス (ゲラーデ)"),
            ("Gunner", "Spargo", "スパルゴ"),
            ("Gunner", "Series_Gerade", "セリエス (ゲラーデ)"),
            ("Gunner", "Series_Erupt", "セリエス (イラプト)"),
            ("Gunner", "Series_Captare", "セリエス (カプターレ)"),
            ("Gunner", "Series_Arcus", "セリエス (アルクス)"),
            ("Sniper", "Levis", "レヴィス"),
            ("Sniper", "Stilla", "スティラ"),
            ("Sniper", "Destinare", "デスティナーレ")
        };
        private static readonly string[] s_weaponLabels = s_weapons.Select(weapon =>
            weapon.Category == "Attacker" ? weapon.Label : $"{weapon.Label} ({weapon.Category})").ToArray();
        private PreviewRenderUtility _preview;
        private GameObject _instance;
        private AttackerSlashVfx _slash;
        private AttackerPranamData _data;
        private IRangedAttackPreview _ranged;
        private float _characterScale;
        private Material _bodyMaterial;
        private Transform _target;
        private Transform _attacker;
        private SkinnedMeshRenderer[] _attackerSkins;
        private SkinnedMeshRenderer _previewRightArm;
        private SkinnedMeshRenderer _previewLeftArm;
        private Vector3 _eye;
        private bool _isFirstPerson;
        private int _weaponIndex;
        private int _characterIndex;
        private string[] _characterNames;
        private float _distanceCells = 2.75f;
        private float _normalizedTime = 0.45f;
        private bool _isMain = true;
        private bool _isPlaying = true;
        private double _previousTime;
        private float _playbackSeconds;

        private float PreviewDuration => _ranged?.Duration ?? _data?.SwingDuration ?? 0.0f;

        /// <summary>
        /// シーンや既存Unitを変更しない専用プレビューを開きます。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Preview/Attacker Slash")]
        private static void Open()
        {
            GetWindow<AttackerSlashPreviewWindow>("Attacker Slash");
        }

        /// <summary>
        /// 読み込まれたマテリアルとPrefabから、短剣・鞭・刀の実メッシュを検証します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Validation/Attacker Slash")]
        public static void ValidateAssets()
        {
            Material material = Resources.Load<Material>("VFX/AttackerSlash");
            if (material == null || material.shader == null || !material.shader.isSupported)
            {
                throw new System.InvalidOperationException("斬撃シェーダーを読み込めません。");
            }

            foreach (string weapon in new[] { "Unbra", "Zephyr" })
            {
                AttackerPranamData data = AssetDatabase.LoadAssetAtPath<AttackerPranamData>(
                    $"Assets/Datas/TriggerAssets/Attacker/{weapon}.asset");
                GameObject instance = Instantiate(Resources.Load<GameObject>(data.PrefabResourcePath));
                instance.hideFlags = HideFlags.HideAndDontSave;
                try
                {
                    AttackerSlashVfx slash = instance.GetComponent<AttackerSlashVfx>();
                    foreach (float distance in new[] { 1.5f, data.Diameter })
                    {
                        slash.PreparePreview(new PranamContext
                        {
                            MeleeRange = data.Diameter,
                            MeleeStartDistance = distance,
                            MeleeCellSpacing = 1.0f,
                            MeleeLungeDistance = 0.5f,
                            MeleeDuration = data.SwingDuration,
                            IsMain = true
                        });
                        AttackerSlashMode expected = weapon == "Zephyr" ? AttackerSlashMode.Katana :
                            distance <= 1.5f ? AttackerSlashMode.Dagger : AttackerSlashMode.Whip;
                        if (slash.Mode != expected)
                        {
                            throw new System.InvalidOperationException("開始距離と斬撃形状が一致しません。");
                        }

                        for (int frame = 0; frame <= 30; frame++)
                        {
                            slash.RenderPreview(frame / 30.0f);
                            foreach (Vector3 vertex in instance.GetComponentInChildren<MeshFilter>().sharedMesh.vertices)
                            {
                                if (float.IsNaN(vertex.sqrMagnitude) || float.IsInfinity(vertex.sqrMagnitude) ||
                                    vertex.magnitude > data.Diameter + 0.001f)
                                {
                                    throw new System.InvalidOperationException("斬撃メッシュが有効な射程を超えています。");
                                }
                            }
                        }
                    }
                    if (weapon == "Zephyr")
                    {
                        ValidateZephyrWave(slash);
                    }
                    foreach (string characterName in SakuUnbraArmMeshBuilder.GetCharacterNames())
                    {
                        ValidateCharacterArms(slash, data, characterName);
                    }
                }
                finally
                {
                    DestroyImmediate(instance);
                }
            }
            Debug.Log("PASS: imported Attacker materials, dagger/whip/katana modes and actual mesh range.");
        }

        /// <summary>
        /// ゼファーが振り抜き後に黄色の斬撃波を一枚だけ前進させることを確認します。
        /// </summary>
        private static void ValidateZephyrWave(AttackerSlashVfx slash)
        {
            Mesh mesh = slash.GetComponentInChildren<MeshFilter>().sharedMesh;
            slash.RenderPreview(0.27f);
            if (mesh.colors.Any(color => color.a > 0.0f) || mesh.GetIndexCount(0) != 32 * 6)
            {
                throw new System.InvalidOperationException("ゼファーの斬撃波が一枚にまとまっていません。");
            }

            int center = 16 * 4;
            slash.RenderPreview(0.45f);
            float start = (mesh.vertices[center].z + mesh.vertices[center + 1].z) * 0.5f;
            Color tint = mesh.colors[center];
            slash.RenderPreview(0.65f);
            float end = (mesh.vertices[center].z + mesh.vertices[center + 1].z) * 0.5f;
            if (end <= start || tint.a <= 0.0f || tint.b >= tint.g || tint.g >= tint.r)
            {
                throw new System.InvalidOperationException("ゼファーの黄色い斬撃波が前進しません。");
            }
        }

        /// <summary>
        /// 短剣と鞭のそれぞれで、メインとサブが指定された手だけを動かすことを確認します。
        /// </summary>
        private static void ValidateCharacterArms(AttackerSlashVfx slash, AttackerPranamData data, string characterName)
        {
            GameObject prefab = Resources.Load<GameObject>("Model/" + characterName);
            MicroUnitBehavior micro = prefab.GetComponentInChildren<MicroUnitBehavior>(true);
            GameObject model = Instantiate(micro.Model);
            var cameraObject = new GameObject("Attack arm framing validation");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = micro.UnitCamera.fieldOfView;
            camera.nearClipPlane = micro.UnitCamera.nearClipPlane;
            camera.aspect = 16.0f / 9.0f;
            try
            {
                model.transform.localScale *= 0.25f;
                camera.transform.position = model.transform.TransformPoint(
                    micro.Model.transform.InverseTransformPoint(micro.UnitCamera.transform.position));
                Transform[] bones = model.GetComponentsInChildren<Transform>(true);
                Transform right = bones.Single(bone => bone.name == "RightHand");
                Transform left = bones.Single(bone => bone.name == "LeftHand");
                SkinnedMeshRenderer body = AttackerArmMeshes.FindBody(model);
                foreach (bool isMain in new[] { true, false })
                {
                    Mesh arm = AttackerArmMeshes.Load(characterName, isMain);
                    if (arm == null || body == null || arm.bindposes.Length != body.bones.Length)
                    {
                        throw new System.InvalidOperationException(characterName + " の一人称用メッシュがありません。");
                    }
                    foreach (float distance in new[] { 1.0f, 2.75f })
                    {
                        slash.PreparePreview(new PranamContext
                        {
                            IsMain = isMain,
                            MeleeRange = data.Diameter,
                            MeleeStartDistance = distance,
                            MeleeCellSpacing = 1.0f,
                            MeleeLungeDistance = 0.5f,
                            MeleeDuration = data.SwingDuration
                        });
                        slash.SetArmModel(model.transform, characterName);
                        if (distance == 1.0f && slash.Mode == AttackerSlashMode.Dagger)
                        {
                            ValidateStationarySkin(slash, model, isMain);
                        }
                        Transform hand = isMain ? right : left;
                        Transform otherHand = isMain ? left : right;
                        Vector3 before = hand.position;
                        Vector3 otherBefore = otherHand.position;
                        slash.RenderPreview(0.48f);
                        if (!slash.HasArmPose || Vector3.Distance(before, hand.position) < 0.015f ||
                            Vector3.Distance(otherBefore, otherHand.position) > 0.0001f)
                        {
                            throw new System.InvalidOperationException("ウンブラが指定された側の腕だけを動かせません。");
                        }
                        Vector3[] vertices = slash.GetComponentInChildren<MeshFilter>().sharedMesh.vertices;
                        Vector3 root = slash.transform.TransformPoint((vertices[0] + vertices[1]) * 0.5f);
                        if (slash.Mode == AttackerSlashMode.Katana)
                        {
                            Transform sword = slash.transform.Find("SakuZephyrKatana(Clone)");
                            if (sword == null || !sword.gameObject.activeSelf ||
                                Vector3.Distance(sword.position, hand.position) > 0.10f)
                            {
                                throw new System.InvalidOperationException("ゼファーの刀が使用する手に追従していません。");
                            }
                            Vector3 swingDirection = Vector3.Cross(Vector3.up, sword.forward).normalized * (isMain ? 1.0f : -1.0f);
                            if (Vector3.Dot(sword.right, swingDirection) < 0.8f)
                            {
                                throw new System.InvalidOperationException("ゼファーの刃先が振る方向を向いていません。");
                            }
                        }
                        else if (Vector3.Distance(root, hand.position) > 0.10f)
                        {
                            throw new System.InvalidOperationException("ウンブラの刃が手元から外れています。");
                        }
                        foreach (float sample in new[] { 0.15f, 0.48f, 0.72f })
                        {
                            slash.RenderPreview(sample, camera);
                            Vector3 viewport = camera.WorldToViewportPoint(hand.position);
                            if (viewport.x < 0.10f || viewport.x > 0.90f || viewport.y < 0.15f ||
                                viewport.y > 0.70f || viewport.z <= camera.nearClipPlane)
                            {
                                throw new System.InvalidOperationException("一人称の視野内にウンブラの手が収まりません。");
                            }
                        }
                        foreach (float sample in new[] { 0.025f, 0.975f })
                        {
                            slash.RenderPreview(sample, camera);
                            if (camera.WorldToViewportPoint(hand.position).y >= 0.0f)
                            {
                                throw new System.InvalidOperationException("攻撃の出入りで腕が画面下に収まりません。");
                            }
                        }
                        slash.SetArmModel(null);
                        if (Vector3.Distance(before, hand.position) > 0.0001f)
                        {
                            throw new System.InvalidOperationException("攻撃終了時に腕の姿勢が戻りません。");
                        }
                    }
                }
            }
            catch (System.Exception exception)
            {
                throw new System.InvalidOperationException(characterName + " の攻撃モーション検証に失敗しました。", exception);
            }
            finally
            {
                slash.SetArmModel(null);
                DestroyImmediate(cameraObject);
                DestroyImmediate(model);
            }
        }

        /// <summary>
        /// 腕のウェイトを持たない頂点と髪が、斬撃姿勢で変位しないことを確認します。
        /// </summary>
        private static void ValidateStationarySkin(AttackerSlashVfx slash, GameObject model, bool isMain)
        {
            string side = isMain ? "Right" : "Left";
            var baked = new Mesh();
            try
            {
                foreach (SkinnedMeshRenderer skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    bool[] movedBones = skin.bones.Select(bone => bone != null &&
                        (bone.name == side + "Arm" || bone.name == side + "ForeArm" || bone.name == side + "Hand")).ToArray();
                    BoneWeight[] weights = skin.sharedMesh.boneWeights;
                    slash.RenderPreview(0.0f);
                    skin.BakeMesh(baked);
                    Vector3[] resting = baked.vertices;
                    slash.RenderPreview(0.32f);
                    skin.BakeMesh(baked);
                    Vector3[] attacking = baked.vertices;
                    for (int i = 0; i < weights.Length; i++)
                    {
                        BoneWeight weight = weights[i];
                        bool movesWithArm = weight.weight0 > 0.0f && movedBones[weight.boneIndex0] ||
                            weight.weight1 > 0.0f && movedBones[weight.boneIndex1] ||
                            weight.weight2 > 0.0f && movedBones[weight.boneIndex2] ||
                            weight.weight3 > 0.0f && movedBones[weight.boneIndex3];
                        if (!movesWithArm && (resting[i] - attacking[i]).sqrMagnitude > 0.000001f)
                        {
                            throw new System.InvalidOperationException(skin.name + " の腕以外の頂点が変位しました。");
                        }
                    }
                }
            }
            finally
            {
                slash.RenderPreview(0.0f);
                DestroyImmediate(baked);
            }
        }

        /// <summary>
        /// Editorの更新を購読します。
        /// </summary>
        private void OnEnable()
        {
            minSize = new Vector2(520.0f, 430.0f);
            _characterNames = SakuUnbraArmMeshBuilder.GetCharacterNames();
            _characterIndex = Mathf.Clamp(_characterIndex, 0, _characterNames.Length - 1);
            _previousTime = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }

        /// <summary>
        /// プレビューの購読と一時リソースを解放します。
        /// </summary>
        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            Cleanup();
        }

        /// <summary>
        /// 兵装、開始距離、左右、再生時刻を編集します。
        /// </summary>
        private void OnGUI()
        {
            EditorGUI.BeginChangeCheck();
            int weapon = EditorGUILayout.Popup("兵装", _weaponIndex, s_weaponLabels);
            int character = EditorGUILayout.Popup("キャラクター", _characterIndex, _characterNames);
            if (EditorGUI.EndChangeCheck())
            {
                _weaponIndex = weapon;
                _characterIndex = character;
                Cleanup();
            }

            if (_preview == null)
            {
                BuildPreview();
            }
            if (_ranged == null && (_slash == null || _data == null))
            {
                EditorGUILayout.HelpBox("兵装Prefabまたは兵装データを読み込めません。", MessageType.Error);
                return;
            }

            EditorGUI.BeginChangeCheck();
            _distanceCells = EditorGUILayout.Slider("攻撃開始距離（マス）", _distanceCells, 0.6f,
                _ranged != null ? 5.0f : _data.Diameter);
            _isMain = EditorGUILayout.Toggle("Main（オフでSub）", _isMain);
            if (EditorGUI.EndChangeCheck())
            {
                ConfigureEffect();
            }
            if (_attacker != null)
            {
                EditorGUI.BeginChangeCheck();
                _isFirstPerson = EditorGUILayout.Toggle("一人称視点", _isFirstPerson);
                if (EditorGUI.EndChangeCheck())
                {
                    ConfigureCharacterView();
                }
            }

            _isPlaying = EditorGUILayout.Toggle("再生", _isPlaying);
            EditorGUI.BeginChangeCheck();
            _normalizedTime = EditorGUILayout.Slider("攻撃の進行", _normalizedTime, 0.0f, 1.0f);
            if (EditorGUI.EndChangeCheck())
            {
                _isPlaying = false;
            }

            string hand = _isMain ? "右手" : "左手";
            float seconds = _normalizedTime * PreviewDuration;
            if (_ranged != null)
            {
                EditorGUILayout.LabelField($"{_ranged.GetStage(seconds)} / {seconds:0.00} 秒");
                string attack = _ranged is ShooterAttackPreview
                    ? "手の下で生成した弾を分割して発射します。"
                    : "胸の斜め前で構え、手のひらから発射します。";
                EditorGUILayout.HelpBox($"{_characterNames[_characterIndex]} / {hand}。{attack}", MessageType.Info);
            }
            else
            {
                EditorGUILayout.LabelField($"{_slash.Mode} / 射程 {_data.Diameter:0.0} マス / 踏み込み 0.5 マス");
                EditorGUILayout.HelpBox(_attacker != null
                    ? _slash.Mode == AttackerSlashMode.Katana
                        ? $"{_characterNames[_characterIndex]} / {hand}。刀で切りつけ、斬撃波を放ちます。"
                        : $"{_characterNames[_characterIndex]} / {hand}。1.5マス以内は短剣、それより遠い場合は鞭です。"
                    : "灰色の立方体は幅1マスのUnitです。命中・ダメージは発生しません。", MessageType.Info);
            }
            Rect rect = GUILayoutUtility.GetRect(100.0f, 2000.0f, 180.0f, 2000.0f,
                GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                bool firstPerson = _attacker != null && _isFirstPerson;
                bool showArm = firstPerson && (_ranged?.ShowsArm(seconds) ?? AttackerSlashVfx.IsAttackFrame(_normalizedTime));
                if (_attacker != null)
                {
                    _previewRightArm.enabled = showArm && _isMain && _previewRightArm.sharedMesh != null;
                    _previewLeftArm.enabled = showArm && !_isMain && _previewLeftArm.sharedMesh != null;
                }
                _preview.BeginPreview(rect, GUIStyle.none);
                Camera armCamera = showArm ? _preview.camera : null;
                if (_ranged != null)
                {
                    _ranged.Render(seconds, _target.position, firstPerson ? _preview.camera : null);
                }
                else
                {
                    _slash.RenderPreview(_normalizedTime, armCamera);
                }
                _preview.Render(true);
                Texture texture = _preview.EndPreview();
                GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, false);
            }
        }

        /// <summary>
        /// 兵装Prefabと、比較用の幅1マスのUnitをプレビューシーンへ配置します。
        /// </summary>
        private void BuildPreview()
        {
            var (category, weapon, _) = s_weapons[_weaponIndex];
            PranamData data = AssetDatabase.LoadAssetAtPath<PranamData>($"Assets/Datas/TriggerAssets/{category}/{weapon}.asset");
            if (data == null)
            {
                return;
            }

            _data = data as AttackerPranamData;
            GameObject prefab = Resources.Load<GameObject>(data.PrefabResourcePath);
            if (prefab == null)
            {
                return;
            }

            _preview = new PreviewRenderUtility();
            _preview.lights[0].intensity = 1.8f;
            _preview.lights[0].transform.rotation = Quaternion.Euler(35.0f, 210.0f, 0.0f);
            _preview.lights[1].intensity = 1.2f;
            _preview.lights[1].transform.rotation = Quaternion.Euler(340.0f, 45.0f, 0.0f);
            _preview.ambientColor = new Color(0.5f, 0.5f, 0.5f);
            _preview.camera.clearFlags = CameraClearFlags.SolidColor;
            _preview.camera.backgroundColor = new Color(0.018f, 0.025f, 0.045f);
            _preview.camera.orthographic = true;
            _preview.camera.orthographicSize = 3.8f;
            _preview.camera.nearClipPlane = 0.01f;
            _preview.camera.farClipPlane = 50.0f;
            _preview.camera.transform.position = new Vector3(6.0f, 5.5f, -5.0f);
            _preview.camera.transform.LookAt(new Vector3(0.0f, 0.0f, 2.0f));
            if (_data != null)
            {
                _instance = Instantiate(prefab);
                _instance.hideFlags = HideFlags.HideAndDontSave;
                _preview.AddSingleGO(_instance);
                _slash = _instance.GetComponent<AttackerSlashVfx>();
            }
            Shader bodyShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (bodyShader != null)
            {
                _bodyMaterial = new Material(bodyShader) { hideFlags = HideFlags.HideAndDontSave };
                _bodyMaterial.SetColor("_BaseColor", new Color(0.25f, 0.30f, 0.38f));
            }
            _attacker = CreateCharacterPreview(_characterNames[_characterIndex]);
            if (_data == null && _attacker != null)
            {
                _ranged = data is ShooterPranamData
                    ? new ShooterAttackPreview(_preview, prefab, _attacker, _characterScale)
                    : new PalmShotAttackPreview(_preview, data, prefab, _attacker, _characterScale);
            }
            if (_attacker == null)
            {
                CreateUnitMarker(new Vector3(0.0f, -0.1f, 0.5f));
            }
            _target = CreateUnitMarker(new Vector3(0.0f, -0.1f, _distanceCells));
            ConfigureEffect();
        }

        /// <summary>
        /// 選択したミクロ用モデルと既存材質を攻撃プレビューに読み込みます。
        /// </summary>
        private Transform CreateCharacterPreview(string characterName)
        {
            GameObject prefab = Resources.Load<GameObject>("Model/" + characterName);
            MicroUnitBehavior micro = prefab != null ? prefab.GetComponentInChildren<MicroUnitBehavior>(true) : null;
            if (micro == null || micro.Model == null)
            {
                return null;
            }
            GameObject model = Instantiate(micro.Model);
            model.hideFlags = HideFlags.HideAndDontSave;
            Animator animator = model.GetComponentInChildren<Animator>();
            AnimationClip idle = animator?.runtimeAnimatorController?.animationClips.FirstOrDefault(clip => clip.name == "Idle");
            if (idle != null)
            {
                idle.SampleAnimation(animator.gameObject, 0.0f);
                animator.enabled = false;
            }
            SkinnedMeshRenderer[] renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            if (renderers.Length == 0)
            {
                DestroyImmediate(model);
                return null;
            }
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers)
            {
                renderer.enabled = true;
                bounds.Encapsulate(renderer.bounds);
            }
            _characterScale = 1.0f / Mathf.Max(0.01f, bounds.size.y);
            model.transform.localScale *= _characterScale;
            Vector3 center = renderers[0].bounds.center;
            model.transform.position += new Vector3(0.0f, 0.0f, 0.5f) - center;
            _eye = model.transform.TransformPoint(micro.Model.transform.InverseTransformPoint(micro.UnitCamera.transform.position));
            _attackerSkins = renderers;
            SkinnedMeshRenderer body = AttackerArmMeshes.FindBody(model);
            _previewRightArm = CreatePreviewArm(body, characterName, true);
            _previewLeftArm = CreatePreviewArm(body, characterName, false);
            _preview.AddSingleGO(model);
            return model.transform;
        }

        /// <summary>
        /// 左右のメッシュを個別に保持し、描画中のスキンバッファを使い回さないようにします。
        /// </summary>
        private static SkinnedMeshRenderer CreatePreviewArm(SkinnedMeshRenderer body, string characterName, bool isMain)
        {
            var arm = new GameObject(isMain ? "Preview First Person Right Arm" : "Preview First Person Left Arm");
            arm.transform.SetParent(body.transform, false);
            SkinnedMeshRenderer skin = arm.AddComponent<SkinnedMeshRenderer>();
            skin.enabled = false;
            skin.sharedMesh = AttackerArmMeshes.Load(characterName, isMain);
            skin.bones = body.bones;
            skin.rootBone = body.rootBone;
            skin.sharedMaterials = body.sharedMaterials;
            skin.updateWhenOffscreen = true;
            return skin;
        }

        /// <summary>
        /// 実際のカメラ位置を使い、本人に表示される腕と刃を確認します。
        /// </summary>
        private void ConfigureCharacterView()
        {
            foreach (SkinnedMeshRenderer skin in _attackerSkins)
            {
                skin.enabled = !_isFirstPerson;
            }
            Camera camera = _preview.camera;
            camera.orthographic = !_isFirstPerson;
            camera.orthographicSize = 2.25f;
            camera.fieldOfView = 65.0f;
            camera.transform.position = _isFirstPerson ? _eye : new Vector3(5.0f, 2.6f, 4.8f);
            camera.transform.LookAt(_isFirstPerson ? _eye + Vector3.forward : new Vector3(0.0f, 0.0f, 1.4f));
        }

        /// <summary>
        /// 1マスを1ワールド単位として、ゲームと同じ発動情報をVFXへ渡します。
        /// </summary>
        private void ConfigureEffect()
        {
            if (_ranged != null)
            {
                _distanceCells = Mathf.Clamp(_distanceCells, 0.6f, 5.0f);
                _target.position = new Vector3(0.0f, -0.1f, _distanceCells);
                _ranged.SetHand(_isMain);
                ConfigureCharacterView();
                return;
            }
            if (_slash == null)
            {
                return;
            }

            _distanceCells = Mathf.Clamp(_distanceCells, 0.6f, _data.Diameter);
            _slash.PreparePreview(new PranamContext
            {
                MeleeRange = _data.Diameter,
                MeleeCellSpacing = 1.0f,
                MeleeStartDistance = _distanceCells,
                MeleeLungeDistance = 0.5f,
                MeleeDuration = _data.SwingDuration,
                IsMain = _isMain
            });
            _target.position = new Vector3(0.0f, -0.1f, _distanceCells);
            if (_attacker != null)
            {
                _slash.SetArmModel(_attacker, _characterNames[_characterIndex]);
                ConfigureCharacterView();
            }
        }

        /// <summary>
        /// 当たり判定を持たない幅1マスの比較用Unitを生成します。
        /// </summary>
        private Transform CreateUnitMarker(Vector3 position)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.hideFlags = HideFlags.HideAndDontSave;
            marker.transform.position = position;
            DestroyImmediate(marker.GetComponent<Collider>());
            if (_bodyMaterial != null)
            {
                marker.GetComponent<MeshRenderer>().sharedMaterial = _bodyMaterial;
            }
            _preview.AddSingleGO(marker);
            return marker.transform;
        }

        /// <summary>
        /// 短い消失時間を挟んで実際の斬撃時間で繰り返し再生します。
        /// </summary>
        private void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            float duration = PreviewDuration;
            if (_isPlaying && duration > 0.0f)
            {
                _playbackSeconds = (_playbackSeconds + (float)(now - _previousTime)) % (duration + 0.3f);
                _normalizedTime = Mathf.Clamp01(_playbackSeconds / duration);
                Repaint();
            }
            _previousTime = now;
        }

        /// <summary>
        /// ウィンドウが所有するプレビューシーンと一時マテリアルを破棄します。
        /// </summary>
        private void Cleanup()
        {
            _preview?.Cleanup();
            _preview = null;
            _instance = null;
            _slash = null;
            _ranged = null;
            _data = null;
            _attacker = null;
            _attackerSkins = null;
            _previewRightArm = null;
            _previewLeftArm = null;
            if (_bodyMaterial != null)
            {
                DestroyImmediate(_bodyMaterial);
                _bodyMaterial = null;
            }
        }
    }
}
