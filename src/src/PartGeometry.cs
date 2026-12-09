using System.Collections.Generic;
using UnityEngine;

namespace BTWinfo.KDS
{
    /// <summary>
    /// Parcalarin collider'larindan dunya-hizali AABB uretir (rüzgar alani ve tank boyutu icin).
    /// Collider listesi onbellege alinir; gemi degisince / parca sayisi degisince Clear() cagrilir.
    /// </summary>
    public static class PartGeometry
    {
        static readonly Dictionary<int, Collider[]> cache = new Dictionary<int, Collider[]>();
        static readonly List<Collider> tmp = new List<Collider>();

        public static void Clear()
        {
            cache.Clear();
        }

        public static bool TryGetBounds(Part p, out Bounds bounds)
        {
            bounds = new Bounds();
            if (p == null) return false;

            int id = p.GetInstanceID();
            Collider[] cols;
            if (!cache.TryGetValue(id, out cols))
            {
                Collider[] all = p.GetComponentsInChildren<Collider>();
                tmp.Clear();
                for (int i = 0; i < all.Length; i++)
                {
                    Collider c = all[i];
                    if (c == null || c.isTrigger) continue;
                    if (c is WheelCollider) continue;
                    tmp.Add(c);
                }
                cols = tmp.ToArray();
                cache[id] = cols;
            }

            bool has = false;
            for (int i = 0; i < cols.Length; i++)
            {
                Collider c = cols[i];
                if (c == null || !c.enabled) continue;
                Bounds cb = c.bounds;
                if (!has) { bounds = cb; has = true; }
                else bounds.Encapsulate(cb);
            }
            return has;
        }
    }
}
