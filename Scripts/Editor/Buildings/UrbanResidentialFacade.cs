using System;
using System.Collections.Generic;
using UnityEngine;

namespace PranaTactics.Editor.Buildings
{
    /// <summary>
    /// 居室、階段室、出入口の役割に応じた住宅の開口とバルコニーを構築します。
    /// </summary>
    internal sealed class UrbanResidentialFacade
    {
        /// <summary>
        /// バルコニーの外壁からの出幅です。
        /// </summary>
        internal const float k_BalconyDepth = 0.425f;

        /// <summary>
        /// 人の腰より高い、床からの手すり高さです。
        /// </summary>
        private const float k_GuardHeight = 0.37f;

        /// <summary>
        /// 床と外壁の仕上げメッシュです。
        /// </summary>
        private readonly UrbanBuildingMesh _trim;

        /// <summary>
        /// ガラスのメッシュです。
        /// </summary>
        private readonly UrbanBuildingMesh _glass;

        /// <summary>
        /// サッシと手すりのメッシュです。
        /// </summary>
        private readonly UrbanBuildingMesh _metal;

        /// <summary>
        /// 玄関扉のメッシュです。
        /// </summary>
        private readonly UrbanBuildingMesh _joinery;

        /// <summary>
        /// 軒下から求めた階高です。
        /// </summary>
        private readonly float _floorHeight;

        /// <summary>
        /// 屋根と干渉しない装飾の上限です。
        /// </summary>
        private readonly float _ceiling;

        /// <summary>
        /// 居室と側面窓の対応を求める建物の輪郭です。
        /// </summary>
        private readonly Vector2[] _polygon;

        /// <summary>
        /// 階段室の壁面番号です。
        /// </summary>
        private readonly int _serviceEdge;

        /// <summary>
        /// バルコニーを配置する壁面番号です。
        /// </summary>
        private readonly HashSet<int> _balconyFaces = new();

        /// <summary>
        /// 居室用の窓を配置した側面の番号です。
        /// </summary>
        private readonly HashSet<int> _roomWindowFaces = new();

        /// <summary>
        /// 同じ壁面での開口重複を検証する矩形です。
        /// </summary>
        private readonly Dictionary<int, List<Rect>> _openings = new();

        /// <summary>
        /// 配置した腰窓・小窓の数です。
        /// </summary>
        private int _windowCount;

        /// <summary>
        /// 配置した玄関扉・ガラス扉の数です。
        /// </summary>
        private int _doorCount;

        /// <summary>
        /// 出入りできる扉と一緒に配置したバルコニーの数です。
        /// </summary>
        private int _balconyCount;

        /// <summary>
        /// 通常の窓を割り当てた居室区画の数です。
        /// </summary>
        private int _roomCount;

        /// <summary>
        /// バルコニー扉とは別に居室用として配置した窓の数です。
        /// </summary>
        private int _roomWindowCount;

        private readonly struct WallFace
        {
            /// <summary>
            /// 輪郭内の壁面番号です。
            /// </summary>
            internal readonly int Index;

            /// <summary>
            /// 壁面の始点です。
            /// </summary>
            internal readonly Vector3 Start;

            /// <summary>
            /// 壁面の終点です。
            /// </summary>
            internal readonly Vector3 End;

            /// <summary>
            /// 壁面の長さです。
            /// </summary>
            internal readonly float Length;

            /// <summary>
            /// 建物の外向きの法線です。
            /// </summary>
            internal readonly Vector3 Normal;

            /// <summary>
            /// 開口の正面を外へ向ける回転です。
            /// </summary>
            internal readonly Quaternion Rotation;

            /// <summary>
            /// 反時計回りの輪郭辺から壁面を初期化します。
            /// </summary>
            internal WallFace(Vector2[] polygon, int index)
            {
                Index = index;
                Vector2 a = polygon[index];
                Vector2 b = polygon[(index + 1) % polygon.Length];
                Start = new Vector3(a.x, 0, a.y);
                End = new Vector3(b.x, 0, b.y);
                Length = Vector2.Distance(a, b);
                Vector2 tangent = (b - a).normalized;
                Normal = new Vector3(tangent.y, 0, -tangent.x);
                Rotation = Quaternion.LookRotation(Normal);
            }

            /// <summary>
            /// 壁面上の位置を取得します。
            /// </summary>
            internal Vector3 Point(float fraction)
            {
                return Vector3.Lerp(Start, End, fraction);
            }
        }

