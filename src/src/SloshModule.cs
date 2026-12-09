using System;
using System.Collections.Generic;
using UnityEngine;

namespace BTWinfo.KDS
{
    /// <summary>
    /// Yakit calkalanmasi: kismen dolu LiquidFuel/Oxidizer tanklari icin tank-yerel duzlemde
    /// sonumlu harmonik osilator (esdeger sarkac):
    ///     s'' = -w^2 s - 2 zeta w s' - a_lat        w^2 = 1.841 * g_eff / R
    /// a_lat : tank konumundaki lateral "hissedilen" ivme (CoM ivmesi + alpha x d + w x (w x d))
    /// g_eff : tank ekseni boyunca ivme (itki), minimum 0.1 m/s^2 (yuzey gerilimi rejimi)
    /// Tanka etkiyen duzeltme kuvveti (rigid modele gore fazlalik):  F = -m_slosh * s''
    /// Kuvvet tank merkezine uygulandigi icin CoM'dan ofsetli tanklarda dogal olarak tork uretir ve
    /// rigid govdenin kutle merkezi dinamik olarak kayar.
    /// </summary>
    public sealed class SloshModule
    {
        sealed class Tank
        {
            public double sx, sz, vx, vz;
            public int lastFrame;
        }

        const string LF = "LiquidFuel";
        const string OX = "Oxidizer";
        const double MobileFraction = 0.6;

        readonly Dictionary<int, Tank> tanks = new Dictionary<int, Tank>();
        readonly List<int> stale = new List<int>();

        Guid lastVessel;
        bool hasPrev;
        int warmup;
        int frame;
        Vector3d prevVel, prevOmega, aFilt, alphaFilt;

        public int ActiveTanks;
        public double TotalSloshMass;       // ton
        public double MaxOffsetRatio;       // |s| / R (0..0.8)
        public double SensedAccel;          // kendi hesabimiz (m/s^2)
        public double VesselAccel;          // vessel.acceleration buyuklugu (m/s^2)

        public void Reset()
        {
            tanks.Clear();
            hasPrev = false;
            warmup = 0;
            aFilt = VecUtil.Zero();
            alphaFilt = VecUtil.Zero();
            ActiveTanks = 0; TotalSloshMass = 0; MaxOffsetRatio = 0;
        }

