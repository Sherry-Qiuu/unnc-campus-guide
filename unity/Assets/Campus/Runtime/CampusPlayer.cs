using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit;
using InputDevice = UnityEngine.XR.InputDevice;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace Campus
{
    public class CampusPlayer : MonoBehaviour
    {
        public CampusWorldData world;
        public XROrigin origin;
        public Camera view;
        public Transform leftHand;
        public Transform rightHand;
        public CampusMenu menu;
        public CampusGuideStory guide;
        public bool IsInterfaceOpen => menu.IsOpen || (guide && guide.IsOpen);
        public LayerMask groundMask;
        public Material teleportMaterial;
        public XRInteractorLineVisual uiLine;
        public InputActionAsset inputActions;
        public GameObject editorSimulator;
        public bool simulateVr;
        public bool smoothMovement;
        public float speed = 2.1f;
        public bool IsVr => XRSettings.isDeviceActive || simulateVr;

        private CharacterController body;
        private LineRenderer ray;
        private Transform destination;
        private bool wasAiming;
        private bool validDestination;
        private Vector3 landing;
        private bool turnReleased = true;
        private bool mapReleased = true;
        private bool menuReleased = true;
        private float yaw;
        private float pitch;
        private UnityEngine.InputSystem.XR.TrackedPoseDriver headPose;
        private InputAction mapAction;
        private InputAction menuAction;

        private void Awake()
        {
            Application.targetFrameRate = 72;
            body = GetComponent<CharacterController>();
            headPose = view.GetComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            mapAction = new InputAction("CampusMap", InputActionType.Button, "<XRController>{LeftHand}/primaryButton");
            menuAction = new InputAction("CampusMenu", InputActionType.Button, "<XRController>{LeftHand}/secondaryButton");
            mapAction.Enable();
            menuAction.Enable();
            ray = rightHand.GetComponent<LineRenderer>();
            if (!ray) ray = rightHand.gameObject.AddComponent<LineRenderer>();
            ray.material = new Material(teleportMaterial);
            ray.startWidth = 0.009f;
            ray.endWidth = 0.018f;
            ray.positionCount = 2;
            ray.enabled = false;
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "Teleport landing marker";
            Destroy(marker.GetComponent<Collider>());
            marker.transform.localScale = new Vector3(0.45f, 0.012f, 0.45f);
            marker.GetComponent<Renderer>().material = ray.material;
            destination = marker.transform;
            marker.SetActive(false);
            ResetSpawn();
        }

        private IEnumerator Start()
        {
            yield return null;
            List<XRInputSubsystem> systems = new List<XRInputSubsystem>();
            SubsystemManager.GetInstances(systems);
            foreach (XRInputSubsystem system in systems)
                system.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            if (!IsVr) view.transform.localPosition = Vector3.up * 1.7f;
        }

        private void Update()
        {
            // Untracked XR input must not overwrite the desktop view before rendering.
            if (headPose) headPose.enabled = IsVr;
            body.height = Mathf.Clamp(view.transform.localPosition.y, 1.1f, 2.2f);
            body.center = new Vector3(view.transform.localPosition.x, body.height * 0.5f + 0.04f,
                view.transform.localPosition.z);
            if (Keyboard.current != null)
            {
                if (Keyboard.current.mKey.wasPressedThisFrame) {if (guide) guide.Close(); menu.ToggleMap();}
                if (Keyboard.current.escapeKey.wasPressedThisFrame)
                {
                    if (guide && guide.IsOpen) guide.Close(); else menu.ToggleMenu();
                }
                if (Keyboard.current.rKey.wasPressedThisFrame) ResetSpawn();
#if UNITY_EDITOR
                if (Keyboard.current.f2Key.wasPressedThisFrame && editorSimulator)
                {
                    simulateVr = !simulateVr;
                    editorSimulator.SetActive(simulateVr);
                    leftHand.gameObject.SetActive(simulateVr);
                    rightHand.gameObject.SetActive(simulateVr);
                    if (!simulateVr) view.transform.localPosition = Vector3.up * 1.7f;
                }
#endif
            }
            if (IsVr) UpdateVr(); else UpdateDesktop();
            if (transform.position.y < -4f) ResetSpawn();
        }

        private void UpdateVr()
        {
            leftHand.gameObject.SetActive(true);
            rightHand.gameObject.SetActive(true);
            if (uiLine) uiLine.enabled = IsInterfaceOpen;
            bool mapButton = mapAction.IsPressed();
            bool menuButton = menuAction.IsPressed();
            if (mapButton && mapReleased) {if (guide) guide.Close(); menu.ToggleMap();}
            if (menuButton && menuReleased)
            {
                if (guide && guide.IsOpen) guide.Close(); else menu.ToggleMenu();
            }
            mapReleased = !mapButton;
            menuReleased = !menuButton;
            if (IsInterfaceOpen) { FinishAim(false); return; }
            if (guide && guide.MovementLocked) {ApplyGravity(); return;}
            Vector2 move = inputActions.FindAction("XRI LeftHand Locomotion/Move").ReadValue<Vector2>();
            Vector2 turn = inputActions.FindAction("XRI RightHand Locomotion/Move").ReadValue<Vector2>();
            if (smoothMovement) Walk(move);
            if (Mathf.Abs(turn.x) < 0.35f) turnReleased = true;
            if (Mathf.Abs(turn.x) > 0.7f && turnReleased && turn.y < 0.5f)
            {
                origin.RotateAroundCameraUsingOriginUp(Mathf.Sign(turn.x) * 30f);
                turnReleased = false;
            }
            bool aiming = turn.y > 0.65f;
            if (aiming) Aim(rightHand.position, rightHand.forward);
            if (!aiming && wasAiming) FinishAim(true);
            wasAiming = aiming;
            ApplyGravity();
        }

        private void UpdateDesktop()
        {
            leftHand.gameObject.SetActive(false);
            rightHand.gameObject.SetActive(false);
            if (IsInterfaceOpen) return;
            bool movementLocked = guide && guide.MovementLocked;
            Keyboard keys = Keyboard.current;
            if (keys == null) return;
            Vector2 move = new Vector2((keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0),
                (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0));
            if (!movementLocked) Walk(move);
            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                yaw += delta.x * 0.12f;
                pitch = Mathf.Clamp(pitch - delta.y * 0.12f, -75f, 75f);
                transform.rotation = Quaternion.Euler(0, yaw, 0);
                view.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            }
            if (!movementLocked && mouse != null && mouse.middleButton.wasPressedThisFrame)
            {
                Aim(view.transform.position, view.transform.forward);
                FinishAim(true);
            }
            ApplyGravity();
        }

        private void Walk(Vector2 input)
        {
            Vector3 forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 motion = (forward * input.y + right * input.x);
            Vector3 old = transform.position;
            body.Move(Vector3.ClampMagnitude(motion, 1) * speed * Time.deltaTime);
            if (!world.IsDryOrBridge(transform.position)) MoveRoot(old);
        }

        private void ApplyGravity()
        {
            body.Move(Vector3.down * 4f * Time.deltaTime);
        }

        private void Aim(Vector3 start, Vector3 direction)
        {
            validDestination = false;
            Vector3 end = start + direction * 25f;
            // Stop at the nearest surface, including walls, before validating the ground.
            if (Physics.Raycast(start, direction, out RaycastHit hit, 25f, ~0, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                if (((1 << hit.collider.gameObject.layer) & groundMask.value) != 0 &&
                    hit.normal.y > 0.75f && world.IsDryOrBridge(hit.point) &&
                    !Physics.CheckCapsule(hit.point + Vector3.up * 0.3f,
                        hit.point + Vector3.up * 1.6f, 0.2f, 1 << 9, QueryTriggerInteraction.Ignore))
                {
                    validDestination = true;
                    landing = hit.point + Vector3.up * 0.06f;
                }
            }
            ray.enabled = true;
            ray.SetPosition(0, start);
            ray.SetPosition(1, end);
            ray.material.color = validDestination ? new Color(0.25f, 0.85f, 0.65f) : new Color(0.9f, 0.35f, 0.22f);
            destination.gameObject.SetActive(validDestination);
            if (validDestination) destination.position = landing;
        }

        private void FinishAim(bool move)
        {
            if (move && validDestination)
            {
                Vector3 offset = Vector3.ProjectOnPlane(view.transform.position - transform.position, Vector3.up);
                MoveRoot(landing - offset);
            }
            ray.enabled = false;
            destination.gameObject.SetActive(false);
            validDestination = false;
            wasAiming = false;
        }

        private void MoveRoot(Vector3 position)
        {
            body.enabled = false;
            transform.position = position;
            body.enabled = true;
        }

        public void ResetSpawn()
        {
            if (guide) guide.LeaveCourt();
            MoveRoot(world.spawn);
            yaw = 90f;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            pitch = 0;
        }

        public void MoveTo(Vector3 groundPoint, float heading)
        {
            if (!IsVr) view.transform.localRotation = Quaternion.identity;
            origin.RotateAroundCameraUsingOriginUp(Mathf.DeltaAngle(view.transform.eulerAngles.y, heading));
            Vector3 offset = Vector3.ProjectOnPlane(view.transform.position - transform.position, Vector3.up);
            MoveRoot(groundPoint - offset);
            yaw = transform.eulerAngles.y;
            pitch = 0;
        }

        public void Recenter()
        {
            List<XRInputSubsystem> systems = new List<XRInputSubsystem>();
            SubsystemManager.GetInstances(systems);
            foreach (XRInputSubsystem system in systems) system.TryRecenter();
            origin.RotateAroundCameraUsingOriginUp(-view.transform.eulerAngles.y + 90f);
        }

        private void OnDestroy()
        {
            mapAction?.Dispose();
            menuAction?.Dispose();
        }
    }
}
