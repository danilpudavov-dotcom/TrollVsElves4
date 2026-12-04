using UnityEngine;
using UnityEngine.Rendering;

namespace Vs01
{
    public sealed partial class MapEnvironment
    {
        private static readonly float[] ApproachLanes = { -1, -.82f, -.65f, -.47f, -.27f, 0, .27f, .47f, .65f, .82f, 1 };

        private static float ApproachHeight(float distance) => Arena.PlateauHeight * (1 - Mathf.Clamp01(distance / 8));

        private static float ApproachWidth(float travel) => Mathf.Lerp(3.2f, 4.65f, Mathf.SmoothStep(0, 1, travel));

        private void BuildApproach(BasePlot plot)
        {
            var surface = new Surface();
            var forward = plot.ExitDirection;
            var side = P(-forward.y, forward.x);
            int columns = ApproachLanes.Length;
            const int rows = 25;
            for (int row = 0; row < rows; row++)
            {
                float d = Mathf.Lerp(-.42f, 10.1f, row / (rows - 1f));
                float travel = Mathf.Clamp01(d / 8);
                float width = ApproachWidth(travel);
                float curl = Mathf.Sin(travel * Mathf.PI) * Mathf.Sin(travel * 3.8f + plot.Id * 1.31f) * .46f;
                for (int col = 0; col < columns; col++)
                {
                    float lane = ApproachLanes[col];
                    float contour = .69f * (Mathf.PerlinNoise(plot.Id * 12.5f + lane, d * .48f + 32) - .5f);
                    float across = (width + contour) * lane;
                    float stagger = Mathf.SmoothStep(0, .56f, travel) * lane * lane * (.44f * Mathf.Sin(plot.Id + d*.86f + lane));
                    Vector2 p = plot.Gate + forward * (d + stagger) + side * across;
                    float fringe = Mathf.SmoothStep(0, 1, (Mathf.Abs(across) - 2.85f) / 1.66f);
                    float y = Mathf.Max(.014f, ApproachHeight(d) + .020f - fringe * (.10f + .27f * travel));
                    float grain = Mathf.PerlinNoise(p.x * .57f + 24, p.y * .57f + 12);
                    float treadWidth = Mathf.Lerp(1.45f, 2.0f, travel) + grain * .42f;
                    float tread = (1 - Mathf.SmoothStep(0, 1, (Mathf.Abs(across - curl) - .60f) / treadWidth)) * (.67f + .19f * grain);
                    var earth = Blend(RGB(147, 113, 73), RGB(194, 154, 97), grain);
                    var grass = Grass(p, travel < .50f);
                    var rock = Blend(RGB(121, 106, 105), RGB(165, 146, 112), grain);
                    grass = Blend(grass, rock, fringe * Mathf.Sin(travel * Mathf.PI) * .48f);
                    var color = Blend(grass, earth, tread);
                    if (d < .32f)
                        color = Blend(TerraceGrass(plot, p), color, Mathf.SmoothStep(0, 1, (d + .40f) / .72f));
                    float groundMix = Mathf.Max(Mathf.SmoothStep(0, 1, (d - 7.32f) / 2.18f), fringe * travel * .71f);
                    color = Blend(color, Grass(p, false), groundMix);
                    color.a = (byte)Mathf.RoundToInt(groundMix * 255);
                    surface.Vertex(Position(p, y), color);
                    if (row == 0 || col == 0) continue;
                    int i = row * columns + col;
                    surface.Quad(i - columns - 1, i - columns, i, i - 1);
                }
            }
            AddApproachBanks(surface, side, rows, columns);
            Draw($"Ramp {plot.Id:D2} · six metre entrance", surface, kit.ground != null ? kit.ground : kit.terrain);
            if (!models.ContainsKey("ramp_ledge")) return;

            float yaw = Mathf.Atan2(forward.x, forward.y) * Mathf.Rad2Deg;
            foreach (int flank in new[] { -1, 1 })
            for (int i = 0; i < 3; i++)
            {
                float d = 1.45f + i * 2.67f + .37f * Mathf.Sin(plot.Id + flank * 1.31f + i);
                float edge = ApproachWidth(d / 8);
                float offset = Mathf.Max(4.14f, edge + .17f) + .10f * Mathf.Cos(plot.Id * 1.4f + i * flank);
                Vector2 p = plot.Gate + forward * d + side * (flank * offset);
                string stone = (i + flank + plot.Id) % 3 == 0 ? "ramp_moss" : "ramp_ledge";
                float height = ApproachHeight(d);
                float shoulder = height * (1 - Mathf.Clamp01((offset - edge) / Mathf.Max(.12f, height / 1.6f)));
                TryScenery(stone, p, Mathf.Max(-.06f, shoulder - .32f), yaw + 75 + flank * (14 + i * 9),
                    .72f + .16f * Mathf.Sin((plot.Id + i + flank) * .88f));
            }

            foreach (float d in new[] { 1.03f, 5.75f, 7.68f })
            {
                float x = Mathf.Sin(plot.Id * 1.54f + d * 1.44f) * 1.41f;
                var stone = Model("ramp_tread", plot.Gate + forward * d + side * x, ApproachHeight(d) + .012f,
                    yaw, .59f + .15f * Mathf.Cos(plot.Id + d));
                stone.localRotation = Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(20.556f, 0, 0) *
                    Quaternion.Euler(0, Mathf.Sin(plot.Id + d) * 32, 0);
            }
        }

