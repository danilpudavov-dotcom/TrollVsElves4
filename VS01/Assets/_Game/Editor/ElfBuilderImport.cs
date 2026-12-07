using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Vs01
{
    public static class ElfBuilderImport
    {
        private const string Art = "Assets/_Game/Art/Characters/Elf";
        private const string ResourcesFolder = "Assets/_Game/Resources/Characters/Elf";
        private static readonly string[] Motions = {
            "Idle", "Walk", "Run", "Build", "Repair", "Dash", "Hit", "Death", "Respawn", "Victory", "Defeat"
        };

        [MenuItem("Troll vs Elves/Import Elf Builder")]
        public static void Import()
        {
            const string modelPath = Art + "/Elf_Default.fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.optimizeGameObjects = false;
            importer.preserveHierarchy = true;
            importer.importAnimation = false;
            importer.importCameras = importer.importLights = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.SaveAndReimport();

            var all = AssetDatabase.LoadAllAssetsAtPath(modelPath);
            if (!all.OfType<Avatar>().Any(item => item.isHuman && item.isValid))
                throw new InvalidOperationException("The elf FBX has no valid Humanoid avatar.");
            var controller = ConfigureAnimations();

            var hammerModel = AssetDatabase.LoadAssetAtPath<GameObject>(Art + "/Elf_Hammer.fbx");
            var elfModel = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            var root = new GameObject("ElfVisual");
            try
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab(elfModel, root.transform);
                var animator = body.GetComponent<Animator>();
                // This cast uses the authored finger and grip curves on its original proportions.
                // The imported Humanoid avatar stays available for future retargeting.
                animator.avatar = null;
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var outfit = Surface("Elf_Surface", "Elf_BaseColor.jpg", .23f);
                var renderers = body.GetComponentsInChildren<SkinnedMeshRenderer>();
                var group = root.AddComponent<LODGroup>();
                var lods = new LOD[3];
                for (int i = 0; i < lods.Length; i++)
                {
                    var level = renderers.Where(renderer => renderer.name.EndsWith("LOD" + i, StringComparison.Ordinal)).ToArray();
                    if (level.Length == 0) throw new InvalidOperationException($"Elf has no LOD{i} renderer.");
                    foreach (var renderer in level) renderer.sharedMaterial = outfit;
                    lods[i] = new LOD(i == 0 ? .095f : i == 1 ? .033f : 0f, level);
                }
                group.SetLODs(lods);
                group.RecalculateBounds();

                var socket = body.GetComponentsInChildren<Transform>().Single(item => item.name == "HammerGrip");
                var hammer = (GameObject)PrefabUtility.InstantiatePrefab(hammerModel, root.transform);
                hammer.transform.SetParent(socket, true);
                hammer.transform.localPosition = Vector3.zero;
                hammer.transform.localRotation = Quaternion.identity;
                hammer.name = "Hammer";
                var hammerSurface = Surface("Hammer_Surface", "Hammer_BaseColor.jpg", .24f);
                foreach (var renderer in hammer.GetComponentsInChildren<MeshRenderer>())
                    renderer.sharedMaterial = hammerSurface;
                hammer.SetActive(false);

                var appearance = new SerializedObject(root.AddComponent<ElfAppearance>());
                appearance.FindProperty("animator").objectReferenceValue = animator;
                appearance.FindProperty("hammer").objectReferenceValue = hammer;
                var targets = appearance.FindProperty("outfits");
                targets.arraySize = renderers.Length;
                for (int i = 0; i < renderers.Length; i++)
                    targets.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
                var textures = appearance.FindProperty("teamColors");
                textures.arraySize = 5;
                for (int i = 0; i < 5; i++)
                    textures.GetArrayElementAtIndex(i).objectReferenceValue =
                        AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Elf_Team_{i + 1}.png") ?? outfit.mainTexture;
                appearance.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, ResourcesFolder + "/ElfVisual.prefab");
            }
            finally { Object.DestroyImmediate(root); }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Troll vs Elves/Import Elf Animations")]
        public static void ImportAnimations()
        {
            ConfigureAnimations();
            AssetDatabase.SaveAssets();
        }

        private static AnimatorController ConfigureAnimations()
        {
            const string motionPath = Art + "/Elf_Motion.fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(motionPath);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.preserveHierarchy = true;
            importer.SaveAndReimport();
            var clips = importer.defaultClipAnimations;
            foreach (var clip in clips)
            {
                clip.name = clip.name.Split('|').Last();
                clip.loopTime = clip.name is "Idle" or "Walk" or "Run" or "Build" or "Repair";
                clip.loopPose = clip.loopTime;
                clip.lockRootRotation = clip.lockRootHeightY = clip.lockRootPositionXZ = true;
                clip.keepOriginalOrientation = clip.keepOriginalPositionY = clip.keepOriginalPositionXZ = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();

            var importedClips = AssetDatabase.LoadAllAssetsAtPath(motionPath).OfType<AnimationClip>()
                .Where(clip => Motions.Contains(clip.name)).ToDictionary(clip => clip.name);
            if (importedClips.Count != Motions.Length)
                throw new InvalidOperationException("Missing elf clips: " + string.Join(", ", Motions.Except(importedClips.Keys)));

            string path = Art + "/ElfBuilder.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path)
                ?? AnimatorController.CreateAnimatorControllerAtPath(path);
            var machine = controller.layers[0].stateMachine;
            foreach (string motion in Motions)
            {
                var state = machine.states.Select(item => item.state).SingleOrDefault(item => item.name == motion)
                    ?? machine.AddState(motion);
                state.motion = importedClips[motion];
                if (motion == "Idle") machine.defaultState = state;
                EditorUtility.SetDirty(state);
            }
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static Material Surface(string name, string texture, float smoothness)
        {
            string path = $"{Art}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            var map = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/{texture}");
            if (map == null) throw new InvalidOperationException($"Missing color atlas: {texture}");
            material.SetTexture("_BaseMap", map);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
