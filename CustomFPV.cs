using System;
using System.IO;
using System.Globalization;
using GTA;
using GTA.Native;

// CustomFPV v4 - first person camera for GTA IV CE 1.2.0.59 (FusionFix v5 + SHDN Priler stack).
// v4: rigid car-local eye anchor while driving (zero rubberbanding - the anchor rides the car's
// own transform instead of chasing bones), ray-snap only during genuine aim-down-sights detected
// via the game camera's zoom, so hip-fire camera stays natural but aimed shots are honest.
// tap P = toggle first person. hold P = live in-game config menu.
public class CustomFPV : Script
{
    int cam; bool active;
    float eyeForward = 0.18f, eyeUp = 0.02f, fovOverride = 0f, nearClip = 0.08f, velocityLead = 0.03f, leadCap = 0.25f, zoomAimFov = 42f, aimRight = 0f, lockMode = 1f, lockAngle = 75f, vergenceDepth = 50f, aimYawDeg = 0f, aimPitchDeg = 0f, snapBlend = 0f;
    float yawOffset0; bool yawSynced; float dbgFov, dbgCorr; bool dbgArmed; int lastVTick;
    string log;
    readonly string iniPath;

    // car anchor state
    int anchoredCar; float anchorX, anchorY, anchorZ; bool anchorValid;

