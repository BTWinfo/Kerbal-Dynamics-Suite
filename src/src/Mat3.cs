using UnityEngine;

namespace BTWinfo.KDS
{
    /// <summary>Vector3 &lt;-&gt; Vector3d yardimcilari (acik donusum, surum bagimsiz).</summary>
    public static class VecUtil
    {
        public static Vector3d D(Vector3 v)
        {
            return new Vector3d(v.x, v.y, v.z);
        }

        public static Vector3 F(Vector3d v)
        {
            return new Vector3((float)v.x, (float)v.y, (float)v.z);
        }

        public static Vector3d Zero()
        {
            return new Vector3d(0.0, 0.0, 0.0);
        }

        public static Vector3d ClampMag(Vector3d a, double max)
        {
            double m = a.magnitude;
            if (m > max && m > 1e-12)
                return a * (max / m);
            return a;
        }
    }

    /// <summary>Basit 3x3 double matris (eylemsizlik tensoru icin).</summary>
    public struct Mat3
    {
        public double m00, m01, m02;
        public double m10, m11, m12;
        public double m20, m21, m22;

        /// <summary>a * b^T</summary>
        public static Mat3 Outer(Vector3d a, Vector3d b)
        {
            Mat3 r = new Mat3();
            r.m00 = a.x * b.x; r.m01 = a.x * b.y; r.m02 = a.x * b.z;
            r.m10 = a.y * b.x; r.m11 = a.y * b.y; r.m12 = a.y * b.z;
            r.m20 = a.z * b.x; r.m21 = a.z * b.y; r.m22 = a.z * b.z;
            return r;
        }

        /// <summary>Paralel eksen terimi: m * (|d|^2 * E - d d^T)</summary>
        public static Mat3 PointMass(Vector3d d, double m)
        {
            double d2 = d.x * d.x + d.y * d.y + d.z * d.z;
            Mat3 r = new Mat3();
            r.m00 = m * (d2 - d.x * d.x); r.m01 = -m * d.x * d.y;       r.m02 = -m * d.x * d.z;
            r.m10 = -m * d.y * d.x;       r.m11 = m * (d2 - d.y * d.y); r.m12 = -m * d.y * d.z;
            r.m20 = -m * d.z * d.x;       r.m21 = -m * d.z * d.y;       r.m22 = m * (d2 - d.z * d.z);
            return r;
        }

        /// <summary>Rigidbody'nin dunya uzayindaki eylemsizlik tensoru (kendi kutle merkezi etrafinda).</summary>
        public static Mat3 WorldInertia(Rigidbody rb)
        {
            Vector3 it = rb.inertiaTensor;
            Quaternion q = rb.rotation * rb.inertiaTensorRotation;
            Vector3d ax = VecUtil.D(q * Vector3.right);
            Vector3d ay = VecUtil.D(q * Vector3.up);
            Vector3d az = VecUtil.D(q * Vector3.forward);

            Mat3 r = Outer(ax, ax);
            r.Scale(it.x);
            r.AddScaled(Outer(ay, ay), it.y);
            r.AddScaled(Outer(az, az), it.z);
            return r;
        }

        public void Scale(double s)
        {
            m00 *= s; m01 *= s; m02 *= s;
            m10 *= s; m11 *= s; m12 *= s;
            m20 *= s; m21 *= s; m22 *= s;
        }

        public void AddScaled(Mat3 o, double s)
        {
            m00 += o.m00 * s; m01 += o.m01 * s; m02 += o.m02 * s;
            m10 += o.m10 * s; m11 += o.m11 * s; m12 += o.m12 * s;
            m20 += o.m20 * s; m21 += o.m21 * s; m22 += o.m22 * s;
        }

        public Vector3d Mul(Vector3d v)
        {
            return new Vector3d(
                m00 * v.x + m01 * v.y + m02 * v.z,
                m10 * v.x + m11 * v.y + m12 * v.z,
                m20 * v.x + m21 * v.y + m22 * v.z);
        }

        public bool TryInverse(out Mat3 inv)
        {
            inv = new Mat3();
            double c00 = m11 * m22 - m12 * m21;
            double c01 = m12 * m20 - m10 * m22;
            double c02 = m10 * m21 - m11 * m20;
            double det = m00 * c00 + m01 * c01 + m02 * c02;
            if (double.IsNaN(det) || System.Math.Abs(det) < 1e-24)
                return false;
            double id = 1.0 / det;

            inv.m00 = c00 * id;
            inv.m01 = (m02 * m21 - m01 * m22) * id;
            inv.m02 = (m01 * m12 - m02 * m11) * id;

            inv.m10 = c01 * id;
            inv.m11 = (m00 * m22 - m02 * m20) * id;
            inv.m12 = (m02 * m10 - m00 * m12) * id;

            inv.m20 = c02 * id;
            inv.m21 = (m01 * m20 - m00 * m21) * id;
            inv.m22 = (m00 * m11 - m01 * m10) * id;
            return true;
        }
    }
}