        /// <summary>
        /// 共通部品と寸法を受け取ります。
        /// </summary>
        private UrbanResidentialFacade(UrbanBuildingDefinition definition, UrbanBuildingMesh trim,
            UrbanBuildingMesh glass, UrbanBuildingMesh metal, UrbanBuildingMesh joinery, float eave, float ceiling,
            Vector2[] polygon)
        {
            _trim = trim;
            _glass = glass;
            _metal = metal;
            _joinery = joinery;
            _floorHeight = eave / definition.Levels;
            _ceiling = ceiling;
            _polygon = polygon;
            _serviceEdge = FindServiceEdge(polygon);
        }

        /// <summary>
        /// 種類ごとに窓と扉の配置を決め、検証結果を返します。
        /// </summary>
        internal static string Build(UrbanBuildingDefinition definition, Vector2[] polygon,
            UrbanBuildingMesh trim, UrbanBuildingMesh glass, UrbanBuildingMesh metal, UrbanBuildingMesh joinery,
            float eave, float ceiling)
        {
            var builder = new UrbanResidentialFacade(definition, trim, glass, metal, joinery, eave, ceiling, polygon);
            int serviceEdge = FindServiceEdge(polygon);
            var front = new WallFace(polygon, 0);
            for (int edge = 0; edge < polygon.Length; edge++)
            {
                var face = new WallFace(polygon, edge);
                builder.AddFloorEdges(definition, face);
                if (definition.Kind == UrbanBuildingKind.House)
                {
                    builder.BuildHouseFace(definition.Levels, face);
                }
                else
                {
                    bool balconyFace = edge != serviceEdge && edge != (serviceEdge + polygon.Length - 1) % polygon.Length &&
                        (edge == 0 || Vector3.Dot(face.Normal, front.Normal) < -0.9f);
                    if (balconyFace)
                    {
                        builder._balconyFaces.Add(edge);
                    }
                }
            }
            if (definition.Kind == UrbanBuildingKind.Apartment)
            {
                for (int edge = 0; edge < polygon.Length; edge++)
                {
                    if (builder._balconyFaces.Contains(edge))
                    {
                        builder.BuildApartmentFace(definition.Levels, new WallFace(polygon, edge), false, true, false);
                    }
                }
                for (int edge = 0; edge < polygon.Length; edge++)
                {
                    if (!builder._balconyFaces.Contains(edge))
                    {
                        builder.BuildApartmentFace(definition.Levels, new WallFace(polygon, edge), edge == serviceEdge,
                            false, edge == (serviceEdge + polygon.Length - 1) % polygon.Length);
                    }
                }
            }
            if (definition.Levels > 1 && builder._balconyCount == 0)
            {
                throw new InvalidOperationException("住宅の上階にバルコニーを配置できませんでした。");
            }
            return $"{definition.Kind}: 腰窓・小窓={builder._windowCount}, 出入口={builder._doorCount}, " +
                $"バルコニー={builder._balconyCount}（各3面の手すり・掃き出しガラス扉付き）。開口の重複なし。" +
                $"居室区画={builder._roomCount}, 居室用の通常窓={builder._roomWindowCount}。";
        }

        /// <summary>
        /// 入隅に隣接する壁を階段室側に選びます。
        /// </summary>
        internal static int FindServiceEdge(Vector2[] polygon)
        {
            for (int index = 0; index < polygon.Length; index++)
            {
                Vector2 incoming = polygon[index] - polygon[(index + polygon.Length - 1) % polygon.Length];
                Vector2 outgoing = polygon[(index + 1) % polygon.Length] - polygon[index];
                if (incoming.x * outgoing.y - incoming.y * outgoing.x < 0)
                {
                    return index;
                }
            }
            return polygon.Length - 1;
        }

