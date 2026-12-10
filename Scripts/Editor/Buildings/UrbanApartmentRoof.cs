using System;
using UnityEngine;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 低層集合住宅の防水屋上、パラペット、階段室と設備を構築します。
    /// </summary>
    internal static class UrbanApartmentRoof
    {
        /// <summary>
        /// 外周の立ち上がり高さです。
        /// </summary>
        private const float k_ParapetHeight = 0.28f;

        /// <summary>
        /// 中央の移動面を残して屋上設備を端へ配置します。
        /// </summary>
        internal static string Build(UrbanBuildingDefinition definition, Vector2[] polygon,
            UrbanBuildingMesh structure, UrbanBuildingMesh detail)
        {
            float height = definition.Height;
            float overhang = definition.RoofOverhang;
            Vector2[] parapetOuter = UrbanBuildingMesh.ExpandFootprint(polygon, Mathf.Max(0, overhang - 0.025f));
            Vector2[] parapetInner = UrbanBuildingMesh.ExpandFootprint(polygon, Mathf.Max(0, overhang - 0.095f));
            if (overhang < 0.12f)
            {
                throw new ArgumentException("アパートの屋根はパラペットのため0.12マス以上張り出させてください。");
            }
            AddRing(structure, parapetOuter, parapetInner, height - 0.01f, height + k_ParapetHeight);
            Vector2[] copingOuter = UrbanBuildingMesh.ExpandFootprint(polygon, overhang);
            Vector2[] copingInner = UrbanBuildingMesh.ExpandFootprint(polygon, overhang - 0.12f);
            AddRing(detail, copingOuter, copingInner, height + k_ParapetHeight, height + k_ParapetHeight + 0.018f);
            int service = UrbanResidentialFacade.FindServiceEdge(polygon);
            Vector2 a = polygon[service];
            Vector2 b = polygon[(service + 1) % polygon.Length];
            Vector2 direction = (b - a).normalized;
            Vector3 outward = new Vector3(direction.y, 0, -direction.x);
            Vector3 wallCenter = new Vector3((a.x + b.x) * 0.5f, height, (a.y + b.y) * 0.5f);
            Vector3 hutCenter = wallCenter - outward * 0.45f;
            Quaternion rotation = Quaternion.LookRotation(-outward);
            ValidateHutFootprint(polygon, hutCenter, rotation);
            structure.Box(hutCenter + Vector3.up * 0.4f, new Vector3(0.70f, 0.80f, 0.65f), rotation);
            detail.Box(hutCenter + Vector3.up * 0.82f, new Vector3(0.78f, 0.04f, 0.73f), rotation);
            Vector3 doorBase = hutCenter - outward * 0.337f + Vector3.up * 0.06f;
            detail.Box(doorBase + Vector3.up * 0.32f, new Vector3(0.30f, 0.64f, 0.025f), rotation);
            foreach (float side in new[] { -1.0f, 1.0f })
            {
                structure.Box(doorBase + Vector3.up * 0.32f + rotation * Vector3.right * (side * 0.162f),
                    new Vector3(0.024f, 0.69f, 0.04f), rotation);
            }
            structure.Box(doorBase + Vector3.up * 0.654f, new Vector3(0.35f, 0.024f, 0.04f), rotation);
            structure.Box(doorBase - outward * 0.08f - Vector3.up * 0.035f,
                new Vector3(0.38f, 0.05f, 0.18f), rotation);
            structure.Box(doorBase + Vector3.up * 0.32f + rotation * Vector3.right * 0.10f - outward * 0.025f,
                new Vector3(0.012f, 0.06f, 0.02f), rotation);
            for (int vent = 0; vent < 2; vent++)
            {
                Vector2 point = Vector2.Lerp(a, b, 0.10f + vent * 0.08f);
                Vector3 position = new Vector3(point.x, height, point.y) - outward * 0.35f;
                detail.Cylinder(position + Vector3.up * 0.14f, 0.04f, 0.28f);
                detail.Cylinder(position + Vector3.up * 0.29f, 0.07f, 0.035f);
                structure.Box(position + Vector3.up * 0.02f, new Vector3(0.14f, 0.04f, 0.14f), Quaternion.identity);
            }
            AddDrains(polygon, height, detail);
            float roofArea = Area(copingOuter);
            float coveredArea = Area(copingOuter) - Area(copingInner) + 0.78f * 0.73f + 0.15f;
            float openRatio = 1 - coveredArea / roofArea;
            if (openRatio < 0.7f)
            {
                throw new InvalidOperationException("屋上の設備が密集しています。中央の移動面を広げてください。");
            }
            return $"Apartment roof: パラペット・笠木、階段室と屋上扉、換気管2本、排水口。" +
                $"設備の投影面積を除く屋根面={openRatio:P0}。";
        }

        /// <summary>
        /// 中央を塞がないリング状の立ち上がりを作成します。
        /// </summary>
        private static void AddRing(UrbanBuildingMesh builder, Vector2[] outer, Vector2[] inner, float bottom, float top)
        {
            for (int edge = 0; edge < outer.Length; edge++)
            {
                int next = (edge + 1) % outer.Length;
                Vector2[] strip = UrbanBuildingMesh.Normalize(new[] { outer[edge], outer[next], inner[next], inner[edge] });
                float minX = float.PositiveInfinity;
                float maxX = float.NegativeInfinity;
                foreach (Vector2 point in strip)
                {
                    minX = Mathf.Min(minX, point.x);
                    maxX = Mathf.Max(maxX, point.x);
                }
                builder.Extrude(strip, x => top, x => bottom, minX, maxX, 1);
            }
        }

        /// <summary>
        /// 階段室の四隅が建物に支持されることを確認します。
        /// </summary>
        private static void ValidateHutFootprint(Vector2[] polygon, Vector3 center, Quaternion rotation)
        {
            foreach (float x in new[] { -0.39f, 0.39f })
            {
                foreach (float z in new[] { -0.365f, 0.365f })
                {
                    Vector3 corner = center + rotation * new Vector3(x, 0, z);
                    if (!Contains(polygon, new Vector2(corner.x, corner.z)))
                    {
                        throw new InvalidOperationException("階段室を支持する屋根面が不足しています。建物の輪郭を広げてください。");
                    }
                }
            }
        }

        /// <summary>
        /// 立ち上がりの内側へ雨水排水口を配置します。
        /// </summary>
        private static void AddDrains(Vector2[] polygon, float height, UrbanBuildingMesh detail)
        {
            for (int edge = 0; edge < polygon.Length; edge++)
            {
                Vector2 a = polygon[edge];
                Vector2 b = polygon[(edge + 1) % polygon.Length];
                Vector2 tangent = (b - a).normalized;
                Vector2 point = Vector2.Lerp(a, b, 0.2f) - new Vector2(tangent.y, -tangent.x) * 0.12f;
                if (!Contains(polygon, point))
                {
                    continue;
                }
                detail.Cylinder(new Vector3(point.x, height + 0.006f, point.y), 0.045f, 0.012f);
            }
        }

        /// <summary>
        /// 輪郭内部の位置か確認します。
        /// </summary>
        private static bool Contains(Vector2[] polygon, Vector2 point)
        {
            bool inside = false;
            for (int edge = 0; edge < polygon.Length; edge++)
            {
                Vector2 a = polygon[edge];
                Vector2 b = polygon[(edge + 1) % polygon.Length];
                if ((a.y > point.y) != (b.y > point.y) &&
                    point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        /// <summary>
        /// 平面輪郭の面積を取得します。
        /// </summary>
        private static float Area(Vector2[] polygon)
        {
            float twiceArea = 0;
            for (int index = 0; index < polygon.Length; index++)
            {
                Vector2 a = polygon[index];
                Vector2 b = polygon[(index + 1) % polygon.Length];
                twiceArea += a.x * b.y - a.y * b.x;
            }
            return Mathf.Abs(twiceArea) * 0.5f;
        }
    }
}
