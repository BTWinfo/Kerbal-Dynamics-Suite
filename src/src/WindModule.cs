using System;
using System.Collections.Generic;
using UnityEngine;

namespace BTWinfo.KDS
{
    /// <summary>
    /// Dinamik ruzgar + turbulans.
    ///  - Ortalama ruzgar: yuksekliğe bagli profil (yer sürtünmesi + jet stream) + yavas Perlin degisimi + yön kaymasi
    ///  - Turbulans: parca konumuna ve zamana bagli 3 kanalli Perlin gurultusu, nadir "ani ruzgar (gust)" zarfi
    ///  - Kuvvet: her parcaya, stok surtunmeye EK olarak, ruzgarli ve ruzgarsiz govde hizina gore
    ///    hesaplanan drag farki (dF = Drag(v - wind) - Drag(v)) uygulanir. Uygulama noktasi parca
    ///    collider AABB merkezi (basinc merkezi yaklasimi) oldugu icin dogal bir weathercock torku olusur.
    /// </summary>
    public sealed class WindModule
    {
        const double Cd = 0.6;            // sabit surtunme katsayisi
        const double AreaFactor = 0.45;   // AABB alanini gercek kesite yaklastiran katsayi (oklüzyon + yuvarlak govde)
        const double MaxAccelG = 30.0;    // parca basina kuvvet siniri (g)

        public double MeanSpeed;          // m/s
        public double TurbAmp;            // m/s
        public double Gust;               // 0..1
        public double HeadingEff;         // derece
        public double NetForceKN;         // toplam ek kuvvet buyuklugu (kN)

        Guid seedVessel;
        readonly float[] s = new float[12];
        double simTime;

        void Reseed(Vessel v)
        {
            seedVessel = v.id;
            System.Random rnd = new System.Random(v.id.GetHashCode());
            for (int i = 0; i < s.Length; i++)
                s[i] = 100f + (float)(rnd.NextDouble() * 500.0);
        }

        public void ClearTelemetry()
        {
            MeanSpeed = 0; TurbAmp = 0; Gust = 0; HeadingEff = 0; NetForceKN = 0;
        }

        static float Perlin(float x, float y)
        {
            return Mathf.PerlinNoise(x, y);
        }

        static double ProjArea(Bounds b, Vector3d dir)
        {
            Vector3 sz = b.size;
            return Math.Abs(dir.x) * sz.y * sz.z
                 + Math.Abs(dir.y) * sz.x * sz.z
                 + Math.Abs(dir.z) * sz.x * sz.y;
        }

        static Vector3d Drag(Vector3d u, Bounds b, double rho)
        {
            double sp = u.magnitude;
            if (sp < 0.01) return VecUtil.Zero();
            Vector3d dir = u * (1.0 / sp);
            double area = ProjArea(b, dir) * AreaFactor;
            double mag = 0.5 * rho * Cd * area * sp * sp * 0.001;   // N -> kN
            return dir * (-mag);
        }

        public void Step(Vessel v, double baseSpeed, double headingDeg, double turbScale, double forceScale, float dt)
        {
            ClearTelemetry();
            if (v.atmDensity <= 0.0 || dt <= 0f) return;
            if (baseSpeed <= 0.0 && turbScale <= 0.0) return;

            CelestialBody body = v.mainBody;
            if (body == null || !body.atmosphere) return;

            if (v.id != seedVessel) Reseed(v);
            simTime += dt;
            float t = (float)(simTime % 5000.0);

            Vector3d comD = v.CoMD;
            Vector3d up = (comD - body.position).normalized;

            // Yerel yatay taban: kuzey (donme ekseninin yatay izdusumu) ve dogu
            Vector3d axis = VecUtil.D(body.transform.up);
            Vector3d north = axis - up * Vector3d.Dot(axis, up);
            if (north.sqrMagnitude < 1e-8)
                north = Vector3d.Cross(up, new Vector3d(1.0, 0.0, 0.0));
            if (north.sqrMagnitude < 1e-8)
                north = Vector3d.Cross(up, new Vector3d(0.0, 0.0, 1.0));
            north = north.normalized;
            Vector3d east = Vector3d.Cross(up, north).normalized;

            // ---------------- Ortalama ruzgar profili ----------------
            double alt = v.altitude;
            double agl = v.heightFromTerrain >= 0f ? v.heightFromTerrain : alt;
            double depth = Math.Max(body.atmosphereDepth, 1000.0);

            double shear = Math.Pow(Mathf.Clamp01((float)(agl / 3000.0)), 0.4);
            double jetX = (alt - 0.30 * depth) / (0.12 * depth);
            double jet = Math.Exp(-jetX * jetX);
            double profile = 0.25 + 0.75 * shear + 1.2 * jet;

            double slow = 1.0 + 0.4 * (Perlin(t * 0.05f + s[0], (float)(alt * 0.0004) + s[1]) * 2f - 1f);
            double mean = baseSpeed * profile * slow;

            double hdg = headingDeg + 30.0 * shear
                       + 40.0 * (Perlin(t * 0.03f + s[2], s[3]) - 0.5);
            double hr = hdg * Math.PI / 180.0;
            Vector3d dirH = north * Math.Cos(hr) + east * Math.Sin(hr);
            Vector3d side = Vector3d.Cross(up, dirH).normalized;
            Vector3d meanWind = dirH * mean;

            // ---------------- Turbulans genligi + ani ruzgar ----------------
            float gn = Perlin(t * 0.12f + s[4], s[5]);
            double g = Mathf.Clamp01((gn - 0.62f) / 0.28f);
            g = g * g * (3.0 - 2.0 * g);

            double amp = turbScale * (0.12 * mean + 0.8) * (1.0 + 3.0 * g);

            MeanSpeed = mean; TurbAmp = amp; Gust = g; HeadingEff = ((hdg % 360.0) + 360.0) % 360.0;

            // ---------------- Parca bazli kuvvet ----------------
            Vector3d vs = v.srf_velocity;
            double rho = v.atmDensity;
            Vector3 comF = VecUtil.F(comD);
            Vector3d net = VecUtil.Zero();
            List<Part> parts = v.parts;

            for (int i = 0; i < parts.Count; i++)
            {
                Part p = parts[i];
                Rigidbody rb = p.rb;
                if (rb == null || rb.isKinematic || rb.mass <= 0f) continue;

                Bounds b;
                if (!PartGeometry.TryGetBounds(p, out b)) continue;

                Vector3 rel = b.center - comF;
                float tt = t * 0.9f;
                float nx = (Perlin(tt + rel.x * 0.15f + s[6], rel.y * 0.15f + s[7]) * 2f - 1f) * 1.6f;
                float ny = (Perlin(tt + rel.y * 0.15f + s[8], rel.z * 0.15f + s[9]) * 2f - 1f) * 1.6f;
                float nz = (Perlin(tt + rel.z * 0.15f + s[10], rel.x * 0.15f + s[11]) * 2f - 1f) * 1.6f;

                Vector3d turb = dirH * (nx * amp) + side * (ny * amp) + up * (nz * amp * 0.5);
                Vector3d wind = meanWind + turb;

                Vector3d dF = Drag(vs - wind, b, rho) - Drag(vs, b, rho);
                dF = dF * forceScale;

                double fMax = rb.mass * 9.81 * MaxAccelG;
                dF = VecUtil.ClampMag(dF, fMax);

                rb.AddForceAtPosition(VecUtil.F(dF), b.center, ForceMode.Force);
                net = net + dF;
            }

            NetForceKN = net.magnitude;
        }
    }
}