        /// <summary>
        /// 基礎と薄い床スラブの端部を作成します。
        /// </summary>
        private void AddFloorEdges(UrbanBuildingDefinition definition, WallFace face)
        {
            _trim.Box(face.Point(0.5f) + Vector3.up * 0.035f,
                new Vector3(face.Length, 0.07f, 0.06f), face.Rotation);
            if (definition.Kind == UrbanBuildingKind.Apartment)
            {
                for (int level = 1; level < definition.Levels; level++)
                {
                    _trim.Box(face.Point(0.5f) + Vector3.up * (_floorHeight * level - 0.025f),
                        new Vector3(face.Length, 0.035f, 0.045f), face.Rotation);
                }
            }
        }

        /// <summary>
        /// 戸建ての玄関、居間、居室、採光窓を配置します。
        /// </summary>
        private void BuildHouseFace(int levels, WallFace face)
        {
            for (int level = 0; level < levels; level++)
            {
                if (face.Index == 0)
                {
                    if (level == 0)
                    {
                        AddOpening(face, 0.23f, 0, 0.025f, 0.30f, _floorHeight * 0.73f, false, true);
                        AddOpening(face, 0.70f, 0, 0.27f, 0.56f, _floorHeight * 0.38f, false, false);
                        Vector3 porch = face.Point(0.23f);
                        _trim.Box(porch + face.Normal * 0.12f + Vector3.up * 0.018f,
                            new Vector3(0.48f, 0.036f, 0.28f), face.Rotation);
                        _trim.Box(porch + face.Normal * 0.10f + Vector3.up * (_floorHeight * 0.82f),
                            new Vector3(0.48f, 0.03f, 0.23f), face.Rotation);
                    }
                    else
                    {
                        AddBalcony(face, 0.62f, level, Mathf.Min(face.Length * 0.6f, 1.1f));
                    }
                }
                else if (face.Index % 2 == 1)
                {
                    bool small = level == 0;
                    foreach (float fraction in new[] { 0.28f, 0.72f })
                    {
                        AddOpening(face, fraction, level, small ? 0.39f : 0.30f,
                            small ? 0.30f : 0.42f, _floorHeight * (small ? 0.25f : 0.36f), false, false);
                    }
                }
                else
                {
                    if (level > 0)
                    {
                        foreach (float fraction in new[] { 0.28f, 0.72f })
                        {
                            AddOpening(face, fraction, level, 0.30f, 0.40f, _floorHeight * 0.36f, false, false);
                        }
                    }
                    else
                    {
                        AddOpening(face, 0.55f, level, 0.30f, 0.48f, _floorHeight * 0.36f, false, false);
                    }
                }
            }
        }

        /// <summary>
        /// 住戸側のバルコニーと階段室側の小窓を配置します。
        /// </summary>
        private void BuildApartmentFace(int levels, WallFace face, bool serviceFace, bool balconyFace, bool blankFace)
        {
            int bays = Mathf.Clamp(Mathf.FloorToInt(face.Length / 1.25f), 1, 3);
            for (int level = 0; level < levels; level++)
            {
                if (balconyFace)
                {
                    for (int bay = 0; bay < bays; bay++)
                    {
                        float fraction = (bay + 0.5f) / bays;
                        _roomCount++;
                        int windowsBefore = _windowCount;
                        if (level > 0)
                        {
                            AddBalcony(face, fraction, level, face.Length / bays - 0.18f);
                        }
                        else
                        {
                            AddOpening(face, fraction, level, 0.28f,
                                Mathf.Min(face.Length / bays * 0.53f, 0.62f), _floorHeight * 0.40f, false, false);
                        }
                        AddRoomSideWindow(face, fraction, level);
                        int roomWindows = _windowCount - windowsBefore;
                        if (roomWindows < 1)
                        {
                            throw new InvalidOperationException("通常の窓がない居室区画があります。");
                        }
                        _roomWindowCount += roomWindows;
                    }
                }
                else if (serviceFace)
                {
                    AddOpening(face, 0.5f, level, level == 0 ? 0.025f : 0.24f,
                        level == 0 ? 0.34f : 0.20f, _floorHeight * (level == 0 ? 0.73f : 0.47f), false, level == 0);
                }
                else if (!blankFace && !_roomWindowFaces.Contains(face.Index) && face.Length > 0.7f)
                {
                    AddOpening(face, 0.5f, level, 0.34f, face.Index % 2 == 0 ? 0.26f : 0.42f,
                        _floorHeight * 0.32f, false, false);
                }
            }
        }