    // menu state
    bool menuOpen; int menuIdx; long pDownAt; bool pHeld;
    static readonly string[] Names = { "eyeForward", "eyeUp", "fov", "nearClip", "velocityLead", "leadCap", "zoomAimFov", "aimRight", "lockMode", "lockAngle", "vergenceDepth", "aimYawDeg", "aimPitchDeg", "snapBlend" };
    static readonly float[] Steps = { 0.01f, 0.01f, 1f, 0.01f, 0.005f, 0.05f, 1f, 0.005f, 1f, 5f, 5f, 0.1f, 0.1f, 0.05f };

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
        Log("loaded v4. tap P = first person, hold P = live config menu");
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
            case 5: return leadCap;
            case 6: return zoomAimFov;
            case 7: return aimRight;
            case 8: return lockMode;
            case 9: return lockAngle;
            case 10: return vergenceDepth;
            case 11: return aimYawDeg;
            case 12: return aimPitchDeg;
            default: return snapBlend;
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
            case 5: leadCap = v; break;
            case 6: zoomAimFov = v; break;
            case 7: aimRight = v; break;
            case 8: lockMode = v < 0f ? 2f : (v > 2f ? 0f : v); break;
            case 9: lockAngle = v; break;
            case 10: vergenceDepth = v; break;
            case 11: aimYawDeg = v; break;
            case 12: aimPitchDeg = v; break;
            default: snapBlend = v < 0f ? 0f : (v > 1f ? 1f : v); break;
        }
    }

    void SaveIni()
    {
        try
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < Names.Length; i++)
                sb.Append(Names[i]).Append(" = ").Append(GetVal(i).ToString("0.###", CultureInfo.InvariantCulture)).Append("\r\n");
            File.WriteAllText(iniPath, sb.ToString());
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

    void OnVKey()
    {
        int now = Environment.TickCount;
        if (active) { Stop(); return; }
        if (now - lastVTick < 450) { Start(); }
        lastVTick = now;
    }

    void OnKeyDown(object sender, GTA.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Forms.Keys.V) { OnVKey(); return; }
        if (e.Key == System.Windows.Forms.Keys.P)
        {
            if (!pHeld) { pHeld = true; pDownAt = Environment.TickCount; }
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
        string s = "CUSTOMFPV CONFIG  (tap P close, arrows adjust)\n";
        for (int i = 0; i < Names.Length; i++)
        {
            s += (i == menuIdx ? "> " : "  ") + Names[i] + " = " + GetVal(i).ToString("0.###", CultureInfo.InvariantCulture) + "\n";
        }
        s += "fpv is " + (active ? "ON" : "OFF") + "\nfov " + dbgFov.ToString("0.#", CultureInfo.InvariantCulture) + " armed " + (dbgArmed ? "Y" : "N") + " corr " + dbgCorr.ToString("0.##", CultureInfo.InvariantCulture);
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
            active = true;
            anchorValid = false;
            yawSynced = false;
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
        anchorValid = false;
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

    bool Armed(Ped me)
    {
        try
        {
            GTA.Native.Pointer w = typeof(int);
            Function.Call("GET_CURRENT_CHAR_WEAPON", me, w);
            return (int)w != 0;
        }
        catch { return false; }
    }

    int CarOf(Ped me)
    {
        try
        {
            GTA.Native.Pointer c = typeof(int);
            Function.Call("GET_CAR_CHAR_IS_USING", me, c);
            return (int)c;
        }
        catch { return 0; }
    }

    float HeadingOf(Ped me)
    {
        try
        {
            GTA.Native.Pointer hd = typeof(float);
            Function.Call("GET_CHAR_HEADING", me, hd);
            return (float)hd;
        }
        catch { return 0f; }
    }

    static float Norm180(float a)
    {
        while (a > 180f) a -= 360f;
        while (a < -180f) a += 360f;
        return a;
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
            bool zooming = false;

            // neck lock: deviation between camera yaw and body heading, self-calibrated at activation
            if ((int)lockMode != 0)
            {
                float hd = HeadingOf(me);
                if (!yawSynced) { yawOffset0 = Norm180(az - hd); yawSynced = true; }
                float dev = Norm180(az - hd - yawOffset0);
                if ((int)lockMode == 2)
                {
                    // hard: clamp the view inside the cone - use WASD to turn the body past it
                    if (dev > lockAngle) az = hd + yawOffset0 + lockAngle;
                    else if (dev < -lockAngle) az = hd + yawOffset0 - lockAngle;
                }
                else
                {
                    // semi: the body is dragged around to follow the camera at the cone edge
                    if (dev > lockAngle || dev < -lockAngle)
                    {
                        float newHd = az - yawOffset0 - (dev > 0f ? lockAngle : -lockAngle);
                        try { Function.Call("SET_CHAR_HEADING", me, newHd); } catch { }
                    }
                }
            }

            float fov = fovOverride;
            if (fov < 1f)
            {
                GTA.Native.Pointer fv = typeof(float);
                Function.Call("GET_CAM_FOV", gc, fv);
                fov = (float)fv;
                if (fov < 1f) fov = 60f;
                dbgFov = fov;
            }

            double h = az * Math.PI / 180.0;
            double p = ax * Math.PI / 180.0;
            float fx = (float)(-Math.Sin(h) * Math.Cos(p));
            float fy = (float)(Math.Cos(h) * Math.Cos(p));
            float fz = (float)Math.Sin(p);
            float fxh = (float)(-Math.Sin(h)), fyh = (float)Math.Cos(h); // yaw-only rail: forward offset never dives with pitch

            int car = CarOf(me);
            float ex, ey, ez;

            if (car != 0)
            {
                // in a vehicle: rigid car-local anchor, calibrated once per car.
                // the eye rides the car's own transform - bones, lag and velocity
                // are irrelevant, so rubberbanding is impossible by construction.
                if (!anchorValid || anchoredCar != car)
                {
                    Vector3 head = me.GetBonePosition(Bone.Head);
                    GTA.Native.Pointer ox = typeof(float), oy = typeof(float), oz = typeof(float);
                    Function.Call("GET_OFFSET_FROM_CAR_GIVEN_WORLD_COORDS", car, head.X, head.Y, head.Z, ox, oy, oz);
                    anchorX = (float)ox; anchorY = (float)oy; anchorZ = (float)oz;
                    anchoredCar = car; anchorValid = true;
                    Log("car anchor calibrated");
                }
                GTA.Native.Pointer wx = typeof(float), wy = typeof(float), wz = typeof(float);
                // head position in car-local space, rigidly converted back to world each frame,
                // THEN the aim-direction offsets applied in world space (v4 mixed the frames = inside-head bug)
                Vector3 headNow = me.GetBonePosition(Bone.Head);
                GTA.Native.Pointer hx = typeof(float), hy = typeof(float), hz = typeof(float);
                Function.Call("GET_OFFSET_FROM_CAR_GIVEN_WORLD_COORDS", car, headNow.X, headNow.Y, headNow.Z, hx, hy, hz);
                Function.Call("GET_OFFSET_FROM_CAR_IN_WORLD_COORDS", car, (float)hx, (float)hy, (float)hz, wx, wy, wz);
                ex = (float)wx + fxh * eyeForward;
                ey = (float)wy + fyh * eyeForward;
                ez = (float)wz + eyeUp;
            }
            else
            {
                anchorValid = false;
                Vector3 head = me.GetBonePosition(Bone.Head);

                if (Armed(me))
                {
                    GTA.Native.Pointer zcx = typeof(float), zcy = typeof(float), zcz = typeof(float);
                    Function.Call("GET_CAM_POS", gc, zcx, zcy, zcz);
                    float zdx = (float)zcx - me.Position.X, zdy = (float)zcy - me.Position.Y, zdz2 = (float)zcz - me.Position.Z;
                    float cdist = (float)Math.Sqrt(zdx * zdx + zdy * zdy + zdz2 * zdz2);
                    float aimDist = zoomAimFov > 20f ? 2.2f : zoomAimFov;
                    zooming = cdist < aimDist;
                }
                if (zooming)
                {
                    // genuine aim-down-sights: the vanilla camera zooms in - detected via fov.
                    // snap the eye onto the game camera's aim ray at head depth so that
                    // centre-screen is the true point of impact.
                    GTA.Native.Pointer cpx = typeof(float), cpy = typeof(float), cpz = typeof(float);
                    Function.Call("GET_CAM_POS", gc, cpx, cpy, cpz);
                    float cx = (float)cpx, cy = (float)cpy, cz = (float)cpz;
                    float depth = (head.X - cx) * fx + (head.Y - cy) * fy + (head.Z - cz) * fz;
                    if (depth < 0.3f) depth = 0.3f;
                    depth += eyeForward;
                    float sx = cx + fx * depth, sy = cy + fy * depth, sz = cz + fz * depth;
                    // snapBlend 1 = pure ballistic truth, lower = drift back toward natural head position
                    ex = head.X + (sx - head.X) * snapBlend;
                    ey = head.Y + (sy - head.Y) * snapBlend;
                    ez = head.Z + (sz - head.Z) * snapBlend;
                }
                else
                {
                    // on foot, unarmed or hip: pure head follow with capped velocity lead
                    Vector3 vel = me.Velocity;
                    float lx = vel.X * velocityLead, ly = vel.Y * velocityLead, lz = vel.Z * velocityLead;
                    float mag = (float)Math.Sqrt(lx * lx + ly * ly + lz * lz);
                    if (mag > leadCap && mag > 0.0001f)
                    {
                        float s = leadCap / mag;
                        lx *= s; ly *= s; lz *= s;
                    }
                    ex = head.X + fxh * eyeForward + lx;
                    ey = head.Y + fyh * eyeForward + ly;
                    ez = head.Z + eyeUp + lz;
                }
            }

            // vergence correction while armed: bullets fly along the game camera's aim ray and
            // pass through one exact point at vergenceDepth - rotate the view to centre that point
            dbgArmed = Armed(me);
            if (dbgArmed)
            {
                float azBefore = az;
                GTA.Native.Pointer cpx = typeof(float), cpy = typeof(float), cpz = typeof(float);
                Function.Call("GET_CAM_POS", gc, cpx, cpy, cpz);
                float gx = (float)cpx, gy = (float)cpy, gz2 = (float)cpz;
                float txv = gx + fx * vergenceDepth, tyv = gy + fy * vergenceDepth, tzv = gz2 + fz * vergenceDepth;
                float dx = txv - ex, dy = tyv - ey, dz = tzv - ez;
                float dl = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (dl > 0.001f)
                {
                    az = (float)(Math.Atan2(-dx, dy) * 180.0 / Math.PI);
                    ax = (float)(Math.Asin(dz / dl) * 180.0 / Math.PI);
                }
                dbgCorr = Norm180(az - azBefore);
            }
            else dbgCorr = 0f;

            // lateral calibration: shift eye perpendicular to aim (aimRight menu tunable)
            float rxv = (float)Math.Cos(h), ryv = (float)Math.Sin(h);
            if (!zooming) { ex += rxv * aimRight; ey += ryv * aimRight; }

            Function.Call("ACTIVATE_SCRIPTED_CAMS", true, true);
            Function.Call("SET_CAM_ACTIVE", cam, true);
            Function.Call("SET_CAM_POS", cam, ex, ey, ez);
            if (dbgArmed && !zooming) { az += aimYawDeg; ax += aimPitchDeg; }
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
