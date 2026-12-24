using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Campus
{
    /// <summary>
    /// Points at props: the right controller ray with trigger (use) and grip (drag) in VR,
    /// or the mouse with left click (use / drag) and the scroll wheel (turn) on desktop. E or right A also uses.
    /// </summary>
    public class CampusInteractor : MonoBehaviour
    {
        public CampusPlayer player;
        public float reach = 4.5f;
        public CampusInteractable Hovered { get; private set; }
        public CampusInteractable Dragging { get; private set; }
        public string HoverText => Dragging ? "正在移动：" + Dragging.label + (player.IsVr ? "（松开握持键放下）" : "（松开左键放下，滚轮旋转）") :
            Hovered ? Hovered.label + (player.IsVr ? "：扳机使用" + (Hovered.draggable ? "，按住握持键移动" : "") : "：左键或 E 使用" + (Hovered.draggable ? "，按住左键拖动" : "")) : "";
        private InputAction trigger, grip;
        private Vector3 lastHandLocal;
        private float lastHandYaw;
        private Vector3 lastMouse;
        private LineRenderer line;

        private void Start()
        {
            // Reuse the project's XRI bindings so Quest controllers map the same way as the rest of the game.
            trigger = player.inputActions.FindAction("XRI RightHand Interaction/Activate", true);
            grip = player.inputActions.FindAction("XRI RightHand Interaction/Select", true);
            trigger.Enable(); grip.Enable();
        }

        public bool Blocked => !player || player.IsInterfaceOpen || (player.guide && player.guide.MovementLocked);

        /// <summary>Uses the hovered prop. Returns false when nothing usable is under the pointer.</summary>
        public bool UseHovered()
        {
            if (!Hovered || !Hovered.Available || Hovered.onUse == null) return false;
            Hovered.onUse(); return true;
        }

        private void Update()
        {
            if (Blocked || trigger == null) {EndDrag(); Hovered = null; SetLine(false); return;}
            Ray ray = player.IsVr ? new Ray(player.rightHand.position, player.rightHand.forward) :
                Mouse.current != null ? player.view.ScreenPointToRay(Mouse.current.position.ReadValue()) :
                new Ray(player.view.transform.position, player.view.transform.forward);
            if (!Dragging) Hovered = Pick(ray);
            if (player.IsVr) UpdateVr(ray); else UpdateDesktop();
        }

        private CampusInteractable Pick(Ray ray)
        {
            RaycastHit[] hits = Physics.RaycastAll(ray, reach, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                CampusInteractable item = hit.collider.GetComponentInParent<CampusInteractable>();
                if (item && item.Available) return item;
                if (!hit.collider.isTrigger) return null;
            }
            return null;
        }

        private void UpdateVr(Ray ray)
        {
            SetLine(Hovered || Dragging, ray);
            if (trigger.WasPressedThisFrame() && !Dragging) UseHovered();
            Transform parent = (Dragging ? Dragging : Hovered) ? (Dragging ? Dragging : Hovered).transform.parent : null;
            if (grip.WasPressedThisFrame() && Hovered && Hovered.draggable && parent)
            {
                Dragging = Hovered;
                lastHandLocal = parent.InverseTransformPoint(player.rightHand.position);
                lastHandYaw = player.rightHand.eulerAngles.y;
            }
            if (Dragging && grip.IsPressed())
            {
                Vector3 local = Dragging.transform.parent.InverseTransformPoint(player.rightHand.position);
                float yaw = player.rightHand.eulerAngles.y;
                Dragging.onDrag?.Invoke(new Vector2(local.x - lastHandLocal.x, local.z - lastHandLocal.z), Mathf.DeltaAngle(lastHandYaw, yaw));
                lastHandLocal = local; lastHandYaw = yaw;
            }
            else if (Dragging) EndDrag();
        }

        private void UpdateDesktop()
        {
            if (Mouse.current == null) return;
            if (Mouse.current.rightButton.isPressed) {EndDrag(); return;}
            Vector3 mouse = Mouse.current.position.ReadValue();
            if (Mouse.current.leftButton.wasPressedThisFrame && Hovered)
            {
                if (Hovered.draggable) {Dragging = Hovered; lastMouse = mouse;}
                else UseHovered();
            }
            if (Dragging && Mouse.current.leftButton.isPressed)
            {
                Vector3 delta = mouse - lastMouse; lastMouse = mouse;
                float scroll = Mouse.current.scroll.ReadValue().y;
                float turn = Mathf.Sign(scroll) * (Mathf.Abs(scroll) > 0.01f ? 6f : 0f);
                if (Keyboard.current != null) turn += (Keyboard.current.eKey.isPressed ? 60f : 0) * Time.deltaTime - (Keyboard.current.qKey.isPressed ? 60f : 0) * Time.deltaTime;
                // Convert screen motion into the prop's parent plane using the camera's right and forward axes.
                Transform parent = Dragging.transform.parent;
                Vector3 right = parent.InverseTransformDirection(player.view.transform.right);
                Vector3 forward = parent.InverseTransformDirection(Vector3.ProjectOnPlane(player.view.transform.forward, Vector3.up).normalized);
                Vector3 shift = (right * delta.x + forward * delta.y) * 0.0012f;
                Dragging.onDrag?.Invoke(new Vector2(shift.x, shift.z), turn);
            }
            else if (Dragging) EndDrag();
        }

        private void EndDrag()
        {
            if (!Dragging) return;
            CampusInteractable released = Dragging; Dragging = null;
            released.onRelease?.Invoke();
        }

        private void SetLine(bool visible, Ray ray = default)
        {
            if (!line)
            {
                if (!visible) return;
                GameObject obj = new GameObject("Prop pointer");
                obj.transform.SetParent(transform, false);
                line = obj.AddComponent<LineRenderer>();
                line.material = player.teleportMaterial ? new Material(player.teleportMaterial) : null;
                line.startWidth = 0.006f; line.endWidth = 0.012f; line.positionCount = 2;
            }
            line.enabled = visible;
            if (!visible) return;
            Transform target = Dragging ? Dragging.transform : Hovered ? Hovered.transform : null;
            line.SetPosition(0, ray.origin);
            line.SetPosition(1, target ? target.position : ray.origin + ray.direction * 2);
        }
    }
}
