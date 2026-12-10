using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

using PranaTactics.Board;
using PranaTactics.Capture;
using PranaTactics.Pranam;
using PranaTactics.Prana;
using PranaTactics.Unit;

namespace PranaTactics.Editor.Validation
{
    /// <summary>
    /// 兵装確認シーンの実際のUnitと物理問い合わせで、半身の露出と斬撃の高低差を検証します。
    /// </summary>
    public static class AttackerElevationValidation
    {
        /// <summary>
        /// 上下の段差、半身の境界、ハイライト、実Prefabの接触を検証して元の状態へ戻します。
        /// </summary>
        [MenuItem("Prana Tactics/Validation/Attacker Elevation")]
        public static void Validate()
        {
            Check(EditorApplication.isPlaying && UnityEngine.Object.FindAnyObjectByType<PranamCaptureScene>() != null,
                "兵装確認シーンをAttacker装備でPlayしてから実行してください。");
            UnitManager units = UnitManager.Instance;
            Check(units != null && units.TryGetUnit(0, out _) && units.TryGetUnit(1, out _), "生存している攻撃者とボットが必要です。");
            units.TryGetUnit(0, out UnitBehavior attackerUnit);
            units.TryGetUnit(1, out UnitBehavior targetUnit);
            MicroUnitBehavior attacker = attackerUnit.GetMicroUnitBehavior();
            MicroUnitBehavior target = targetUnit.GetMicroUnitBehavior();
            VisionSensor sensor = attacker.GetComponentInChildren<VisionSensor>(true);
            AttackerBase weapon = attackerUnit.GetComponentInChildren<AttackerBase>(true);
            Check(sensor != null && weapon != null, "攻撃者のVisionSensorとAttacker兵装が必要です。");
            Camera camera = sensor.GetComponent<Camera>();
            Vector3 originalAttackerPosition = attacker.transform.position;
            Vector3 originalTargetPosition = target.transform.position;
            Quaternion originalCameraRotation = camera.transform.rotation;
            int originalMask = camera.cullingMask;
            Renderer[] renderers = target.GetModel().GetComponentsInChildren<Renderer>();
            var renderingState = new List<(Renderer Renderer, bool Enabled, bool Hidden)>();
            GameObject wall = null;
            try
            {
                foreach (Renderer renderer in renderers)
                {
                    renderingState.Add((renderer, renderer.enabled, renderer.forceRenderingOff));
                    renderer.enabled = true;
                    renderer.forceRenderingOff = false;
                    camera.cullingMask |= 1 << renderer.gameObject.layer;
                }

                float cell = BoardManager.Instance.CellsToDistance(1.0f);
                attacker.transform.position += Vector3.up * cell * 100.0f;
                Vector3 forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
                wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.name = "Attacker elevation validation cover";
                wall.transform.rotation = Quaternion.LookRotation(forward);
                wall.transform.localScale = new Vector3(cell * 5.0f, cell * 20.0f, cell * 0.002f);
                foreach (float elevation in new[] { -0.75f, 0.0f, 0.75f })
                {
                    target.transform.position = attacker.transform.position + forward * cell * 2.0f + Vector3.up * cell * elevation;
                    Bounds bounds = GetBodyBounds(renderers);
                    camera.transform.rotation = Quaternion.LookRotation(bounds.center - camera.transform.position);
                    foreach (float hiddenFraction in new[] { 0.0f, 0.25f, 0.5f, 0.75f, 1.0f })
                    {
                        Vector3 middle = Vector3.Lerp(camera.transform.position, bounds.center, 0.5f);
                        float boundary = Mathf.Lerp(camera.transform.position.y, bounds.min.y + bounds.size.y * hiddenFraction, 0.5f);
                        wall.transform.position = new Vector3(middle.x, boundary - cell * 10.0f, middle.z);
                        Physics.SyncTransforms();
                        bool expected = hiddenFraction <= 0.5f;
                        bool visible = sensor.TryGetVisibleBodyPoint(target, 0.5f, out Vector3 aimPoint);
                        Check(visible == expected, $"露出率: elevation={elevation}, hidden={hiddenFraction}, actual={visible}");
                        Check(weapon.CanSeeTarget(targetUnit) == expected, "Attackerの視認条件が一致しません。");
                        MethodInfo highlight = typeof(PranamBase).GetMethod("CanHighlightUnit", BindingFlags.Instance | BindingFlags.NonPublic);
                        MethodInfo selection = weapon.GetType().GetMethod("CanSelectAttackTarget", BindingFlags.Instance | BindingFlags.NonPublic);
                        Check((bool)highlight.Invoke(weapon, new object[] { targetUnit }) == expected, "ハイライトの露出条件が一致しません。");
                        Check((bool)selection.Invoke(weapon, new object[] { targetUnit }) == expected, "攻撃可能条件が一致しません。");
                        if (visible && hiddenFraction == 0.5f)
                        {
                            ValidateEffects(attacker.transform.position, target, aimPoint, cell);
                        }
                    }
                }

                Debug.Log("PASS: Attacker elevation, 50% exposure threshold, highlight/attack agreement, pitched Unbra/Zephyr meshes and actual capsule contacts.");
            }
            finally
            {
                if (wall != null)
                {
                    UnityEngine.Object.DestroyImmediate(wall);
                }

                attacker.transform.position = originalAttackerPosition;
                target.transform.position = originalTargetPosition;
                camera.transform.rotation = originalCameraRotation;
                camera.cullingMask = originalMask;
                foreach ((Renderer renderer, bool enabled, bool hidden) in renderingState)
                {
                    renderer.enabled = enabled;
                    renderer.forceRenderingOff = hidden;
                }

                Physics.SyncTransforms();
            }
        }