        /// <summary>
        /// バルコニー側から居室の奥へ入り、左右の側面へ通常窓を割り当てます。
        /// </summary>
        private void AddRoomSideWindow(WallFace roomFace, float fraction, int level)
        {
            Vector3 interior = roomFace.Point(fraction) - roomFace.Normal * 0.60f;
            Vector2 origin = new Vector2(interior.x, interior.z);
            Vector3 alongWall = (roomFace.End - roomFace.Start).normalized;
            int selected = -1;
            float selectedFraction = 0;
            float closestDistance = float.PositiveInfinity;
            foreach (float side in new[] { -1.0f, 1.0f })
            {
                Vector2 direction = new Vector2(alongWall.x, alongWall.z) * side;
                int boundary = -1;
                float boundaryFraction = 0;
                float boundaryDistance = float.PositiveInfinity;
                for (int edge = 0; edge < _polygon.Length; edge++)
                {
                    Vector2 a = _polygon[edge];
                    Vector2 segment = _polygon[(edge + 1) % _polygon.Length] - a;
                    float denominator = direction.x * segment.y - direction.y * segment.x;
                    if (Mathf.Abs(denominator) < 0.00001f)
                    {
                        continue;
                    }
                    Vector2 delta = a - origin;
                    float distance = (delta.x * segment.y - delta.y * segment.x) / denominator;
                    float along = (delta.x * direction.y - delta.y * direction.x) / denominator;
                    if (distance > 0 && along >= 0 && along <= 1 && distance < boundaryDistance)
                    {
                        boundary = edge;
                        boundaryFraction = along;
                        boundaryDistance = distance;
                    }
                }
                if (boundary >= 0 && boundary != _serviceEdge && !_balconyFaces.Contains(boundary) &&
                    boundaryDistance < closestDistance)
                {
                    selected = boundary;
                    selectedFraction = boundaryFraction;
                    closestDistance = boundaryDistance;
                }
            }
            if (selected < 0)
            {
                throw new InvalidOperationException("バルコニーの横を避けて居室用の側面窓を配置できません。建物の輪郭を調整してください。");
            }
            var face = new WallFace(_polygon, selected);
            AddOpening(face, selectedFraction, level, 0.34f, 0.40f, _floorHeight * 0.32f, false, false);
            _roomWindowFaces.Add(selected);
        }

        /// <summary>
        /// 薄いサッシ枠とガラスを組み立て、隣接する開口との重複を検証します。
        /// </summary>
        private void AddOpening(WallFace face, float fraction, int level, float sill, float width,
            float height, bool slidingDoor, bool entrance)
        {
            width = Mathf.Min(width, face.Length - 0.16f);
            if (width < 0.15f)
            {
                throw new InvalidOperationException("窓・扉を配置する壁面が狭すぎます。");
            }
            float bottom = level * _floorHeight + sill;
            height = Mathf.Min(height, _ceiling - bottom - 0.025f);
            if (height < 0.18f || (slidingDoor && height < _floorHeight * 0.65f))
            {
                throw new InvalidOperationException("出入口と屋根の間隔が不足しています。階高を増やしてください。");
            }
            float offset = Mathf.Clamp(face.Length * fraction, width * 0.5f + 0.07f,
                face.Length - width * 0.5f - 0.07f);
            var rect = new Rect(offset - width * 0.5f - 0.02f, bottom - 0.02f, width + 0.04f, height + 0.04f);
            if (!_openings.TryGetValue(face.Index, out List<Rect> openings))
            {
                openings = new List<Rect>();
                _openings.Add(face.Index, openings);
            }
            foreach (Rect other in openings)
            {
                if (rect.Overlaps(other))
                {
                    throw new InvalidOperationException($"壁面{face.Index}で窓と扉が重なっています。");
                }
            }
            openings.Add(rect);
            Vector3 position = face.Point(offset / face.Length) + Vector3.up * (bottom + height * 0.5f) + face.Normal * 0.045f;
            const float border = 0.018f;
            foreach (float side in new[] { -1.0f, 1.0f })
            {
                _metal.Box(position + face.Rotation * Vector3.right * (side * (width + border) * 0.5f),
                    new Vector3(border, height + border * 2, 0.045f), face.Rotation);
                _metal.Box(position + Vector3.up * (side * (height + border) * 0.5f),
                    new Vector3(width, border, 0.045f), face.Rotation);
            }
            (entrance ? _joinery : _glass).Box(position, new Vector3(width, height, 0.025f), face.Rotation);
            if (!entrance && width > 0.32f)
            {
                _metal.Box(position + face.Normal * 0.02f, new Vector3(0.014f, height, 0.018f), face.Rotation);
            }
            if (entrance || slidingDoor)
            {
                float handleOffset = entrance ? width * 0.34f : 0.04f;
                _trim.Box(position + face.Rotation * Vector3.right * handleOffset + face.Normal * 0.035f,
                    new Vector3(0.012f, 0.065f, 0.025f), face.Rotation);
                _doorCount++;
            }
            else
            {
                _trim.Box(position + Vector3.down * (height * 0.5f + 0.025f),
                    new Vector3(width + 0.055f, 0.018f, 0.11f), face.Rotation);
                _windowCount++;
            }
        }

