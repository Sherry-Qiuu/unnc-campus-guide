using UnityEngine;

namespace Campus
{
    public class CampusVisibility : MonoBehaviour
    {
        public float maximumDistance = 220f;
        public Bounds bounds;
        private Renderer[] renderers;
        private float nextCheck;

        private void Awake()
        {
            renderers = GetComponentsInChildren<Renderer>();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextCheck || !Camera.main) return;
            nextCheck = Time.unscaledTime + 0.35f;
            bool visible = bounds.SqrDistance(Camera.main.transform.position) < maximumDistance * maximumDistance;
            foreach (Renderer item in renderers) item.enabled = visible;
        }
    }
}