        public void Step(Vessel v, bool apply, double strength, double zeta, bool useVesselAcc, float dt)
        {
            ActiveTanks = 0; TotalSloshMass = 0; MaxOffsetRatio = 0;

            Part root = v.rootPart;
            CelestialBody body = v.mainBody;
            if (root == null || root.rb == null || body == null || dt <= 0f) return;

            Vector3d vel = v.obt_velocity;
            Vector3d omega = VecUtil.D(root.rb.angularVelocity);
            Vector3d com = v.CoMD;

            if (!hasPrev || v.id != lastVessel)
            {
                tanks.Clear();
                lastVessel = v.id;
                prevVel = vel;
                prevOmega = omega;
                aFilt = VecUtil.Zero();
                alphaFilt = VecUtil.Zero();
                hasPrev = true;
                warmup = 3;
                return;
            }

            // --- Hissedilen (proper) ivme: eylemsizlik ivmesi - yercekimi ---
            double invDt = 1.0 / dt;
            Vector3d aCoord = (vel - prevVel) * invDt;
            Vector3d r = com - body.position;
            double dist = Math.Max(r.magnitude, 1.0);
            Vector3d gVec = r * (-body.gravParameter / (dist * dist * dist));
            Vector3d aProper = aCoord - gVec;
            Vector3d alphaRaw = (omega - prevOmega) * invDt;

            prevVel = vel;
            prevOmega = omega;

            aFilt = aFilt + (aProper - aFilt) * 0.4;
            alphaFilt = alphaFilt + (alphaRaw - alphaFilt) * 0.4;

            if (warmup > 0) { warmup--; return; }

            Vector3d aVessel = v.acceleration;
            VesselAccel = aVessel.magnitude;
            SensedAccel = aFilt.magnitude;

            if (!apply) return;

            Vector3d aBase = VecUtil.ClampMag(useVesselAcc ? aVessel : aFilt, 200.0);
            Vector3d alpha = VecUtil.ClampMag(alphaFilt, 20.0);

            frame++;
            double wMax = 1.5 / dt;

            List<Part> parts = v.parts;
            for (int i = 0; i < parts.Count; i++)
            {
                Part p = parts[i];
                Rigidbody rb = p.rb;
                if (rb == null || rb.isKinematic) continue;

                // --- Tank tespiti ---
                double amt = 0.0, max = 0.0, liquidMass = 0.0;
                foreach (PartResource res in p.Resources)
                {
                    string n = res.resourceName;
                    if (n == LF || n == OX)
                    {
                        amt += res.amount;
                        max += res.maxAmount;
                        liquidMass += res.amount * res.info.density;
                    }
                }
                if (max < 0.001) continue;
                double fill = amt / max;
                if (fill <= 0.03 || fill >= 0.97) continue;   // bos veya tam dolu: serbest yuzey yok

                Bounds b;
                if (!PartGeometry.TryGetBounds(p, out b)) continue;

                int id = p.GetInstanceID();
                Tank st;
                if (!tanks.TryGetValue(id, out st))
                {
                    st = new Tank();
                    tanks[id] = st;
                }
                st.lastFrame = frame;

                double R = Math.Max(0.15, 0.5 * Math.Min(b.size.x, Math.Min(b.size.y, b.size.z)));
                double mSlosh = liquidMass * MobileFraction * 4.0 * fill * (1.0 - fill);

                // --- Tank konumundaki hissedilen ivme (dondurme terimleri dahil) ---
                Vector3d d = VecUtil.D(rb.worldCenterOfMass) - com;
                Vector3d aTank = aBase + Vector3d.Cross(alpha, d) + Vector3d.Cross(omega, Vector3d.Cross(omega, d));
                Vector3 aLoc = p.transform.InverseTransformDirection(VecUtil.F(aTank));

                double gEff = Math.Max(Math.Abs(aLoc.y), 0.1);
                double w = Math.Min(Math.Sqrt(1.841 * gEff / R), wMax);
                double c = 2.0 * zeta * w;

                double ax = -w * w * st.sx - c * st.vx - aLoc.x;
                double az = -w * w * st.sz - c * st.vz - aLoc.z;

                st.vx += ax * dt;
                st.vz += az * dt;
                st.sx += st.vx * dt;
                st.sz += st.vz * dt;

                // Tank duvari (yari esnek olmayan carpisma)
                double sMax = 0.8 * R;
                double sm = Math.Sqrt(st.sx * st.sx + st.sz * st.sz);
                if (sm > sMax)
                {
                    double k = sMax / sm;
                    st.sx *= k; st.sz *= k;
                    double nx = st.sx / sMax, nz = st.sz / sMax;
                    double vn = st.vx * nx + st.vz * nz;
                    if (vn > 0.0) { st.vx -= vn * nx; st.vz -= vn * nz; }
                    sm = sMax;
                }

                ActiveTanks++;
                TotalSloshMass += mSlosh;
                MaxOffsetRatio = Math.Max(MaxOffsetRatio, sm / R);

                // --- Gemiye geri tepme kuvveti: F = -m_s * s'' ---
                Vector3 fLocal = new Vector3((float)(-mSlosh * ax * strength), 0f, (float)(-mSlosh * az * strength));
                Vector3 fWorld = p.transform.TransformDirection(fLocal);
                float fMax = (float)(mSlosh * 60.0 * Math.Max(strength, 1.0));
                if (fWorld.magnitude > fMax) fWorld = fWorld.normalized * fMax;

                rb.AddForceAtPosition(fWorld, rb.worldCenterOfMass, ForceMode.Force);
            }

            // Artik tank durumlarini temizle
            if (tanks.Count > ActiveTanks)
            {
                stale.Clear();
                foreach (KeyValuePair<int, Tank> kv in tanks)
                    if (kv.Value.lastFrame != frame) stale.Add(kv.Key);
                for (int i = 0; i < stale.Count; i++) tanks.Remove(stale[i]);
            }
        }
    }
}
