using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Campus
{
    /// <summary>A prop the player can use or drag. Handlers are attached at runtime by the chapter that owns it.</summary>
    public class CampusInteractable : MonoBehaviour
    {
        public string label;
        public bool draggable;
        public Action onUse;
        /// <summary>Drag in the prop's parent space: x/z shift in metres and yaw change in degrees.</summary>
        public Action<Vector2, float> onDrag;
        public Action onRelease;
        public Func<bool> available;
        public bool Available => isActiveAndEnabled && (available == null || available());
    }
}
