using UnityEngine;

namespace Vs01
{
    public sealed partial class MapEnvironment
    {
        private static readonly float[] CourseBottoms = { -.055f, .92f, 1.91f };
        private static readonly float[] CourseTops = { .92f, 1.91f, 2.985f };
        private static readonly float[] CourseFaces = { 1.65f, 1.15f, .59f };

        private void AddTerraceCourses(BasePlot plot, Surface masonry)
        {
            var outline = TerraceOutline(plot);
            for (int edge = 0; edge < outline.Count; edge++)
            {
                var start = outline[edge];
                var end = outline[(edge + 1) % outline.Count];
                var direction = (end - start).normalized;
                var outward = Outward(direction);
                float length = Vector2.Distance(start, end);
                bool entrance = Vector2.Dot(outward, plot.ExitDirection) > .99f &&
                    Mathf.Abs(Vector2.Dot(plot.Gate - start, outward)) < .01f;
                float gate = Vector2.Dot(plot.Gate - start, direction);

                for (int row = 0; row < CourseBottoms.Length; row++)
                {
                    if (entrance && gate > 0 && gate < length)
                    {
                        AddStoneRun(masonry, start, direction, 0, gate - 3.12f, row, edge + plot.Id * 13);
                        AddStoneRun(masonry, start, direction, gate + 3.12f, length, row, edge + plot.Id * 19);
                    }
                    else
                        AddStoneRun(masonry, start, direction, 0, length, row, edge + plot.Id * 13);
                }
            }
        }

        private static void AddStoneRun(Surface surface, Vector2 start, Vector2 along,
            float begin, float end, int row, int seed)
        {
            if (end - begin < .12f) return;
            Vector2 outward = Outward(along);
            int count = Mathf.Max(1, Mathf.RoundToInt((end - begin) / (row == 2 ? 2.08f : 2.6f)));
            float pitch = (end - begin) / count;
            float prior = begin;
            for (int i = 0; i < count; i++)
            {
                float sway = Mathf.Sin((i + 1) * 1.91f + row * 2.47f + seed);
                float next = i == count - 1 ? end : begin + (i + 1 + .21f * sway) * pitch;
                float variation = Mathf.PerlinNoise(prior * .64f + row * 3.3f, seed * .82f + 32);
                float top = Mathf.Min(Arena.PlateauHeight - .008f, CourseTops[row] - .037f + (variation - .5f) * .096f);
                float bottom = CourseBottoms[row] + .027f;
                float face = CourseFaces[row] + (variation - .5f) * .22f;
                var stone = Blend(RGB(112, 105, 121), RGB(172, 155, 151), variation);
                var rim = Blend(stone, RGB(177, 160, 155), .26f);
                if (row == 2)
                    rim = Blend(rim, RGB(133, 149, 74), Mathf.SmoothStep(0, .64f, variation - .16f));
                float joint = Mathf.Min(.043f, (next - prior) * .075f);
                AddTerraceBlock(surface, start, along, outward, prior + joint, next - joint, bottom, top, face, stone, rim);
                prior = next;
            }
        }

        private static void AddTerraceBlock(Surface surface, Vector2 start, Vector2 along, Vector2 outward,
            float left, float right, float bottom, float top, float face, Color32 stone, Color32 rim)
        {
            float bevel = Mathf.Min(.14f, (right - left) * .21f);
            int front = surface.positions.Count;
            Vertex(left + bevel, bottom, face, stone);
            Vertex(left, bottom + bevel, face, stone);
            Vertex(left, top - bevel, face, stone);
            Vertex(left + bevel, top, face, rim);
            Vertex(right - bevel, top, face, rim);
            Vertex(right, top - bevel, face, stone);
            Vertex(right, bottom + bevel, face, stone);
            Vertex(right - bevel, bottom, face, stone);

            float midX = (left + right) * .5f;
            float midY = (bottom + top) * .5f;
            int ridge = surface.positions.Count;
            for (int i = 0; i < 8; i++)
            {
                Vector3 edge = surface.positions[front + i];
                float x = Vector2.Dot(new Vector2(edge.x, edge.z) - start, along);
                Vertex(Mathf.Lerp(x, midX, .13f), Mathf.Lerp(edge.y, midY, .19f),
                    face + .12f, Blend(stone, rim, .17f));
            }
            int center = Vertex(midX, midY, face + .13f, stone);
            for (int i = 0; i < 8; i++)
            {
                int j = (i + 1) % 8;
                surface.Quad(front + i, front + j, ridge + j, ridge + i);
                surface.Triangle(ridge + i, ridge + j, center);
            }

            float back = Mathf.Max(0, face - (top > 2.8f ? .70f : .76f));
            int rearLeft = Vertex(left + bevel, top - .015f, back, rim);
            int rearRight = Vertex(right - bevel, top - .015f, back, rim);
            surface.Quad(front + 3, rearLeft, rearRight, front + 4);
            int rearLeftBase = Vertex(left, bottom + bevel, back, stone);
            int rearRightBase = Vertex(right, bottom + bevel, back, stone);
            surface.Quad(front + 1, rearLeftBase, rearLeft, front + 2);
            surface.Quad(front + 5, rearRight, rearRightBase, front + 6);

            int Vertex(float x, float y, float depth, Color32 color) =>
                surface.Vertex(Position(start + along * x + outward * depth, y), color);
        }
    }
}