        private static void AddApproachBanks(Surface surface, Vector2 side, int rows, int columns)
        {
            foreach (int flank in new[] { -1, 1 })
            {
                int col = flank < 0 ? 0 : columns - 1;
                int previousMiddle = -1, previousFoot = -1;
                for (int row = 1; row < rows; row++)
                {
                    int top = row * columns + col;
                    Vector3 border = surface.positions[top];
                    Vector2 p = P(border.x, border.z);
                    float soil = Mathf.PerlinNoise(p.x * .58f + 36, p.y * .59f + 22);
                    float width = (.78f + soil * .46f) * Mathf.Clamp01(border.y / 1.6f);
                    Vector2 middle = p + side * (flank * width * .51f);
                    Vector2 foot = p + side * (flank * width);
                    var rock = Blend(RGB(102, 91, 93), RGB(149, 129, 106), soil);
                    rock.a = 75;
                    int middleIndex = surface.Vertex(Position(middle, Mathf.Max(.014f, border.y * .53f)), rock);
                    var turf = Grass(foot, false);
                    turf.a = 255;
                    int footIndex = surface.Vertex(Position(foot, .012f), turf);
                    if (previousMiddle >= 0)
                    {
                        if (flank < 0)
                        {
                            surface.Quad(top - columns, top, middleIndex, previousMiddle);
                            surface.Quad(previousMiddle, middleIndex, footIndex, previousFoot);
                        }
                        else
                        {
                            surface.Quad(top - columns, previousMiddle, middleIndex, top);
                            surface.Quad(previousMiddle, previousFoot, footIndex, middleIndex);
                        }
                    }
                    previousMiddle = middleIndex;
                    previousFoot = footIndex;
                }
            }
        }

        private void AddFireEffect(string id, Transform fixture)
        {
            if (kit.flame == null || kit.flameCard == null) return;
            Vector3 shape = id switch
            {
                "torch" => new Vector3(.66f, .83f, 1.805f),
                "brazier" => new Vector3(1.47f, 1.66f, 1.0f),
                "campfire" => new Vector3(1.93f, 2.12f, .194f),
                _ => Vector3.zero
            };
            if (shape.x <= 0) return;
            if (!models[id].levels[0].name.StartsWith("polish_", System.StringComparison.Ordinal)) return;
            var effect = Node("Animated flame", fixture);
            effect.localPosition = Vector3.up * shape.z;
            effect.localScale = new Vector3(shape.x, shape.y, shape.x);
            effect.gameObject.AddComponent<MeshFilter>().sharedMesh = kit.flameCard;
            var renderer = effect.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = kit.flame;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
        }
    }
}
