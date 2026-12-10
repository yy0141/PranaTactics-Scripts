using System;
using System.Linq;
using UnityEngine;

namespace PranaTactics.Editor.Characters
{
    /// <summary>
    /// 移動クリップと頭部の独立した回転を、Prefab保存前に検証します。
    /// </summary>
    internal static class UnitAnimationBatchValidation
    {
        /// <summary>
        /// 頭部の全頂点が頭ボーンに追従し、左右回転で胴体が動かないことを確認します。
        /// </summary>
        internal static void CheckHead(SkinnedMeshRenderer[] renderers)
        {
            SkinnedMeshRenderer head = renderers.Single(renderer => renderer.name == "UnitHead");
            SkinnedMeshRenderer body = renderers.Single(renderer => renderer.name == "UnitBody");
            foreach (BoneWeight weight in head.sharedMesh.boneWeights)
            {
                if (weight.weight0 < 0.9999f || weight.weight1 > 0.0001f ||
                    head.bones[weight.boneIndex0].name != "Head")
                {
                    throw new InvalidOperationException("頭部に胴体ウェイトが残っています。");
                }
            }

            Transform joint = head.bones.Single(bone => bone.name == "Head");
            Quaternion original = joint.rotation;
            var mesh = new Mesh();
            try
            {
                head.BakeMesh(mesh);
                Vector3[] originalHead = mesh.vertices;
                body.BakeMesh(mesh);
                Vector3[] originalBody = mesh.vertices;
                foreach (float angle in new[] { -80.0f, 80.0f })
                {
                    joint.rotation = Quaternion.AngleAxis(angle, Vector3.up) * original;
                    head.BakeMesh(mesh);
                    Vector3[] rotated = mesh.vertices;
                    float displacement = 0.0f;
                    for (int i = 1; i < rotated.Length; i += Mathf.Max(1, rotated.Length / 512))
                    {
                        displacement = Mathf.Max(displacement, Vector3.Distance(rotated[i], originalHead[i]));
                        float before = Vector3.Distance(originalHead[0], originalHead[i]);
                        float after = Vector3.Distance(rotated[0], rotated[i]);
                        if (Mathf.Abs(after - before) > 0.0005f)
                        {
                            throw new InvalidOperationException("左右回転で頭部の形状が伸びています。");
                        }
                    }
                    if (displacement < 0.01f)
                    {
                        throw new InvalidOperationException("頭部メッシュが回転に追従していません。");
                    }
                    body.BakeMesh(mesh);
                    Vector3[] rotatedBody = mesh.vertices;
                    for (int i = 0; i < rotatedBody.Length; i++)
                    {
                        if ((rotatedBody[i] - originalBody[i]).sqrMagnitude > 0.00000001f)
                        {
                            throw new InvalidOperationException("頭部の回転が胴体へ伝わっています。");
                        }
                    }
                }
            }
            finally
            {
                joint.rotation = original;
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        /// <summary>
        /// 各クリップの再生時に、メッシュが有効な範囲に変形することを確認します。
        /// </summary>
        internal static void CheckClips(Animator animator, SkinnedMeshRenderer[] renderers)
        {
            var mesh = new Mesh();
            try
            {
                AnimationClip[] clips = animator.runtimeAnimatorController.animationClips;
                foreach (string name in new[] { "Idle", "Walk", "Run" })
                {
                    if (!clips.Any(clip => clip.name == name))
                    {
                        throw new InvalidOperationException("アニメーションがありません。 " + name);
                    }
                }
                if (!clips.Any(clip => clip.name == "Airborne" || clip.name == "JumpForward"))
                {
                    throw new InvalidOperationException("空中アニメーションがありません。");
                }
                foreach (AnimationClip clip in clips.Distinct())
                {
                    for (int i = 0; i < 4; i++)
                    {
                        clip.SampleAnimation(animator.gameObject, clip.length * i / 4.0f);
                        foreach (SkinnedMeshRenderer renderer in renderers)
                        {
                            renderer.BakeMesh(mesh);
                            float size = mesh.bounds.size.magnitude;
                            if (mesh.vertexCount == 0 || !float.IsFinite(size) || size <= 0.0f || size > 100.0f)
                            {
                                throw new InvalidOperationException("アニメーションの変形が不正です。 " + clip.name);
                            }
                        }
                    }
                }
                clips.Single(clip => clip.name == "Idle").SampleAnimation(animator.gameObject, 0.0f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
