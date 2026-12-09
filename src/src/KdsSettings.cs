using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace BTWinfo.KDS
{
    /// <summary>Kullanici ayarlari; GameData/KDS/PluginData/settings.cfg dosyasina kaydedilir.</summary>
    public sealed class KdsSettings
    {
        // 1) Gravity Gradient
        public bool gravityEnabled = true;
        public float gravityStrength = 10f;     // 1 = gercekci, >1 abartili (gercek tork cok kucuktur)

        // 2) Wind & Turbulence
        public bool windEnabled = true;
        public float windSpeed = 8f;            // m/s taban hiz
        public float windHeading = 90f;         // derece
        public float turbulence = 1f;
        public float windForceScale = 1f;

        // 3) Fuel Slosh
        public bool sloshEnabled = true;
        public float sloshStrength = 1f;
        public float sloshDamping = 0.05f;      // sonum orani zeta
        public bool useVesselAcceleration = false;

        // Pencere
        public float winX = 60f;
        public float winY = 80f;

        static string FilePath
        {
            get { return KSPUtil.ApplicationRootPath + "GameData/KDS/PluginData/settings.cfg"; }
        }

        public bool FileExists
        {
            get { return File.Exists(FilePath); }
        }

        public void ResetDefaults()
        {
            KdsSettings d = new KdsSettings();
            gravityEnabled = d.gravityEnabled; gravityStrength = d.gravityStrength;
            windEnabled = d.windEnabled; windSpeed = d.windSpeed; windHeading = d.windHeading;
            turbulence = d.turbulence; windForceScale = d.windForceScale;
            sloshEnabled = d.sloshEnabled; sloshStrength = d.sloshStrength; sloshDamping = d.sloshDamping;
            useVesselAcceleration = d.useVesselAcceleration;
        }

        public void Save()
        {
            try
            {
                ConfigNode n = new ConfigNode("KDS");
                n.AddValue("gravityEnabled", gravityEnabled.ToString());
                n.AddValue("gravityStrength", F(gravityStrength));
                n.AddValue("windEnabled", windEnabled.ToString());
                n.AddValue("windSpeed", F(windSpeed));
                n.AddValue("windHeading", F(windHeading));
                n.AddValue("turbulence", F(turbulence));
                n.AddValue("windForceScale", F(windForceScale));
                n.AddValue("sloshEnabled", sloshEnabled.ToString());
                n.AddValue("sloshStrength", F(sloshStrength));
                n.AddValue("sloshDamping", F(sloshDamping));
                n.AddValue("useVesselAcceleration", useVesselAcceleration.ToString());
                n.AddValue("winX", F(winX));
                n.AddValue("winY", F(winY));

                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                n.Save(FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[KDS] Ayarlar kaydedilemedi: " + e.Message);
            }
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                ConfigNode n = ConfigNode.Load(FilePath);
                if (n == null) return;
                if (n.GetValue("gravityEnabled") == null && n.HasNode("KDS")) n = n.GetNode("KDS");

                gravityEnabled = B(n, "gravityEnabled", gravityEnabled);
                gravityStrength = P(n, "gravityStrength", gravityStrength);
                windEnabled = B(n, "windEnabled", windEnabled);
                windSpeed = P(n, "windSpeed", windSpeed);
                windHeading = P(n, "windHeading", windHeading);
                turbulence = P(n, "turbulence", turbulence);
                windForceScale = P(n, "windForceScale", windForceScale);
                sloshEnabled = B(n, "sloshEnabled", sloshEnabled);
                sloshStrength = P(n, "sloshStrength", sloshStrength);
                sloshDamping = P(n, "sloshDamping", sloshDamping);
                useVesselAcceleration = B(n, "useVesselAcceleration", useVesselAcceleration);
                winX = P(n, "winX", winX);
                winY = P(n, "winY", winY);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[KDS] Ayarlar okunamadi: " + e.Message);
            }
        }

        static string F(float v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        static float P(ConfigNode n, string key, float def)
        {
            string s = n.GetValue(key);
            float r;
            if (s != null && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out r)) return r;
            return def;
        }

        static bool B(ConfigNode n, string key, bool def)
        {
            string s = n.GetValue(key);
            bool r;
            if (s != null && bool.TryParse(s, out r)) return r;
            return def;
        }
    }
}
