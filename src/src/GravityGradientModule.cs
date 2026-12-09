using System.Collections.Generic;
using UnityEngine;

namespace BTWinfo.KDS
{
    /// <summary>
    /// Yercekimi gradyani torku:  tau = (3 mu / r^3) * (rHat x (I * rHat))
    /// I = geminin kutle merkezi etrafindaki dunya-uzayi eylemsizlik tensoru
    ///     (her parcanin rigidbody tensoru + paralel eksen terimi).
    /// Tork, tum gemiye rigid-body acisal ivme alpha = I^-1 * tau olacak sekilde dagitilir:
    ///   her parcaya  F_i = m_i (alpha x d_i)   ve   T_i = I_i alpha
    /// Net kuvvet sifirdir, net tork tau'dur (KSP birimleri: ton, kN, kN*m).
    /// </summary>
    public sealed class GravityGradientModule
    {
        // Tek fizik adiminda izin verilen maksimum acisal hiz degisimi (rad/s) -> time warp guvenligi
        const double MaxDeltaOmega = 0.02;

        public double TorqueKNm;      // uygulanan tork buyuklugu
        public double AngularAccel;   // rad/s^2
        public double Radius;         // gezegen merkezine uzaklik (m)

        readonly List<Rigidbody> rbs = new List<Rigidbody>();
        readonly List<Vector3d> coms = new List<Vector3d>();
        readonly List<Mat3> inertias = new List<Mat3>();

        public void ClearTelemetry()
        {
            TorqueKNm = 0; AngularAccel = 0; Radius = 0;
        }

        public void Step(Vessel v, double strength, float dt)
        {
            ClearTelemetry();
            if (strength <= 0.0 || dt <= 0f) return;
            if (v.Landed || v.Splashed || v.situation == Vessel.Situations.PRELAUNCH) return;

            CelestialBody body = v.mainBody;
            if (body == null) return;

            rbs.Clear(); coms.Clear(); inertias.Clear();

            double totalMass = 0.0;
            Vector3d comSum = VecUtil.Zero();
            List<Part> parts = v.parts;

            for (int i = 0; i < parts.Count; i++)
            {
                Rigidbody rb = parts[i].rb;
                if (rb == null || rb.isKinematic || rb.mass <= 0f) continue;

                Vector3d c = VecUtil.D(rb.worldCenterOfMass);
                double m = rb.mass;
                totalMass += m;
                comSum = comSum + c * m;

                rbs.Add(rb);
                coms.Add(c);
                inertias.Add(Mat3.WorldInertia(rb));
            }

            if (rbs.Count == 0 || totalMass <= 0.0) return;

            Vector3d com = comSum * (1.0 / totalMass);

            // Toplam eylemsizlik tensoru (CoM etrafinda)
            Mat3 total = new Mat3();
            for (int i = 0; i < rbs.Count; i++)
            {
                total.AddScaled(inertias[i], 1.0);
                total.AddScaled(Mat3.PointMass(coms[i] - com, rbs[i].mass), 1.0);
            }

            Vector3d r = com - body.position;
            double dist = r.magnitude;
            if (dist < body.Radius * 0.5) return;
            Radius = dist;

            Vector3d rHat = r * (1.0 / dist);
            double k = 3.0 * body.gravParameter / (dist * dist * dist);

            Vector3d tau = Vector3d.Cross(rHat, total.Mul(rHat)) * (k * strength);

            Mat3 inv;
            if (!total.TryInverse(out inv)) return;
            Vector3d alpha = inv.Mul(tau);

            // Guvenlik: tek adimda cok buyuk acisal hiz degisimini engelle
            double aMag = alpha.magnitude;
            double aMax = MaxDeltaOmega / dt;
            if (aMag > aMax && aMag > 0.0)
            {
                double s = aMax / aMag;
                alpha = alpha * s;
                tau = tau * s;
                aMag = aMax;
            }
            if (double.IsNaN(aMag)) return;

            for (int i = 0; i < rbs.Count; i++)
            {
                Rigidbody rb = rbs[i];
                Vector3d d = coms[i] - com;

                Vector3d f = Vector3d.Cross(alpha, d) * rb.mass;
                rb.AddForce(VecUtil.F(f), ForceMode.Force);

                Vector3d t = inertias[i].Mul(alpha);
                rb.AddTorque(VecUtil.F(t), ForceMode.Force);
            }

            TorqueKNm = tau.magnitude;
            AngularAccel = aMag;
        }
    }
}
