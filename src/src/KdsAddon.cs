using System;
using KSP.UI.Screens;
using UnityEngine;

namespace BTWinfo.KDS
{
    /// <summary>
    /// Kerbal Dynamics Suite (KDS) - by BTWinfo
    /// Ucus sahnesinde calisir; tum fizik FixedUpdate() icinde, ozellik basina ayri metotla hesaplanir.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class KdsAddon : MonoBehaviour
    {
        const int WindowId = 0x4B445331; // "KDS1"

        readonly KdsSettings cfg = new KdsSettings();
        readonly GravityGradientModule gravity = new GravityGradientModule();
        readonly WindModule wind = new WindModule();
        readonly SloshModule slosh = new SloshModule();

        Rect winRect;
        bool showGui;
        ApplicationLauncherButton button;
        Texture2D icon;

        Vessel tracked;
        int trackedPartCount;

        bool gravityFault, windFault, sloshFault;

        // ------------------------------------------------------------------ yasam dongusu

        void Start()
        {
            cfg.Load();
            winRect = new Rect(cfg.winX, cfg.winY, 340f, 10f);
            icon = BuildIcon();

            GameEvents.onGUIApplicationLauncherReady.Add(OnLauncherReady);
            if (ApplicationLauncher.Ready) OnLauncherReady();

            Debug.Log("[KDS] Kerbal Dynamics Suite 0.1.0 (BTWinfo) yuklendi.");
        }

        void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(OnLauncherReady);
            if (button != null && ApplicationLauncher.Instance != null)
                ApplicationLauncher.Instance.RemoveModApplication(button);
            button = null;

            cfg.winX = winRect.x;
            cfg.winY = winRect.y;
            cfg.Save();
        }

        void OnLauncherReady()
        {
            if (button != null || ApplicationLauncher.Instance == null) return;
            button = ApplicationLauncher.Instance.AddModApplication(
                delegate { showGui = true; },
                delegate { showGui = false; },
                null, null, null, null,
                ApplicationLauncher.AppScenes.FLIGHT,
                icon);
        }

        static Texture2D BuildIcon()
        {
            const int n = 38;
            Texture2D tex = new Texture2D(n, n, TextureFormat.ARGB32, false);
            Color32[] px = new Color32[n * n];
            float c = (n - 1) * 0.5f;
            float cs = Mathf.Cos(0.45f), sn = Mathf.Sin(0.45f);

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = x - c, dy = y - c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float rx = dx * cs + dy * sn;
                    float ry = -dx * sn + dy * cs;
                    float e = (rx / 16f) * (rx / 16f) + (ry / 5.5f) * (ry / 5.5f);

                    Color col = new Color(0f, 0f, 0f, 0f);
                    if (d < 9f) col = new Color(0.20f, 0.55f, 0.95f, 1f);
                    if (Mathf.Abs(e - 1f) < 0.28f && (ry < 0f || d >= 9f))
                        col = new Color(1f, 0.66f, 0.1f, 1f);
                    px[y * n + x] = col;
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        // ------------------------------------------------------------------ fizik

        void FixedUpdate()
        {
            if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready) return;

            Vessel v = FlightGlobals.ActiveVessel;
            if (v == null || !v.loaded || v.packed || v.rootPart == null || v.rootPart.rb == null) return;

            // On-rails (yuksek) time warp: gemi paketlenir, kuvvet uygulanamaz.
            if (TimeWarp.WarpMode == TimeWarp.Modes.HIGH && TimeWarp.CurrentRate > 1f) return;

            float dt = Time.fixedDeltaTime;
            if (dt <= 0f) return;

            if (v != tracked)
            {
                tracked = v;
                trackedPartCount = v.parts.Count;
                PartGeometry.Clear();
                slosh.Reset();
            }
            else if (v.parts.Count != trackedPartCount)
            {
                trackedPartCount = v.parts.Count;
                PartGeometry.Clear();
            }

            ApplyGravityGradient(v, dt);
            ApplyWind(v, dt);
            ApplySlosh(v, dt);
        }

        // 1) Yercekimi gradyani torku
        void ApplyGravityGradient(Vessel v, float dt)
        {
            if (!cfg.gravityEnabled || gravityFault) { gravity.ClearTelemetry(); return; }
            try
            {
                gravity.Step(v, cfg.gravityStrength, dt);
            }
            catch (Exception e)
            {
                gravityFault = true;
                Debug.LogError("[KDS] GravityGradient devre disi birakildi: " + e);
            }
        }

        // 2) Ruzgar + turbulans
        void ApplyWind(Vessel v, float dt)
        {
            if (!cfg.windEnabled || windFault) { wind.ClearTelemetry(); return; }
            try
            {
                wind.Step(v, cfg.windSpeed, cfg.windHeading, cfg.turbulence, cfg.windForceScale, dt);
            }
            catch (Exception e)
            {
                windFault = true;
                Debug.LogError("[KDS] Wind devre disi birakildi: " + e);
            }
        }

