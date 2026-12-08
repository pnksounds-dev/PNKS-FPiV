using System;
using System.IO;
using System.Globalization;
using GTA;
using GTA.Native;

// CustomFPV v3 - first person camera for this exact build (CE 1.2.0.59 + FusionFix v5 + SHDN Priler).
// v3: head-follow always (ray-snap removed - it caused the shoulder camera), velocity lead capped
// (uncapped lead caused the roof camera in cars), LIVE IN-GAME CONFIG MENU: hold P.
// tap P = toggle first person. hold P = config menu (arrows navigate, left/right adjust, live).
public class CustomFPV : Script
{
    int cam; bool active;
    float eyeForward = 0.18f, eyeUp = 0.02f, fovOverride = 0f, nearClip = 0.08f, velocityLead = 0.03f, leadCap = 0.25f;
    string log;
    readonly string iniPath;

    // menu state
    bool menuOpen; int menuIdx; long pDownAt; bool pHeld;
    static readonly string[] Names = { "eyeForward", "eyeUp", "fov", "nearClip", "velocityLead", "leadCap" };
    static readonly float[] Steps = { 0.01f, 0.01f, 1f, 0.01f, 0.005f, 0.05f };

    public CustomFPV()
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        log = Path.Combine(dir, "scripts\\CustomFPV.log");
        iniPath = Path.Combine(dir, "scripts\\CustomFPV.ini");
        try { File.Delete(log); } catch { }
        LoadIni();
        Interval = 0;
        Tick += OnTick;
        KeyDown += OnKeyDown;
        KeyUp += OnKeyUp;
        Log("loaded v3. tap P = first person, hold P = live config menu");
    }

    void Log(string s) { try { File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\r\n"); } catch { } }

    float GetVal(int i)
    {
        switch (i)
        {
            case 0: return eyeForward;
            case 1: return eyeUp;
            case 2: return fovOverride;
            case 3: return nearClip;
            case 4: return velocityLead;
            default: return leadCap;
        }
    }

    void SetVal(int i, float v)
    {
        switch (i)
        {
            case 0: eyeForward = v; break;
            case 1: eyeUp = v; break;
            case 2: fovOverride = v; break;
            case 3: nearClip = v; break;
            case 4: velocityLead = v; break;
            default: leadCap = v; break;
        }
    }

    void SaveIni()
    {
        try
        {
            File.WriteAllText(iniPath,
                "eyeForward = " + eyeForward.ToString("0.###", CultureInfo.InvariantCulture) + "\r\n" +
                "eyeUp = " + eyeUp.ToString("0.###", CultureInfo.InvariantCulture) + "\r\n" +
                "fov = " + fovOverride.ToString("0.###", CultureInfo.InvariantCulture) + "\r\n" +
                "nearClip = " + nearClip.ToString("0.###", CultureInfo.InvariantCulture) + "\r\n" +
                "velocityLead = " + velocityLead.ToString("0.###", CultureInfo.InvariantCulture) + "\r\n" +
                "leadCap = " + leadCap.ToString("0.###", CultureInfo.InvariantCulture) + "\r\n");
        }
        catch { }
    }

    void LoadIni()
    {
        try
        {
            if (!File.Exists(iniPath)) { SaveIni(); return; }
            foreach (string raw in File.ReadAllLines(iniPath))
            {
                string line = raw.Split(';')[0].Trim();
                int eq = line.IndexOf('=');
                if (eq < 1) continue;
                string key = line.Substring(0, eq).Trim();
                float val;
                if (!float.TryParse(line.Substring(eq + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out val)) continue;
                for (int i = 0; i < Names.Length; i++) if (key == Names[i]) SetVal(i, val);
            }
        }
        catch (Exception e) { Log("ini error: " + e.Message); }
    }

    void OnKeyDown(object sender, GTA.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Forms.Keys.P)
        {
            if (!pHeld) { pHeld = true; pDownAt = Environment.TickCount; }
            if (menuOpen) return;
            return;
        }
        if (!menuOpen) return;

        if (e.Key == System.Windows.Forms.Keys.Up) menuIdx = (menuIdx + Names.Length - 1) % Names.Length;
        else if (e.Key == System.Windows.Forms.Keys.Down) menuIdx = (menuIdx + 1) % Names.Length;
        else if (e.Key == System.Windows.Forms.Keys.Left) { SetVal(menuIdx, GetVal(menuIdx) - Steps[menuIdx]); SaveIni(); }
        else if (e.Key == System.Windows.Forms.Keys.Right) { SetVal(menuIdx, GetVal(menuIdx) + Steps[menuIdx]); SaveIni(); }
    }

    void OnKeyUp(object sender, GTA.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Forms.Keys.P) return;
        pHeld = false;
        long held = Environment.TickCount - pDownAt;
        if (menuOpen)
        {
            if (held < 350) { menuOpen = false; SaveIni(); Log("menu closed"); }
            return;
        }
        if (held >= 350)
        {
            menuOpen = true; menuIdx = 0;
            Log("menu opened");
        }
        else
        {
            if (active) Stop(); else Start();
        }
    }

    void DrawMenu()
    {
        string s = "CUSTOMFPV CONFIG  (P close, arrows adjust)\n";
        for (int i = 0; i < Names.Length; i++)
        {
            s += (i == menuIdx ? "> " : "  ") + Names[i] + " = " + GetVal(i).ToString("0.###", CultureInfo.InvariantCulture) + "\n";
        }
        s += "fpv is " + (active ? "ON" : "OFF") + " - tap P quickly in menu to close it";
        try { Game.DisplayText(s, 250); } catch { }
    }

    void Start()
    {
        try
        {
            GTA.Native.Pointer c = typeof(int);
            Function.Call("CREATE_CAM", 14, c);
            cam = (int)c;
            if (cam == 0) { Log("CREATE_CAM failed"); return; }
            Function.Call("SET_CAM_ACTIVE", cam, true);
            Function.Call("SET_CAM_PROPAGATE", cam, true);
            Function.Call("ACTIVATE_SCRIPTED_CAMS", true, true);
            Function.Call("SET_CAM_NEAR_CLIP", cam, nearClip);
            active = true;
            Log("fpv ON");
        }
        catch (Exception e) { Log("start error: " + e.Message); }
    }

    void Stop()
    {
        active = false;
        try
        {
            Function.Call("SET_CAM_ACTIVE", cam, false);
            Function.Call("SET_CAM_PROPAGATE", cam, false);
            Function.Call("ACTIVATE_SCRIPTED_CAMS", false, false);
            Function.Call("DESTROY_CAM", cam);
        }
        catch { }
        cam = 0;
        Log("fpv OFF");
    }

    int GameCam()
    {
        try
        {
            GTA.Native.Pointer p = typeof(int);
            Function.Call("GET_GAME_CAM", p);
            int c = (int)p;
            return c != cam ? c : 0;
        }
        catch { return 0; }
    }

    void OnTick(object sender, EventArgs e)
    {
        if (menuOpen) DrawMenu();
        if (!active) return;
        try
        {
            Ped me = Player.Character;
            if (me == null || !me.Exists()) return;

            int gc = GameCam();
            if (gc == 0) return;

            GTA.Native.Pointer rx = typeof(float), ry = typeof(float), rz = typeof(float);
            Function.Call("GET_CAM_ROT", gc, rx, ry, rz);
            float ax = (float)rx, ay = (float)ry, az = (float)rz;

            float fov = fovOverride;
            if (fov < 1f)
            {
                GTA.Native.Pointer fv = typeof(float);
                Function.Call("GET_CAM_FOV", gc, fv);
                fov = (float)fv;
                if (fov < 1f) fov = 60f;
            }

            double h = az * Math.PI / 180.0;
            double p = ax * Math.PI / 180.0;
            float fx = (float)(-Math.Sin(h) * Math.Cos(p));
            float fy = (float)(Math.Cos(h) * Math.Cos(p));
            float fz = (float)Math.Sin(p);

            Vector3 head = me.GetBonePosition(Bone.Head);
            Vector3 vel = me.Velocity;

            // velocity feed-forward, capped - uncapped lead was the roof-in-car bug
            float lx = vel.X * velocityLead, ly = vel.Y * velocityLead, lz = vel.Z * velocityLead;
            float mag = (float)Math.Sqrt(lx * lx + ly * ly + lz * lz);
            if (mag > leadCap && mag > 0.0001f)
            {
                float s = leadCap / mag;
                lx *= s; ly *= s; lz *= s;
            }

            float ex = head.X + fx * eyeForward + lx;
            float ey = head.Y + fy * eyeForward + ly;
            float ez = head.Z + eyeUp + fz * eyeForward + lz;

            Function.Call("ACTIVATE_SCRIPTED_CAMS", true, true);
            Function.Call("SET_CAM_ACTIVE", cam, true);
            Function.Call("SET_CAM_POS", cam, ex, ey, ez);
            Function.Call("SET_CAM_ROT", cam, ax, ay, az);
            Function.Call("SET_CAM_FOV", cam, fov);
            Function.Call("SET_CAM_NEAR_CLIP", cam, nearClip);
        }
        catch (Exception ex)
        {
            Log("tick error: " + ex.Message);
        }
    }
}
