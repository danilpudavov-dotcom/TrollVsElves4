using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    internal sealed partial class MatchView
    {
        private readonly Arena map;
        private readonly List<Mesh> worldMeshes = new List<Mesh>();
        private readonly Dictionary<int, MeshRenderer> plotMarkers = new Dictionary<int, MeshRenderer>();
        private readonly Color freePlot = new Color(.86f, .73f, .40f);
        private readonly Color occupiedPlot = new Color(.33f, .75f, .52f);
        private readonly Color neutralPlot = new Color(.70f, .68f, .60f);
        private Vector2 cameraCenter;
        private bool hasMapArt;
        public bool CameraFollows { get; private set; } = true;

        private Vector3 Surface(Vector2 point, float offset = 0) => ToWorld(point, map.SurfaceHeight(point) + offset);

        private void UpdateCamera(HeroState focus)
        {
            if (CameraFollows && focus != null) cameraCenter = focus.Position;
            var center = Surface(cameraCenter);
            Camera.transform.position = center - Camera.transform.forward * (map.FullMap ? 80 : 55);
        }

        public void ToggleFollow() => CameraFollows = !CameraFollows;
        public void Follow() => CameraFollows = true;

        public void Pan(Vector2 pixelDelta)
        {
            if (!map.FullMap || pixelDelta.sqrMagnitude == 0) return;
            CameraFollows = false;
            var right = Camera.transform.right;
            var forward = Vector3.Cross(right, Vector3.up);
            var delta = (right * pixelDelta.x + forward * pixelDelta.y) *
                (2 * Camera.orthographicSize / Mathf.Max(1, Screen.height));
            cameraCenter.x = Mathf.Clamp(cameraCenter.x - delta.x, map.Bounds.xMin, map.Bounds.xMax);
            cameraCenter.y = Mathf.Clamp(cameraCenter.y - delta.z, map.Bounds.yMin, map.Bounds.yMax);
        }

        public void Zoom(float factor)
        {
            if (map.FullMap) Camera.orthographicSize = Mathf.Clamp(Camera.orthographicSize * factor, 12, 72);
        }

        private void SyncPlotMarkers(MatchSimulation match)
        {
            foreach (var plot in map.Plots)
            {
                bool visible = match.IsOccupancyVisible(match.ActiveRole, plot);
                var color = !visible ? neutralPlot : match.BaseOwner(plot.Id) == null ? freePlot : occupiedPlot;
                plotMarkers[plot.Id].sharedMaterial = MaterialFor(color);
            }
        }

        private void MakeWorld()
        {
            var environment = Resources.Load<MapEnvironmentKit>("MapEnvironmentKit");
            if (environment != null && environment.HasRefinedEnvironment)
            {
                MapEnvironment.Build(map, root, environment, worldMeshes.Add);
                hasMapArt = true;
                foreach (var plot in map.Plots)
                    MakePlotMarker(plot);
                return;
            }

            var grass = new Color(.39f, .53f, .34f);
            var rock = new Color(.38f, .39f, .40f);
            var path = new Color(.51f, .44f, .31f);
            var plank = new Color(.56f, .39f, .23f);
            MakeRoads(path);
            foreach (var water in map.Water)
                Box("River", water, .04f, .07f, new Color(.19f, .46f, .56f));
            foreach (var bridge in map.Bridges)
                Box("Bridge", bridge, .12f, .18f, plank);

            Box("Camp hut", map.CampHut, 0, 3.8f, new Color(.41f, .29f, .23f));
            Box("Camp hut roof", map.CampHut, 3.8f, .55f, plank);
            Box("Elf starting zone", map.ElfSafeZone, .04f, .04f, new Color(.44f, .67f, .45f));
            foreach (var cliff in map.Cliffs) Box("Cliff", cliff, 0, 3.65f, rock);
            foreach (var plot in map.Plots)
            {
                foreach (var platform in plot.Platforms())
                    Box($"Plateau {plot.Id:D2}", platform, 0, Arena.PlateauHeight, grass);
                MakeRamp(plot, path);
                MakePlotMarker(plot);
            }

            foreach (var woods in map.Woods)
            {
                Box("Forest floor", woods, 0, .07f, new Color(.20f, .34f, .24f));
                for (float x = woods.xMin + 2; x < woods.xMax - 1; x += 3.8f)
                for (float z = woods.yMin + 2; z < woods.yMax - 1; z += 4.1f)
                {
                    float height = 4.7f + Mathf.Abs(Mathf.Sin(x + z)) * 2.4f;
                    var tree = Primitive("Tree", PrimitiveType.Sphere);
                    tree.transform.position = ToWorld(new Vector2(x + .28f * Mathf.Sin(z), z + .24f * Mathf.Cos(x)), height / 2);
                    tree.transform.localScale = new Vector3(3.2f, height, 3.2f);
                    tree.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(new Color(.22f, .41f, .29f));
                }
            }

            foreach (var formation in map.Rocks) Box("Rock formation", formation, 0, 6, rock);
            foreach (var ruin in map.RuinSites)
                Box("Future ruin site", new Rect(ruin - Vector2.one * 3, Vector2.one * 6), .03f, .06f,
                    new Color(.56f, .55f, .50f));
        }

        private void MakePlotMarker(BasePlot plot)
        {
            var wallCell = map.Footprint(plot.WallCell, plot.WallRotated ? new Vector2Int(1, 3)
                : new Vector2Int(3, 1), balance.CellSize);
            string name = $"Plot marker {plot.Id:D2}";
            if (!hasMapArt)
            {
                var legacy = Box(name, wallCell, 2.67f, .15f, neutralPlot);
                plotMarkers.Add(plot.Id, legacy.GetComponent<MeshRenderer>());
                return;
            }

            var vertices = new List<Vector3>(16);
            var indices = new List<int>(24);
            var side = new Vector2(-plot.ExitDirection.y, plot.ExitDirection.x);
            foreach (float flank in new[] { -1f, 1f })
            {
                float x = flank * 2.79f;
                AddStrip(x - .048f, x + .048f, -.61f, .61f);
                AddStrip(Mathf.Min(x, x - flank * .39f), Mathf.Max(x, x - flank * .39f), -.65f, -.55f);
            }
            var marker = Anchor(name);
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            marker.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = marker.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = MaterialFor(neutralPlot);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            plotMarkers.Add(plot.Id, renderer);
            worldMeshes.Add(mesh);

            void AddStrip(float xMin, float xMax, float zMin, float zMax)
            {
                int first = vertices.Count;
                vertices.Add(Point(xMin, zMin));
                vertices.Add(Point(xMax, zMin));
                vertices.Add(Point(xMax, zMax));
                vertices.Add(Point(xMin, zMax));
                indices.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }

            Vector3 Point(float x, float z) => Surface(wallCell.center + side * x + plot.ExitDirection * z, .045f);
        }

        private void MakeRamp(BasePlot plot, Color color)
        {
            var ramp = new GameObject($"Ramp {plot.Id:D2}", typeof(MeshFilter), typeof(MeshRenderer));
            ramp.transform.SetParent(root, false);
            var cross = new Vector2(-plot.ExitDirection.y, plot.ExitDirection.x) * 3;
            var outside = plot.Gate + plot.ExitDirection * 8;
            var mesh = new Mesh { name = ramp.name };
            mesh.vertices = new[]
            {
                ToWorld(plot.Gate - cross, Arena.PlateauHeight),
                ToWorld(plot.Gate + cross, Arena.PlateauHeight),
                ToWorld(outside - cross, .02f),
                ToWorld(outside + cross, .02f)
            };
            mesh.triangles = new[] { 0, 1, 2, 1, 3, 2 };
            mesh.RecalculateNormals();
            ramp.GetComponent<MeshFilter>().sharedMesh = mesh;
            ramp.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(color);
            worldMeshes.Add(mesh);
        }

        private void MakeRoads(Color color)
        {
            var vertices = new List<Vector3>();
            var faces = new List<int>();
            foreach (var segment in map.Roads)
            {
                Vector2 direction = (segment.to - segment.from).normalized;
                Vector2 cross = new Vector2(-direction.y, direction.x) * 1.6f;
                Vector2 from = segment.from - direction * .7f, to = segment.to + direction * .7f;
                int first = vertices.Count;
                vertices.Add(ToWorld(from - cross, .034f));
                vertices.Add(ToWorld(from + cross, .034f));
                vertices.Add(ToWorld(to - cross, .034f));
                vertices.Add(ToWorld(to + cross, .034f));
                faces.Add(first);
                faces.Add(first + 1);
                faces.Add(first + 2);
                faces.Add(first + 1);
                faces.Add(first + 3);
                faces.Add(first + 2);
            }
            var roads = new GameObject("Road surfaces", typeof(MeshFilter), typeof(MeshRenderer));
            roads.transform.SetParent(root, false);
            var mesh = new Mesh { name = roads.name };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateNormals();
            roads.GetComponent<MeshFilter>().sharedMesh = mesh;
            roads.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(color);
            worldMeshes.Add(mesh);
        }
    }
}
