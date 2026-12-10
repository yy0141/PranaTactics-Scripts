using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

using PranaTactics.Prana;
using PranaTactics.Unit;

namespace PranaTactics.Editor.Characters
{
    /// <summary>
    /// キャラクターのスキンから、一人称で使用する腕だけを抽出します。
    /// </summary>
    internal static class SakuUnbraArmMeshBuilder
    {
        private const string k_AssetRoot = "Assets/Resources/Model/Presentation";

        /// <summary>
        /// モデル選択と一人称メッシュ生成の対象となるキャラクター名を取得します。
        /// </summary>
        internal static string[] GetCharacterNames()
        {
            return Directory.EnumerateFiles("Assets/Resources/Model", "*.prefab")
                .Select(Path.GetFileNameWithoutExtension)
                .Where(name => name != "Bot")
                .OrderBy(name => name != "影山 朔")
                .ThenBy(name => name, StringComparer.Ordinal)
                .ToArray();
        }

        /// <summary>
        /// FBXのスキンを元に、左右それぞれの一人称メッシュを生成します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Characters/Build Saku Unbra Arms")]
        private static void Build()
        {
            GameObject prefab = Resources.Load<GameObject>("Model/影山 朔");
            MicroUnitBehavior micro = prefab.GetComponentInChildren<MicroUnitBehavior>(true);
            SkinnedMeshRenderer skin = AttackerArmMeshes.FindBody(micro.Model);
            if (!AssetDatabase.IsValidFolder(k_AssetRoot))
            {
                AssetDatabase.CreateFolder("Assets/Resources/Model", "Presentation");
            }
            SaveSakuArm(Extract(skin, "Right"), "Right");
            SaveSakuArm(Extract(skin, "Left"), "Left");
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// ボット以外の全キャラクターの左右の腕を生成します。
        /// </summary>
        [MenuItem("Tools/Prana Tactics/Characters/Build First Person Attack Arms")]
        internal static void BuildAll()
        {
            const string folder = k_AssetRoot + "/AttackArms";
            if (!AssetDatabase.IsValidFolder(folder))
            {
                AssetDatabase.CreateFolder(k_AssetRoot, "AttackArms");
            }
            foreach (string name in GetCharacterNames())
            {
                if (name == "影山 朔")
                {
                    continue;
                }
                GameObject prefab = Resources.Load<GameObject>("Model/" + name);
                MicroUnitBehavior micro = prefab.GetComponentInChildren<MicroUnitBehavior>(true);
                SkinnedMeshRenderer skin = AttackerArmMeshes.FindBody(micro.Model);
                if (skin == null)
                {
                    throw new InvalidOperationException(name + " の全身スキンを取得できません。");
                }
                SaveArmPair(folder + "/" + name + ".asset", skin);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// 左右のメッシュを一つのアセットへ保存し、再生成時も既存の参照を維持します。
        /// </summary>
        private static void SaveArmPair(string path, SkinnedMeshRenderer skin)
        {
            AttackerArmMeshes asset = AssetDatabase.LoadAssetAtPath<AttackerArmMeshes>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<AttackerArmMeshes>();
                AssetDatabase.CreateAsset(asset, path);
            }
            var serialized = new SerializedObject(asset);
            SaveArm(serialized.FindProperty("_rightArm"), Extract(skin, "Right"), asset);
            SaveArm(serialized.FindProperty("_leftArm"), Extract(skin, "Left"), asset);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// 既存の腕がある場合は同じメッシュに書き戻します。
        /// </summary>
        private static void SaveArm(SerializedProperty property, Mesh mesh, AttackerArmMeshes asset)
        {
            if (property.objectReferenceValue is Mesh previous)
            {
                EditorUtility.CopySerialized(mesh, previous);
                EditorUtility.SetDirty(previous);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            else
            {
                AssetDatabase.AddObjectToAsset(mesh, asset);
                property.objectReferenceValue = mesh;
            }
        }

        /// <summary>
        /// 腕に属する三角形だけを取得し、頂点とスキンウェイトを小さなメッシュへ詰め直します。
        /// </summary>
        private static Mesh Extract(SkinnedMeshRenderer skin, string side)
        {
            Mesh source = skin.sharedMesh;
            BoneWeight[] weights = source.boneWeights;
            bool[] armBones = skin.bones.Select(bone => bone != null &&
                (bone.name == side + "Arm" || bone.name == side + "ForeArm" || bone.name == side + "Hand")).ToArray();
            bool[] selected = weights.Select(weight => ArmWeight(weight, armBones) >= 0.68f).ToArray();
            Vector3[] sourcePositions = source.vertices;
            Vector3[] sourceNormals = source.normals;
            Vector4[] sourceTangents = source.tangents;
            Vector2[] sourceUv = source.uv;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uv = new List<Vector2>();
            var boneWeights = new List<BoneWeight>();
            var armInfluences = new BoneWeight1[4];
            var remap = new Dictionary<int, int>();
            var submeshes = new List<int>[source.subMeshCount];
            for (int submesh = 0; submesh < source.subMeshCount; submesh++)
            {
                int[] triangles = source.GetTriangles(submesh);
                var indices = new List<int>();
                for (int index = 0; index < triangles.Length; index += 3)
                {
                    if (!selected[triangles[index]] || !selected[triangles[index + 1]] || !selected[triangles[index + 2]])
                    {
                        continue;
                    }
                    for (int corner = 0; corner < 3; corner++)
                    {
                        int original = triangles[index + corner];
                        if (!remap.TryGetValue(original, out int mapped))
                        {
                            mapped = vertices.Count;
                            remap.Add(original, mapped);
                            vertices.Add(sourcePositions[original]);
                            normals.Add(sourceNormals[original]);
                            tangents.Add(sourceTangents[original]);
                            uv.Add(sourceUv[original]);
                            boneWeights.Add(IsolateArmWeights(weights[original], armBones, armInfluences));
                        }
                        indices.Add(mapped);
                    }
                }
                submeshes[submesh] = indices;
            }
            if (vertices.Count == 0)
            {
                throw new InvalidOperationException(side + " の腕メッシュが空です。");
            }
            string name = side + " Attack Arm";
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32, subMeshCount = submeshes.Length };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uv);
            mesh.bindposes = source.bindposes;
            mesh.boneWeights = boneWeights.ToArray();
            for (int index = 0; index < submeshes.Length; index++)
            {
                mesh.SetTriangles(submeshes[index], index);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 影山朔の既存リソース名を維持して腕を保存します。
        /// </summary>
        private static void SaveSakuArm(Mesh mesh, string side)
        {
            mesh.name = "SakuUnbra" + side;
            string path = k_AssetRoot + "/" + mesh.name + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
            }
            else
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>
        /// 一人称用の腕をカメラへ移した際、袖の縁が胴体側に残らないようにします。
        /// </summary>
        private static BoneWeight IsolateArmWeights(BoneWeight source, bool[] armBones, BoneWeight1[] influences)
        {
            Array.Clear(influences, 0, influences.Length);
            int count = 0;
            float total = ArmWeight(source, armBones);
            AddInfluence(source.boneIndex0, source.weight0);
            AddInfluence(source.boneIndex1, source.weight1);
            AddInfluence(source.boneIndex2, source.weight2);
            AddInfluence(source.boneIndex3, source.weight3);
            return new BoneWeight
            {
                boneIndex0 = influences[0].boneIndex, weight0 = influences[0].weight,
                boneIndex1 = influences[1].boneIndex, weight1 = influences[1].weight,
                boneIndex2 = influences[2].boneIndex, weight2 = influences[2].weight,
                boneIndex3 = influences[3].boneIndex, weight3 = influences[3].weight
            };

            void AddInfluence(int index, float weight)
            {
                if (weight > 0.0f && armBones[index])
                {
                    influences[count++] = new BoneWeight1 { boneIndex = index, weight = weight / total };
                }
            }
        }

        /// <summary>
        /// 頂点に対する対象腕の影響を合計します。
        /// </summary>
        private static float ArmWeight(BoneWeight weight, bool[] armBones)
        {
            return (armBones[weight.boneIndex0] ? weight.weight0 : 0.0f) +
                (armBones[weight.boneIndex1] ? weight.weight1 : 0.0f) +
                (armBones[weight.boneIndex2] ? weight.weight2 : 0.0f) +
                (armBones[weight.boneIndex3] ? weight.weight3 : 0.0f);
        }
    }
}