        /// <summary>
        /// 実Prefabの描画中心線とカプセル問い合わせが段差の相手へ届くか検証します。
        /// </summary>
        private static void ValidateEffects(Vector3 origin, MicroUnitBehavior target, Vector3 aimPoint, float cell)
        {
            Vector3 direction = AttackerSlashShape.GetAttackDirection(origin, aimPoint, Vector3.forward);
            Quaternion rotation = Quaternion.LookRotation(direction);
            foreach (string resource in new[] { "Trion/Attacker/Slash01", "Trion/Attacker/Slash02" })
            {
                foreach (bool isMain in new[] { true, false })
                {
                    GameObject instance = UnityEngine.Object.Instantiate(Resources.Load<GameObject>(resource), origin, rotation);
                    try
                    {
                        AttackerSlashVfx vfx = instance.GetComponent<AttackerSlashVfx>();
                        vfx.PreparePreview(new PranamContext
                        {
                            IsMain = isMain,
                            MeleeRange = cell * (resource.EndsWith("01") ? 3.5f : 5.0f),
                            MeleeStartDistance = Vector3.Distance(origin, target.transform.position),
                            MeleeCellSpacing = cell,
                            MeleeLungeDistance = cell * 0.5f,
                            MeleeDuration = 0.5f
                        });
                        Check(Vector3.Dot(instance.transform.forward, direction) > 0.9999f, "VFXの向きが露出部分と一致しません。");
                        MethodInfo fill = typeof(AttackerSlashVfx).GetMethod("FillPoints", BindingFlags.NonPublic | BindingFlags.Instance);
                        MethodInfo find = typeof(AttackerSlashVfx).GetMethod("FindContacts", BindingFlags.NonPublic | BindingFlags.Instance);
                        FieldInfo overlaps = typeof(AttackerSlashVfx).GetField("_overlaps", BindingFlags.NonPublic | BindingFlags.Instance);
                        bool touched = false;
                        for (float time = 0.18f; time <= 0.82f && !touched; time += 0.01f)
                        {
                            vfx.RenderPreview(time);
                            fill.Invoke(vfx, new object[] { time });
                            for (int segment = 1; segment <= 32 && !touched; segment++)
                            {
                                int count = (int)find.Invoke(vfx, new object[] { segment });
                                Collider[] hits = (Collider[])overlaps.GetValue(vfx);
                                for (int index = 0; index < count; index++)
                                {
                                    touched |= hits[index] != null && hits[index].GetComponentInParent<MicroUnitBehavior>() == target;
                                }
                            }
                        }

                        Check(touched, $"段差の相手へ当たり判定が届きません: {resource}, main={isMain}");
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(instance);
                    }
                }
            }
        }

        /// <summary>
        /// 描画される身体のBoundsを結合します。
        /// </summary>
        private static Bounds GetBodyBounds(Renderer[] renderers)
        {
            Bounds bounds = default;
            bool hasBounds = false;
            foreach (Renderer renderer in renderers)
            {
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
                {
                    continue;
                }

                if (hasBounds)
                {
                    bounds.Encapsulate(renderer.bounds);
                }
                else
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
            }

            Check(hasBounds, "身体の描画範囲がありません。");
            return bounds;
        }

        /// <summary>
        /// 条件の不一致を検証失敗として報告します。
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
