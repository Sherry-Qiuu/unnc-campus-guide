using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Campus
{
    public class CampusBadminton : MonoBehaviour
    {
        public CampusGuideStory story;
        public Transform court;
        public Transform racket;
        public Transform shuttle;
        public Transform partner;
        public Transform partnerRacket;
        public Transform landingCue;
        public bool IsPlaying { get; private set; }
        public bool Flying { get; private set; }
        public bool WaitingForPlayer => Flying && needsPlayer;
        public Vector3 ShuttlePosition => shuttle.position;
        public int PracticeReturns { get; private set; }
        public string Status => !IsPlaying ? "" : held ? "左手松开后，用右手球拍发球" : !Flying ?
            (story.player.IsVr ? "左侧键托球；左扳机请阿岚发球；左 Y 暂停" : "F：请阿岚发球 · 空格：挥拍 · G：指南") :
            replay ? "自由练习 · 有效回球 " + PracticeReturns : "右手挥拍，保持来回配合";
        private const float Gravity = -4.5f;
        private bool needsPlayer;
        private bool countCrossing;
        private bool held;
        private bool wasGrip;
        private bool wasFeed;
        private bool replay;
        private bool wasPaused;
        private Vector3 velocity;
        private Vector3 previousHead;
        private Vector3 previousLeft;
        private float lastStroke = -10;
        private float nextServe;
        private float swingTime = -10;
        private float partnerSwing = -10;
        private AudioSource sound;
        private AudioClip contactTone;

        private void Awake()
        {
            sound = gameObject.AddComponent<AudioSource>();
            sound.spatialBlend = 0.5f; sound.volume = 0.2f;
            contactTone = AudioClip.Create("Soft racket contact", 2400, 1, 24000, false);
            float[] samples = new float[2400];
            for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Sin(i * 2 * Mathf.PI * 680 / 24000) * (1 - i / 2400f) * 0.3f;
            contactTone.SetData(samples, 0);
            End();
        }

        public void Begin(bool freePractice)
        {
            replay = freePractice; PracticeReturns = 0;
            IsPlaying = true; Flying = false; held = false;
            wasPaused = false;
            story.Progress.currentRally = 0;
            racket.gameObject.SetActive(true); shuttle.gameObject.SetActive(false);
            landingCue.gameObject.SetActive(story.Progress.landingHelp);
            previousHead = RacketHead(); previousLeft = story.player.leftHand.position;
            nextServe = Time.time + 0.3f; lastStroke = -10;
        }

        public void End()
        {
            IsPlaying = false; Flying = false; held = false;
            if (racket) racket.gameObject.SetActive(false);
            if (shuttle) shuttle.gameObject.SetActive(false);
            if (landingCue) landingCue.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!IsPlaying) return;
            if (story.IsOpen || story.player.menu.IsOpen) {wasPaused = true; return;}
            landingCue.gameObject.SetActive(story.Progress.landingHelp);
            PoseRacket();
            Vector3 head = RacketHead();
            if (wasPaused)
            {
                previousHead = head; previousLeft = story.player.leftHand.position;
                wasPaused = false;
            }
            TryStroke(previousHead, head, Time.deltaTime);
            previousHead = head;
            bool grip = story.player.IsVr && story.player.inputActions.FindAction("XRI LeftHand Interaction/Select").IsPressed();
            bool feed = story.player.IsVr && story.player.inputActions.FindAction("XRI LeftHand Interaction/Activate").IsPressed();
            if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame) RequestFeed();
            if (feed && !wasFeed) RequestFeed();
            if (!Flying && grip)
            {
                held = true; shuttle.gameObject.SetActive(true);
                shuttle.position = story.player.leftHand.TransformPoint(new Vector3(0, 0.08f, 0.10f));
            }
            if (held && wasGrip && !grip)
            {
                shuttle.position = story.player.leftHand.TransformPoint(new Vector3(0, 0.08f, 0.10f));
                held = false; Flying = true; needsPlayer = true; countCrossing = false;
                velocity = Vector3.ClampMagnitude((story.player.leftHand.position - previousLeft) / Mathf.Max(Time.deltaTime, 0.005f), 2) * 0.3f + Vector3.up * 1.6f;
            }
            wasGrip = grip; wasFeed = feed; previousLeft = story.player.leftHand.position;
            if (partnerRacket) partnerRacket.localRotation = Quaternion.Euler(20 + Mathf.Sin(Mathf.Clamp01((Time.time - partnerSwing) / 0.28f) * Mathf.PI) * 60, 180, 0);
        }

        private void PoseRacket()
        {
            if (story.player.IsVr)
            {
                racket.SetPositionAndRotation(story.player.rightHand.position, story.player.rightHand.rotation);
            }
            else
            {
                if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) swingTime = Time.time;
                float swing = Mathf.Sin(Mathf.Clamp01((Time.time - swingTime) / 0.24f) * Mathf.PI);
                racket.position = story.player.view.transform.TransformPoint(new Vector3(0.28f, -0.36f + swing * 0.28f, 0.50f));
                racket.rotation = story.player.view.transform.rotation;
            }
        }

        private Vector3 RacketHead() => racket.TransformPoint(new Vector3(0, 0, 0.33f));

        public bool TryStroke(Vector3 previous, Vector3 current, float deltaTime)
        {
            if (!IsPlaying || !Flying || !needsPlayer || story.IsOpen || story.player.menu.IsOpen || Time.time - lastStroke < 0.22f) return false;
            Vector3 motion = current - previous;
            float speed = motion.magnitude / Mathf.Max(0.005f, deltaTime);
            if (speed < 0.25f) return false;
            float t = motion.sqrMagnitude < 0.000001f ? 0 : Mathf.Clamp01(Vector3.Dot(shuttle.position - previous, motion) / motion.sqrMagnitude);
            float radius = story.Progress.assistance ? 0.28f : 0.19f;
            if ((shuttle.position - (previous + motion * t)).sqrMagnitude > radius * radius) return false;
            lastStroke = Time.time;
            Vector3 localVelocity = court.InverseTransformDirection(motion / Mathf.Max(deltaTime, 0.005f));
            Vector3 target = new Vector3(Mathf.Clamp(localVelocity.x * 0.10f, -1.8f, 1.8f), 1.65f, 4.25f);
            float duration = story.Progress.slowMode ? 1.8f : Mathf.Clamp(1.45f - speed * 0.015f, 1.10f, 1.4f);
            Launch(court.TransformPoint(target), duration, false, true);
            sound.PlayOneShot(contactTone);
            var controller = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (controller.isValid) controller.SendHapticImpulse(0, 0.35f, 0.055f);
            story.Feedback("击中 · 让球越过球网", 1);
            return true;
        }

        public void RequestFeed()
        {
            if (!IsPlaying || Flying || held || Time.time < nextServe || story.IsOpen || story.player.menu.IsOpen) return;
            shuttle.gameObject.SetActive(true);
            shuttle.position = court.TransformPoint(new Vector3(0, 1.85f, 3.6f));
            FeedPlayer(false);
        }

        private void FeedPlayer(bool returning)
        {
            Vector3 player = court.InverseTransformPoint(story.player.view.transform.position);
            float height = Mathf.Clamp(player.y - 0.45f, 0.8f, 1.7f);
            Vector3 target = new Vector3(Mathf.Clamp(player.x + 0.28f, -2.1f, 2.1f), height, -4.35f);
            landingCue.position = court.TransformPoint(new Vector3(target.x, 0.04f, target.z));
            Launch(court.TransformPoint(target), story.Progress.slowMode ? 1.9f : 1.45f, true, returning);
            partnerSwing = Time.time;
        }

        private void Launch(Vector3 target, float duration, bool towardPlayer, bool registerReturn)
        {
            Flying = true; needsPlayer = towardPlayer; countCrossing = registerReturn;
            velocity = (target - shuttle.position) / duration - Vector3.up * (Gravity * duration * 0.5f);
        }

        private void FixedUpdate()
        {
            if (!IsPlaying || !Flying || story.IsOpen || story.player.menu.IsOpen) return;
            Vector3 previous = court.InverseTransformPoint(shuttle.position);
            velocity += Vector3.up * Gravity * Time.fixedDeltaTime;
            shuttle.position += velocity * Time.fixedDeltaTime;
            if (velocity.sqrMagnitude > 0.01f) shuttle.rotation = Quaternion.LookRotation(velocity.normalized, Vector3.up);
            Vector3 current = court.InverseTransformPoint(shuttle.position);
            if (previous.z * current.z < 0)
            {
                float crossing = Mathf.InverseLerp(previous.z, current.z, 0);
                float height = Mathf.Lerp(previous.y, current.y, crossing);
                if (height < 1.56f) {Miss(); return;}
                if (countCrossing)
                {
                    countCrossing = false;
                    if (!needsPlayer) PracticeReturns++;
                    story.RecordReturn(!needsPlayer);
                    if (!IsPlaying) return;
                    story.Feedback(replay ? "自由练习 · 有效回球 " + PracticeReturns : story.GoalText(), 1.2f);
                }
            }
            if (!needsPlayer && current.z > 3.25f && current.y > 0.4f && current.y < 3.2f)
            {
                Vector3 partnerTarget = court.TransformPoint(new Vector3(current.x, 0, 4.3f));
                partner.position = Vector3.Lerp(partner.position, partnerTarget, 0.6f);
                FeedPlayer(true);
            }
            if (current.y < 0.10f || Mathf.Abs(current.x) > 3.05f || Mathf.Abs(current.z) > 7.0f) Miss();
        }

        private void Miss()
        {
            Flying = false; held = false; shuttle.gameObject.SetActive(false);
            nextServe = Time.time + 0.55f;
            if (!replay) story.RecordMiss();
            else story.Feedback("自由练习：再来一球。故事进度保持完成。", 2);
        }

        private void OnDestroy()
        {
            if (contactTone) Destroy(contactTone);
        }
    }
}
