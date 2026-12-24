using System;
using UnityEngine;

namespace Campus
{
    [Serializable]
    public class CampusLandmark
    {
        public int id;
        public string zh;
        public string en;
        public float x;
        public float z;
    }

    [Serializable]
    public class CampusPolygon
    {
        public Vector2[] points;
    }

    public class CampusWorldData : ScriptableObject
    {
        public float width = 732.5f;
        public float depth = 798.2f;
        public Vector3 spawn;
        public Texture2D map;
        public Texture2D waterMask;
        public CampusLandmark[] landmarks;
        public CampusPolygon[] bridges;

        public bool IsDryOrBridge(Vector3 position)
        {
            foreach (CampusPolygon bridge in bridges)
                if (Contains(new Vector2(position.x, position.z), bridge.points)) return true;
            float sourceX = -position.x;
            if (Mathf.Abs(sourceX) > width * 0.5f || Mathf.Abs(position.z) > depth * 0.5f)
                return true;
            if (!waterMask) return true;
            float u = (sourceX + width * 0.5f) / width;
            float v = 1f - (position.z + depth * 0.5f) / depth;
            return waterMask.GetPixelBilinear(u, v).r < 0.28f;
        }

        public static bool Contains(Vector2 point, Vector2[] polygon)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                Vector2 a = polygon[i], b = polygon[j];
                if ((a.y > point.y) != (b.y > point.y) &&
                    point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }
    }
}
