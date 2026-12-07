using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Vs01
{
    internal sealed partial class MatchView
    {
        private const int TargetLayer = 8;
        private readonly Transform root;
        private readonly MatchBalance balance;
        private readonly Dictionary<int, GameObject> buildings = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, GameObject> workers = new Dictionary<int, GameObject>();
        private readonly Dictionary<Color, Material> palette = new Dictionary<Color, Material>();
        private readonly List<int> removed = new List<int>();
        private readonly Dictionary<int, GameObject> elfViews = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, ElfAppearance> elfAppearances = new Dictionary<int, ElfAppearance>();
        private readonly GameObject troll, preview, selection;
        private readonly Material previewMaterial, opaqueMaterial;
        private Transform trollAppearance;
        private Animator trollAnimator;
        private double? previousTrollTime;
        private Vector2 previousTrollPosition;
        private static readonly int TrollSpeed = Animator.StringToHash("Speed");
        public Camera Camera { get; }

        public MatchView(Transform root, MatchBalance balance, Arena map, Material opaqueMaterial, Material transparentMaterial)
        {
            this.root = root;
            this.balance = balance;
            this.map = map;
            this.opaqueMaterial = opaqueMaterial;
            var cameraObject = new GameObject("Isometric Camera");
            cameraObject.transform.SetParent(root);
            cameraObject.tag = "MainCamera";
            Camera = cameraObject.AddComponent<Camera>();
            Camera.orthographic = true;
            Camera.orthographicSize = 21;
            Camera.transform.rotation = Quaternion.Euler(35.26439f, 45, 0);
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = new Color(.10f, .15f, .17f);
            var sun = new GameObject("Sun");
            sun.transform.SetParent(root);
            sun.transform.rotation = Quaternion.Euler(48, -32, 0);
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.intensity = 1.55f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.49f, .55f, .62f);
            if (map.FullMap)
                VS04Daylight.Apply(light);

            Box("Arena ground", map.Bounds, -.8f, .8f, new Color(.24f, .35f, .29f));
            if (map.FullMap) MakeWorld();
            else {
            Box("Buildable base", map.Base, -.07f, .07f, new Color(.35f, .46f, .36f));
            var entrance = map.Footprint(map.WallCell, balance.Building(BuildingKind.Wall).footprint, balance.CellSize);
            Box("Wall foundation", entrance, 0, .025f, new Color(.66f, .57f, .34f));
            Box("Troll camp", new Rect(map.TrollSpawn - new Vector2(4, 3), new Vector2(8, 6)),
                0, .04f, new Color(.48f, .30f, .24f));
            foreach (var obstacle in map.Obstacles)
                Box("Rock barrier", obstacle, 0, 2.8f, new Color(.33f, .35f, .39f));
            }

            MakeMarket(map);
            troll = MakeHero(Role.Troll, MatchSimulation.TrollId, new Color(.80f, .36f, .23f));
            selection = Primitive("Selection marker", PrimitiveType.Cylinder);
            selection.GetComponent<Renderer>().sharedMaterial = MaterialFor(new Color(.96f, .76f, .30f));
            selection.SetActive(false);

            preview = Primitive("Placement preview", PrimitiveType.Cube);
            previewMaterial = new Material(transparentMaterial);
            occluderMaterial = new Material(transparentMaterial) { name = "Camera occluder" };
            var renderer = preview.GetComponent<Renderer>();
            renderer.sharedMaterial = previewMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            preview.SetActive(false);
        }

        public void Dispose()
        {
            foreach (var material in palette.Values) Object.Destroy(material);
            Object.Destroy(previewMaterial);
            Object.Destroy(occluderMaterial);
            foreach (var mesh in worldMeshes) Object.Destroy(mesh);
        }

        public void Sync(MatchSimulation match, int selected)
        {
            foreach (var member in match.Elves)
            {
                if (!elfViews.TryGetValue(member.Id, out var avatar))
                {
                    avatar = MakeHero(Role.Elf, member.Id, new Color(.30f, .80f, .53f));
                    if (member.Number > 1) avatar.name = $"Elf {member.Number}";
                    elfViews.Add(member.Id, avatar);
                    var appearance = avatar.GetComponentInChildren<ElfAppearance>(true);
                    if (appearance != null)
                    {
                        appearance.SetPlayerColor(member.Number);
                        elfAppearances.Add(member.Id, appearance);
                    }
                }
                bool visible = match.IsHeroVisible(match.ActiveRole, member.Hero);
                if (elfAppearances.TryGetValue(member.Id, out var elf))
                    SyncElf(avatar, elf, member.Hero, match, visible);
                else
                    SyncHero(avatar, member.Hero, visible);
            }
            SyncHero(troll, match.Troll, match.IsHeroVisible(match.ActiveRole, match.Troll));
            SyncTrollAppearance(match.Troll, match.Elapsed);
            UpdateCamera(match.ViewHero);
            PrepareOcclusion(match);
            SyncPlotMarkers(match);
            foreach (var building in match.Buildings)
            {
                if (!buildings.TryGetValue(building.Id, out var item))
                {
                    item = MakeBuilding(building);
                    buildings.Add(building.Id, item);
                }
                bool visible = match.IsBuildingVisible(match.ActiveRole, building);
                item.SetActive(visible);
                var visual = item.transform.Find("Visual");
                var collider = item.transform.Find("Collision").GetComponent<BoxCollider>();
                float height = building.Definition.height;
                if (visual.localScale.y != height)
                {
                    visual.localPosition = collider.center = Vector3.up * (height / 2);
                    visual.localScale = collider.size = new Vector3(building.Area.width, height, building.Area.height);
                }
                Color color = BuildingColor(building.Kind);
                collider.enabled = !building.Ruin || match.ActiveRole == Role.Troll;
                Color stateColor = building.Ruin ? new Color(.30f, .28f, .26f) : !building.Complete(match.Elapsed)
                    ? new Color(.52f, .43f, .32f) : building.Upgrading ? Color.Lerp(color, new Color(.95f, .76f, .36f), .45f) : color;
                DrawBuildingMaterial(building, visual.GetComponent<MeshRenderer>(), stateColor, visible);
            }
            removed.Clear();
            foreach (var item in buildings)
                if (match.FindBuilding(item.Key) == null)
                {
                    item.Value.SetActive(false);
                    Object.Destroy(item.Value);
                    removed.Add(item.Key);
                }
            foreach (int id in removed)
            {
                buildings.Remove(id);
                buildingOpacity.Remove(id);
            }

            SyncWorkers(match);
            var selectedBuilding = match.FindBuilding(selected);
            var selectedWorker = match.FindWorker(selected);
            var selectedHero = match.FindElf(selected)?.Hero;
            bool showMarker = (selectedBuilding != null && match.IsBuildingVisible(match.ActiveRole, selectedBuilding)) ||
                (selectedWorker != null && match.IsWorkerVisible(match.ActiveRole, selectedWorker)) ||
                (selectedHero != null && match.IsHeroVisible(match.ActiveRole, selectedHero));
            selection.SetActive(showMarker);
            if (selectedBuilding != null)
            {
                var area = selectedBuilding.Area;
                selection.transform.position = Surface(area.center, .06f);
                selection.transform.localScale = new Vector3(area.width * 1.45f, .035f, area.height * 1.45f);
            }
            else if (showMarker)
            {
                selection.transform.position = Surface(selectedWorker?.Position ?? selectedHero.Position, .06f);
                selection.transform.localScale = new Vector3(1.7f, .035f, 1.7f);
            }
        }

        internal static bool TryPickedMerchant(int target, out Merchant merchant)
        {
            merchant = (Merchant)(-10 - target);
            return merchant >= Merchant.Smith && merchant <= Merchant.Artifacts;
        }

        private void MakeMarket(Arena map)
        {
            var market = Anchor("Торговый ряд");
            var center = map.ShopCenter;
            if (!hasMapArt)
            {
                var canopy = new Rect(center - new Vector2(8.7f, 1.2f), new Vector2(17.4f, 2.4f));
                Box("Общий навес", canopy, 2.35f, .32f, new Color(.61f, .32f, .23f))
                    .transform.SetParent(market.transform, true);
                for (int i = 0; i <= 3; i++)
                {
                    var post = new Rect(center + new Vector2(-8.6f + i * 5.63f, -.84f), new Vector2(.27f, .27f));
                    Box("Опора навеса", post, 0, 2.4f, new Color(.41f, .27f, .16f))
                        .transform.SetParent(market.transform, true);
                }
            }
            for (int index = (int)Merchant.Smith; index <= (int)Merchant.Artifacts; index++)
            {
                var merchant = (Merchant)index;
                var section = Anchor(MatchHud.MerchantName(merchant));
                section.transform.SetParent(market.transform, false);
                section.transform.position = MarketCounter(map, merchant, 0);
                float height = hasMapArt ? 3.8f : 2.6f;
                var pick = PickSurface(section.transform, -10 - index).AddComponent<BoxCollider>();
                pick.size = new Vector3(hasMapArt ? 3.72f : 5.5f, height, hasMapArt ? 3.75f : 2.4f);
                pick.center = new Vector3(0, height / 2, map.FullMap ? 1.02f : -1.02f);
                if (!hasMapArt)
                {
                    var position = new Vector2(section.transform.position.x, center.y);
                    var counter = new Rect(position - new Vector2(2.7f, .78f), new Vector2(5.4f, 1.56f));
                    Box("Прилавок", counter, 0, 1.15f, new Color(.48f, .31f, .20f))
                        .transform.SetParent(section.transform, true);
                }
            }
        }

        internal static Vector3 MarketCounter(Arena map, Merchant section, float height)
        {
            map.TryMerchant(section, out var point);
            point.y = map.ShopCenter.y + (map.FullMap ? -1.48f : .91f);
            return ToWorld(point, height);
        }

        private void SyncWorkers(MatchSimulation match)
        {
            var definition = balance.Worker;
            foreach (var worker in match.Workers)
            {
                if (!workers.TryGetValue(worker.Id, out var item))
                {
                    item = Anchor("Помощник");
                    var visual = Primitive("Visual", PrimitiveType.Cube);
                    visual.transform.SetParent(item.transform, false);
                    visual.transform.localScale = new Vector3(definition.radius * 2, definition.height, definition.radius * 2);
                    visual.transform.localPosition = Vector3.up * (definition.height / 2);
                    var collider = PickSurface(item.transform, worker.Id).AddComponent<BoxCollider>();
                    collider.size = visual.transform.localScale;
                    collider.center = visual.transform.localPosition;
                    workers.Add(worker.Id, item);
                }
                item.SetActive(match.IsWorkerVisible(match.ActiveRole, worker));
                item.transform.position = Surface(worker.Position);
                item.GetComponentInChildren<MeshRenderer>().sharedMaterial = MaterialFor(worker.Repairing
                    ? new Color(.35f, .91f, .55f) : new Color(.74f, .55f, .32f));
            }

            removed.Clear();
            foreach (var item in workers)
                if (match.FindWorker(item.Key) == null)
                {
                    item.Value.SetActive(false);
                    Object.Destroy(item.Value);
                    removed.Add(item.Key);
                }
            foreach (int id in removed) workers.Remove(id);
        }

        public void Preview(Rect area, float height, Placement verdict)
        {
            preview.SetActive(true);
            preview.transform.position = Surface(area.center, height / 2);
            preview.transform.localScale = new Vector3(area.width, height, area.height);
            previewMaterial.SetColor("_BaseColor", verdict == Placement.Allowed
                ? new Color(.32f, 1f, .63f, .42f) : new Color(1f, .27f, .21f, .45f));
        }

        public void HidePreview() => preview.SetActive(false);

        public int Pick(Vector2 screen)
        {
            Physics.SyncTransforms();
            var ray = Camera.ScreenPointToRay(screen);
            return Physics.Raycast(ray, out var hit, 350, 1 << TargetLayer) &&
                hit.collider.TryGetComponent<TargetMarker>(out var marker) ? marker.Id : MatchSimulation.NoTarget;
        }

        public bool GroundPoint(Vector2 screen, out Vector2 ground)
        {
            var ray = Camera.ScreenPointToRay(screen);
            if (map.FullMap)
            {
                var raised = new Plane(Vector3.up, Vector3.up * Arena.PlateauHeight);
                if (raised.Raycast(ray, out float platformDistance))
                {
                    var point = ray.GetPoint(platformDistance);
                    ground = new Vector2(point.x, point.z);
                    if (map.SurfaceHeight(ground) == Arena.PlateauHeight) return true;
                }
            }
            var plane = new Plane(Vector3.up, Vector3.zero);
            if (plane.Raycast(ray, out float distance))
            {
                var point = ray.GetPoint(distance);
                ground = new Vector2(point.x, point.z);
                return true;
            }
            ground = default;
            return false;
        }

        public static Vector3 ToWorld(Vector2 position, float height) => new Vector3(position.x, height, position.y);

        private GameObject MakeHero(Role role, int id, Color color)
        {
            var definition = balance.Hero(role);
            var anchor = Anchor(role.ToString());
            if (role == Role.Troll)
            {
                var prefab = Resources.Load<GameObject>("Characters/Troll/TrollVisual");
                if (prefab != null)
                {
                    var appearance = Object.Instantiate(prefab, anchor.transform, false);
                    appearance.name = "Visual";
                    trollAppearance = appearance.transform;
                    trollAnimator = appearance.GetComponentInChildren<Animator>();
                    return anchor;
                }
            }
            Vector3 center = Vector3.up * (definition.height / 2);
            var elfPrefab = role == Role.Elf ? Resources.Load<GameObject>("Characters/Elf/ElfVisual") : null;
            if (elfPrefab != null)
            {
                var appearance = Object.Instantiate(elfPrefab, anchor.transform, false);
                appearance.name = "Visual";
            }
            else
            {
                var visual = Primitive("Visual", PrimitiveType.Capsule);
                visual.transform.SetParent(anchor.transform, false);
                visual.transform.localPosition = center;
                visual.transform.localScale = new Vector3(2 * definition.radius, definition.height / 2, 2 * definition.radius);
                visual.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(color);
            }
            if (role == Role.Elf)
            {
                var collider = PickSurface(anchor.transform, id).AddComponent<CapsuleCollider>();
                collider.center = center;
                collider.height = definition.height;
                collider.radius = definition.radius;
            }
            return anchor;
        }

        private GameObject MakeBuilding(BuildingState building)
        {
            var area = building.Area;
            var height = building.Definition.height;
            var anchor = Anchor(MatchHud.Name(building.Kind));
            anchor.transform.position = Surface(area.center);
            var visual = Primitive("Visual", PrimitiveType.Cube);
            visual.transform.SetParent(anchor.transform, false);
            visual.transform.localPosition = Vector3.up * (height / 2);
            visual.transform.localScale = new Vector3(area.width, height, area.height);
            var collider = PickSurface(anchor.transform, building.Id).AddComponent<BoxCollider>();
            collider.center = visual.transform.localPosition;
            collider.size = new Vector3(area.width, height, area.height);
            return anchor;
        }

        private GameObject Anchor(string name)
        {
            var item = new GameObject(name);
            item.transform.SetParent(root, false);
            return item;
        }

        private static GameObject PickSurface(Transform parent, int id)
        {
            var collision = new GameObject("Collision");
            collision.transform.SetParent(parent, false);
            collision.layer = TargetLayer;
            collision.AddComponent<TargetMarker>().Id = id;
            return collision;
        }

        private void SyncHero(GameObject visual, HeroState hero, bool visible)
        {
            visual.SetActive(visible);
            visual.transform.position = Surface(hero.Position);
        }

        private void SyncElf(GameObject anchor, ElfAppearance appearance, HeroState hero, MatchSimulation match, bool visible)
        {
            BuildingState work = match.FindBuilding(hero.RepairTarget);
            bool repairing = work != null;
            if (!repairing && hero.Alive)
            {
                foreach (var building in match.Buildings)
                {
                    if (building.OwnerId != hero.Id || building.Ruin || building.Complete(match.Elapsed) ||
                        Arena.Distance(hero.Position, building.Area) > 1.3f) continue;
                    work = building;
                    break;
                }
            }
            var target = work == null ? (Vector2?)null : work.Area.center;
            anchor.transform.position = Surface(hero.Position);
            appearance.Present(anchor, hero, match.Elapsed, match.Result, visible, target, repairing);
        }

        private void SyncTrollAppearance(HeroState hero, double elapsed)
        {
            if (trollAppearance == null) return;
            if (!hero.Alive || !troll.activeSelf)
            {
                previousTrollTime = null;
                if (trollAnimator != null) trollAnimator.SetFloat(TrollSpeed, 0);
                return;
            }

            var travel = hero.Position - previousTrollPosition;
            double step = elapsed - previousTrollTime.GetValueOrDefault(elapsed);
            previousTrollTime = elapsed;
            previousTrollPosition = hero.Position;
            if (step <= 0) return;

            float speed = travel.magnitude / (float)step;
            if (travel.sqrMagnitude > 9f) speed = 0f;
            if (speed > .05f)
                trollAppearance.localRotation = Quaternion.LookRotation(ToWorld(travel, 0));
            if (trollAnimator != null)
                trollAnimator.SetFloat(TrollSpeed, speed, .10f, (float)step);
        }

        private GameObject Box(string name, Rect area, float bottom, float height, Color color)
        {
            var item = Primitive(name, PrimitiveType.Cube);
            item.transform.position = ToWorld(area.center, bottom + height / 2);
            item.transform.localScale = new Vector3(area.width, height, area.height);
            item.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(color);
            return item;
        }

        private GameObject Primitive(string name, PrimitiveType type)
        {
            var item = GameObject.CreatePrimitive(type);
            item.name = name;
            item.transform.SetParent(root, false);
            item.GetComponent<Collider>().enabled = false;
            return item;
        }
        private Material MaterialFor(Color color)
        {
            if (palette.TryGetValue(color, out var material)) return material;
            material = new Material(opaqueMaterial);
            material.SetColor("_BaseColor", color);
            palette.Add(color, material);
            return material;
        }

        private static Color BuildingColor(BuildingKind kind) => kind switch
        {
            BuildingKind.Hall => new Color(.44f, .64f, .70f),
            BuildingKind.Wall => new Color(.62f, .56f, .47f),
            BuildingKind.Mine => new Color(.87f, .65f, .27f),
            BuildingKind.Archer => new Color(.39f, .68f, .48f),
            BuildingKind.Ice => new Color(.34f, .72f, .91f),
            BuildingKind.Academy => new Color(.69f, .54f, .83f),
            BuildingKind.Workshop => new Color(.72f, .47f, .30f),
            _ => new Color(.67f, .44f, .86f)
        };
    }

    internal sealed class TargetMarker : MonoBehaviour
    {
        public int Id;
    }
}
