using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Vs01
{
    internal sealed partial class MatchView
    {
        private const float OccluderOpacity = .28f;
        private const float OccluderRange = 14f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private readonly Material occluderMaterial;
        private readonly MaterialPropertyBlock occluderProperties = new();
        private readonly Dictionary<int, float> buildingOpacity = new();
        private readonly List<(Ray ray, float depth, Vector2 hero)> occlusionProbes = new();

        private void PrepareOcclusion(MatchSimulation match)
        {
            occlusionProbes.Clear();
            AddOcclusionProbes(match, match.Troll, Role.Troll);
            foreach (var member in match.Elves) AddOcclusionProbes(match, member.Hero, Role.Elf);
        }

        private void AddOcclusionProbes(MatchSimulation match, HeroState hero, Role role)
        {
            if (!hero.Alive || !match.IsHeroVisible(match.ActiveRole, hero)) return;
            float height = balance.Hero(role).height;
            AddOcclusionProbe(Surface(hero.Position, height * .40f), hero.Position);
            AddOcclusionProbe(Surface(hero.Position, height * .74f), hero.Position);
        }

        private void AddOcclusionProbe(Vector3 point, Vector2 hero)
        {
            var viewport = Camera.WorldToViewportPoint(point);
            if (viewport.z <= 0 || viewport.x < 0 || viewport.x > 1 || viewport.y < 0 || viewport.y > 1)
                return;
            var ray = Camera.ViewportPointToRay(viewport);
            occlusionProbes.Add((ray, Vector3.Dot(point - ray.origin, ray.direction), hero));
        }

        private void DrawBuildingMaterial(BuildingState building, MeshRenderer visual, Color color, bool visible)
        {
            bool occluding = false;
            if (visible)
            {
                var bounds = visual.bounds;
                foreach (var (ray, depth, hero) in occlusionProbes)
                {
                    if (Arena.Distance(hero, building.Area) > OccluderRange ||
                        !bounds.IntersectRay(ray, out float distance) || distance >= depth - .1f) continue;
                    occluding = true;
                    break;
                }
            }

            float previous = buildingOpacity.TryGetValue(building.Id, out float opacity) ? opacity : 1f;
            float target = occluding ? OccluderOpacity : 1f;
            opacity = visible ? Mathf.MoveTowards(previous, target, Time.unscaledDeltaTime * (occluding ? 5 : 3.5f)) : 1;
            if (opacity < 1)
            {
                buildingOpacity[building.Id] = opacity;
                visual.sharedMaterial = occluderMaterial;
                color.a = opacity;
                occluderProperties.SetColor(BaseColorId, color);
                visual.SetPropertyBlock(occluderProperties);
                visual.shadowCastingMode = ShadowCastingMode.Off;
                return;
            }

            if (buildingOpacity.Remove(building.Id))
            {
                visual.SetPropertyBlock(null);
                visual.shadowCastingMode = ShadowCastingMode.On;
            }
            visual.sharedMaterial = MaterialFor(color);
        }
    }
}