        /// <summary>
        /// 階の床高さに合うスラブと、その上へ出るガラス扉を配置します。
        /// </summary>
        private void AddBalcony(WallFace face, float fraction, int level, float width)
        {
            width = Mathf.Min(width, face.Length - 0.20f);
            if (width < 0.65f)
            {
                throw new InvalidOperationException("バルコニーの幅が不足しています。");
            }
            float centerOffset = Mathf.Clamp(face.Length * fraction, width * 0.5f + 0.06f,
                face.Length - width * 0.5f - 0.06f);
            float centerFraction = centerOffset / face.Length;
            float floor = level * _floorHeight + 0.035f;
            Vector3 origin = face.Point(centerFraction) + Vector3.up * floor;
            _trim.Box(origin + face.Normal * ((k_BalconyDepth - 0.035f) * 0.5f) - Vector3.up * 0.0225f,
                new Vector3(width, 0.045f, k_BalconyDepth + 0.035f), face.Rotation);
            _trim.Box(origin + face.Normal * (k_BalconyDepth - 0.025f) - Vector3.up * 0.06f,
                new Vector3(width, 0.06f, 0.045f), face.Rotation);
            Vector3 left = origin + face.Rotation * Vector3.left * (width * 0.5f - 0.015f);
            Vector3 right = origin + face.Rotation * Vector3.right * (width * 0.5f - 0.015f);
            Vector3 frontLeft = left + face.Normal * (k_BalconyDepth - 0.015f);
            Vector3 frontRight = right + face.Normal * (k_BalconyDepth - 0.015f);
            AddGuard(frontLeft, frontRight);
            AddGuard(left + face.Normal * 0.025f, frontLeft, false);
            AddGuard(right + face.Normal * 0.025f, frontRight, false);
            float doorSill = floor - level * _floorHeight + 0.012f;
            AddOpening(face, centerFraction, level, doorSill, Mathf.Min(width - 0.22f, 0.72f),
                _floorHeight * 0.73f, true, false);
            if (doorSill - (floor - level * _floorHeight) > 0.025f)
            {
                throw new InvalidOperationException("バルコニーの床と扉の敷居が離れています。");
            }
            _balconyCount++;
        }

        /// <summary>
        /// 縦格子と上部笠木で、指定されたバルコニーの辺を囲います。
        /// </summary>
        private void AddGuard(Vector3 start, Vector3 end, bool includeEnd = true)
        {
            Vector3 direction = end - start;
            float length = direction.magnitude;
            Quaternion rotation = Quaternion.LookRotation(Vector3.Cross(direction.normalized, Vector3.up));
            Vector3 middle = (start + end) * 0.5f;
            _metal.Box(middle + Vector3.up * k_GuardHeight,
                new Vector3(length + 0.025f, 0.025f, 0.03f), rotation);
            _metal.Box(middle + Vector3.up * 0.04f,
                new Vector3(length, 0.018f, 0.018f), rotation);
            int bars = Mathf.Max(2, Mathf.CeilToInt(length / 0.035f));
            for (int bar = 0; bar <= bars; bar++)
            {
                if (bar == bars && !includeEnd)
                {
                    continue;
                }
                _metal.Box(Vector3.Lerp(start, end, (float)bar / bars) + Vector3.up * (k_GuardHeight * 0.5f),
                    new Vector3(0.009f, k_GuardHeight, 0.009f), rotation);
            }
        }
    }
}
