using System;
using System.Collections.Generic;
using UnityEngine;

namespace Vs01
{
    public sealed class MapEnvironmentKit : ScriptableObject
    {
        [Serializable]
        public sealed class Model
        {
            public string id;
            public Mesh[] levels;
            public Material[] materials;
        }

        public Material atlas;
        public Material ground;
        public Material terrain;
        public Material turfVerge;
        public Material water;
        public Material flame;
        public Mesh flameCard;
        public GameObject northRuinStyleSample;
        public Model[] models = Array.Empty<Model>();
        public Model[] referenceModels = Array.Empty<Model>();

        internal bool HasRefinedEnvironment => ground != null &&
            Array.Exists(models, model => model.id == "cliff_shelf") &&
            Array.Exists(models, model => model.id == "meadow_grass") &&
            Array.Exists(models, model => model.id == "oak_spread") &&
            Array.Exists(models, model => model.id == "scree_shoulder") &&
            Array.Exists(models, model => model.id == "rock_blunt_slab") &&
            Array.Exists(models, model => model.id == "ruin_gate");

        internal Dictionary<string, Model> Index()
        {
            var index = new Dictionary<string, Model>(models.Length, StringComparer.Ordinal);
            foreach (var model in models)
                index.Add(model.id, model);
            return index;
        }
    }
}