        // 3) Yakit calkalanmasi (kapali olsa bile ivme gecmisi guncel kalir)
        void ApplySlosh(Vessel v, float dt)
        {
            if (sloshFault) return;
            try
            {
                slosh.Step(v, cfg.sloshEnabled, cfg.sloshStrength, cfg.sloshDamping, cfg.useVesselAcceleration, dt);
            }
            catch (Exception e)
            {
                sloshFault = true;
                Debug.LogError("[KDS] FuelSlosh devre disi birakildi: " + e);
            }
        }

        // ------------------------------------------------------------------ GUI

        void OnGUI()
        {
            if (!showGui || !HighLogic.LoadedSceneIsFlight) return;

            GUI.skin = HighLogic.Skin;
            winRect = GUILayout.Window(WindowId, winRect, DrawWindow, "Kerbal Dynamics Suite  |  BTWinfo");

            winRect.x = Mathf.Clamp(winRect.x, 0f, Screen.width - 60f);
            winRect.y = Mathf.Clamp(winRect.y, 0f, Screen.height - 40f);
        }

        void DrawWindow(int id)
        {
            GUILayout.BeginVertical();

            // ---- 1) Gravity Gradient
            cfg.gravityEnabled = GUILayout.Toggle(cfg.gravityEnabled, " 1) Gravity Gradient Torque");
            if (cfg.gravityEnabled)
            {
                if (gravityFault)
                {
                    GUILayout.Label("FAULT - see KSP.log");
                    if (GUILayout.Button("Retry")) gravityFault = false;
                }
                cfg.gravityStrength = SqrtSlider("Strength (x)", cfg.gravityStrength, 1000f);
                GUILayout.Label(string.Format("Torque: {0:F3} N*m   alpha: {1:E2} rad/s^2   r: {2:F0} km",
                    gravity.TorqueKNm * 1000.0, gravity.AngularAccel, gravity.Radius / 1000.0));
            }
            GUILayout.Space(6f);

            // ---- 2) Wind & Turbulence
            cfg.windEnabled = GUILayout.Toggle(cfg.windEnabled, " 2) Wind & Turbulence");
            if (cfg.windEnabled)
            {
                if (windFault)
                {
                    GUILayout.Label("FAULT - see KSP.log");
                    if (GUILayout.Button("Retry")) windFault = false;
                }
                cfg.windSpeed = LinSlider("Base speed m/s", cfg.windSpeed, 0f, 60f, "F1");
                cfg.windHeading = LinSlider("Heading deg", cfg.windHeading, 0f, 360f, "F0");
                cfg.turbulence = LinSlider("Turbulence", cfg.turbulence, 0f, 3f, "F2");
                cfg.windForceScale = LinSlider("Force scale", cfg.windForceScale, 0f, 5f, "F2");
                GUILayout.Label(string.Format("Wind: {0:F1} m/s @ {1:F0} deg   turb: {2:F1} m/s   gust: {3:P0}   dF: {4:F2} kN",
                    wind.MeanSpeed, wind.HeadingEff, wind.TurbAmp, wind.Gust, wind.NetForceKN));
            }
            GUILayout.Space(6f);

            // ---- 3) Fuel Slosh
            cfg.sloshEnabled = GUILayout.Toggle(cfg.sloshEnabled, " 3) Fuel Slosh & Dynamic CoM");
            if (cfg.sloshEnabled)
            {
                if (sloshFault)
                {
                    GUILayout.Label("FAULT - see KSP.log");
                    if (GUILayout.Button("Retry")) sloshFault = false;
                }
                cfg.sloshStrength = LinSlider("Strength (x)", cfg.sloshStrength, 0f, 10f, "F2");
                cfg.sloshDamping = LinSlider("Damping zeta", cfg.sloshDamping, 0.01f, 0.5f, "F2");
                cfg.useVesselAcceleration = GUILayout.Toggle(cfg.useVesselAcceleration, " Use vessel.acceleration as input");
                GUILayout.Label(string.Format("Tanks: {0}   slosh mass: {1:F2} t   max offset: {2:P0}",
                    slosh.ActiveTanks, slosh.TotalSloshMass, slosh.MaxOffsetRatio));
                GUILayout.Label(string.Format("a(sensed): {0:F2} m/s^2   vessel.acceleration: {1:F2} m/s^2",
                    slosh.SensedAccel, slosh.VesselAccel));
            }
            GUILayout.Space(8f);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save")) { cfg.winX = winRect.x; cfg.winY = winRect.y; cfg.Save(); }
            if (GUILayout.Button("Defaults")) cfg.ResetDefaults();
            if (GUILayout.Button("Close")) { showGui = false; if (button != null) button.SetFalse(false); }
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        static float LinSlider(string label, float value, float min, float max, string fmt)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(110f));
            value = GUILayout.HorizontalSlider(value, min, max);
            GUILayout.Label(value.ToString(fmt), GUILayout.Width(48f));
            GUILayout.EndHorizontal();
            return value;
        }

        /// <summary>Kucuk degerlerde ince ayar icin karekok eslemeli slider.</summary>
        static float SqrtSlider(string label, float value, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(110f));
            float t = Mathf.Sqrt(Mathf.Clamp01(value / max));
            t = GUILayout.HorizontalSlider(t, 0f, 1f);
            value = t * t * max;
            GUILayout.Label(value.ToString("F1"), GUILayout.Width(48f));
            GUILayout.EndHorizontal();
            return value;
        }
    }
}
