using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace PranaTactics.Editor.Characters
{
    /// <summary>
    /// 影山朔の既存モーションから方向別の地上動作と空中姿勢を作成します。
    /// </summary>
    [InitializeOnLoad]
    internal static class SakuDirectionalAnimation
    {
        private const string k_Root = "Assets/Art/Models/Characters/影山 朔/AnimatedBatch";
        private const string k_Request = "Artifacts/MovementAnimationPreview/saku-directional.request";
        private static readonly string[] s_labels = { "Forward", "Right", "Backward", "Left" };
        private static readonly Vector2[] s_directions = { Vector2.up, Vector2.right, Vector2.down, Vector2.left };

        /// <summary>
        /// Editorからの生成要求を処理します。
        /// </summary>
        static SakuDirectionalAnimation()
        {
            EditorApplication.update += CheckRequest;
            AssemblyReloadEvents.beforeAssemblyReload += Unsubscribe;
        }

        /// <summary>
        /// ドメインの再読み込み前に監視を解除します。
        /// </summary>
        private static void Unsubscribe()
        {
            EditorApplication.update -= CheckRequest;
            AssemblyReloadEvents.beforeAssemblyReload -= Unsubscribe;
        }

        /// <summary>
        /// 編集中に生成要求を一度だけ取り込みます。
        /// </summary>
        private static void CheckRequest()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || !File.Exists(k_Request))
            {
                return;
            }
            File.Move(k_Request, k_Request + "." + DateTime.UtcNow.Ticks);
            try
            {
                Build();
                File.WriteAllText(k_Request + ".result", "PASS: six ground clips, eight directional jump/fall clips, controller updated.");
            }
            catch (Exception exception)
            {
                File.WriteAllText(k_Request + ".result", exception.ToString());
                Debug.LogException(exception);
            }
        }

        /// <summary>
        /// 既存の空中遷移を利用し、方向別のBlend Treeを設定します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Characters/Build Saku Directional Animation")]
        private static void Build()
        {
            string modelPath = k_Root + "/Unit.fbx";
            Dictionary<string, AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(modelPath)
                .OfType<AnimationClip>().ToDictionary(clip => clip.name);
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(k_Root + "/UnitLocomotion.controller");
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState ground = machine.states.Single(state => state.state.name == "Locomotion").state;
            AnimatorState air = machine.states.Single(state => state.state.name == "Airborne").state;
            var model = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath));
            model.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                foreach (string parameter in new[] { "MoveX", "MoveZ", "Falling" })
                {
                    if (!controller.parameters.Any(existing => existing.name == parameter))
                    {
                        controller.AddParameter(parameter, AnimatorControllerParameterType.Float);
                    }
                }

                BlendTree groundTree = GetTree(controller, "GroundMovement", BlendTreeType.FreeformDirectional2D);
                groundTree.AddChild(clips["Idle"], Vector2.zero);
                for (int direction = 0; direction < s_labels.Length; direction++)
                {
                    foreach (string gait in new[] { "Walk", "Run" })
                    {
                        AnimationClip clip = direction == 0 ? clips[gait] :
                            MakeClip(model, clips[gait], gait + s_labels[direction], direction, false, false);
                        groundTree.AddChild(clip, s_directions[direction] * (gait == "Walk" ? 0.45f : 1.0f));
                    }
                }

                BlendTree verticalTree = GetTree(controller, "VerticalMovement", BlendTreeType.Simple1D);
                verticalTree.blendParameter = "Falling";
                for (int phase = 0; phase < 2; phase++)
                {
                    string label = phase == 0 ? "Jump" : "Fall";
                    BlendTree directionTree = GetTree(controller, label + "Direction", BlendTreeType.SimpleDirectional2D);
                    for (int direction = 0; direction < s_labels.Length; direction++)
                    {
                        AnimationClip clip = MakeClip(model, clips["Airborne"], label + s_labels[direction], direction, true, phase == 1);
                        directionTree.AddChild(clip, s_directions[direction]);
                    }
                    verticalTree.AddChild(directionTree, phase);
                }
                ground.motion = groundTree;
                air.motion = verticalTree;
                EditorUtility.SetDirty(ground);
                EditorUtility.SetDirty(air);
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssets();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(model);
            }
        }

        /// <summary>
        /// 名前でBlend Treeを再利用し、再生成時にも参照を維持します。
        /// </summary>
        private static BlendTree GetTree(AnimatorController controller, string name, BlendTreeType type)
        {
            string path = AssetDatabase.GetAssetPath(controller);
            BlendTree tree = AssetDatabase.LoadAllAssetsAtPath(path).OfType<BlendTree>().FirstOrDefault(candidate => candidate.name == name);
            if (tree == null)
            {
                tree = new BlendTree { name = name };
                AssetDatabase.AddObjectToAsset(tree, controller);
            }
            tree.children = Array.Empty<ChildMotion>();
            tree.blendType = type;
            tree.blendParameter = "MoveX";
            tree.blendParameterY = "MoveZ";
            tree.useAutomaticThresholds = false;
            EditorUtility.SetDirty(tree);
            return tree;
        }

        /// <summary>
        /// 歩幅の向きと空中での脚の曲げを調整し、既存の骨格に対応するクリップを保存します。
        /// </summary>
        private static AnimationClip MakeClip(GameObject model, AnimationClip source, string name, int direction, bool airborne, bool falling)
        {
            var clip = UnityEngine.Object.Instantiate(source);
            clip.name = name;
            bool reverse = direction == 2 && !airborne;
            if (reverse)
            {
                foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(source))
                {
                    AnimationCurve curve = AnimationUtility.GetEditorCurve(source, binding);
                    Keyframe[] keys = curve.keys;
                    for (int i = 0; i < keys.Length; i++)
                    {
                        Keyframe old = keys[i];
                        keys[i] = new Keyframe(source.length - old.time, old.value, -old.outTangent, -old.inTangent);
                    }
                    AnimationUtility.SetEditorCurve(clip, binding, new AnimationCurve(keys));
                }
            }

            source.SampleAnimation(model, 0.0f);
            Transform[] bones = model.GetComponentsInChildren<Transform>(true)
                .Where(bone => bone.name.EndsWith("UpLeg") || bone.name.EndsWith("Leg")).ToArray();
            Quaternion[] starts = bones.Select(bone => bone.localRotation).ToArray();
            Vector3[] upAxes = bones.Select(bone => bone.parent.InverseTransformDirection(Vector3.up)).ToArray();
            Vector3[] rightAxes = bones.Select(bone => bone.parent.InverseTransformDirection(Vector3.right)).ToArray();
            float length = source.length;
            int frames = Mathf.Max(2, Mathf.CeilToInt(length * 30.0f));
            var rotations = new Quaternion[bones.Length, frames + 1];
            for (int frame = 0; frame <= frames; frame++)
            {
                float time = length * frame / frames;
                source.SampleAnimation(model, reverse ? length - time : time);
                for (int i = 0; i < bones.Length; i++)
                {
                    Transform bone = bones[i];
                    Quaternion pose = bone.localRotation;
                    bool thigh = bone.name.EndsWith("UpLeg");
                    if (thigh && (direction == 1 || direction == 3))
                    {
                        Quaternion axis = Quaternion.AngleAxis(direction == 1 ? 78.0f : -78.0f, upAxes[i]);
                        Quaternion motion = pose * Quaternion.Inverse(starts[i]);
                        pose = axis * motion * Quaternion.Inverse(axis) * starts[i];
                        float spread = bone.name.StartsWith("Left") ? -8.0f : 8.0f;
                        Vector3 forward = bone.parent.InverseTransformDirection(Vector3.forward);
                        pose = Quaternion.AngleAxis(spread, forward) * pose;
                    }
                    if (airborne)
                    {
                        float bend = thigh ? (falling ? 8.0f : -15.0f) : (falling ? -14.0f : 22.0f);
                        if (thigh && direction == 2)
                        {
                            bend -= 17.0f;
                        }
                        Vector3 axis = rightAxes[i];
                        if (thigh && (direction == 1 || direction == 3))
                        {
                            axis = Quaternion.AngleAxis(direction == 1 ? 90.0f : -90.0f, upAxes[i]) * axis;
                            bend += falling ? -10.0f : -22.0f;
                        }
                        pose = Quaternion.AngleAxis(bend, axis) * pose;
                    }
                    rotations[i, frame] = pose;
                }
            }
            for (int i = 0; i < bones.Length; i++)
            {
                string path = AnimationUtility.CalculateTransformPath(bones[i], model.transform);
                for (int component = 0; component < 4; component++)
                {
                    var curve = new AnimationCurve();
                    for (int frame = 0; frame <= frames; frame++)
                    {
                        curve.AddKey(length * frame / frames, rotations[i, frame][component]);
                    }
                    clip.SetCurve(path, typeof(Transform), "m_LocalRotation." + "xyzw"[component], curve);
                }
            }
            clip.EnsureQuaternionContinuity();
            string assetPath = k_Root + "/" + name + ".anim";
            AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(clip, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(clip);
                return existing;
            }
            AssetDatabase.CreateAsset(clip, assetPath);
            return clip;
        }
    }
}
