using UnityEngine;

namespace Vs01
{
    public sealed class Bootstrap : MonoBehaviour
    {
        private void Start() => SceneFlow.Menu();
    }
}

