using UnityEngine;

// Suporte completo a controle (gamepad) via Input legado do Unity.
// Xbox (Windows/XInput) e PlayStation (DualShock/DualSense) tem indices de
// botao/eixo diferentes: o layout e detectado pelo nome do controle e a
// interpretacao fica em funcoes puras (testaveis com valores simulados).
// A posicao fisica dos botoes pode variar por modelo/driver.
public static class PadMath
{
    // Deadzone com reescala: abaixo dela = 0, acima cresce suave ate 1.
    public static float Deadzone(float v, float dz = 0.18f)
    {
        float a = Mathf.Abs(v);
        if (a < dz) return 0f;
        return Mathf.Sign(v) * Mathf.Clamp01((a - dz) / (1f - dz));
    }
    // Curva de direcao: preciso no centro, total no fim do curso.
    public static float SteerCurve(float v)
    {
        float d = Deadzone(v, 0.16f);
        return Mathf.Sign(d) * Mathf.Pow(Mathf.Abs(d), 1.35f);
    }
    // Xbox: eixo combinado dos gatilhos (LT positivo, RT negativo).
    public static void TriggersXbox(float combined, out float throttle, out float brake)
    {
        throttle = Mathf.Clamp01(-combined);
        brake = Mathf.Clamp01(combined);
    }
    // PlayStation: gatilhos em eixos separados, -1 solto .. +1 apertado.
    public static void TriggersPS(float ltRaw, float rtRaw, out float throttle, out float brake)
    {
        throttle = Mathf.Clamp01((rtRaw + 1f) / 2f);
        brake = Mathf.Clamp01((ltRaw + 1f) / 2f);
    }
    public static bool IsPlayStationName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        string n = name.ToLowerInvariant();
        return n.Contains("wireless controller") || n.Contains("dualshock") ||
               n.Contains("dualsense") || n.Contains("playstation") || n.Contains("sony");
    }
}

// Indices de botao por layout (KeyCode.JoystickButtonN).
public struct PadMap
{
    public int Confirm, Back, Punch, Camera, Gps, Horn, Pause, Run, AltGps;
    public int Choice1, Choice2, Choice3;
    public bool PlayStation;
    public static PadMap ForName(string name)
    {
        if (PadMath.IsPlayStationName(name))
            // PS: Quadrado0 X1 Circulo2 Triangulo3 L1=4 R1=5 L2=6 R2=7 Share8 Options9 L3=10
            return new PadMap
            {
                PlayStation = true, Confirm = 1, Back = 2, Punch = 0, Camera = 3,
                Gps = 4, Horn = 5, Pause = 9, Run = 10, AltGps = 8,
                Choice1 = 1, Choice2 = 0, Choice3 = 3
            };
        // Xbox/generico: A0 B1 X2 Y3 LB4 RB5 Back6 Start7 LS8 RS9
        return new PadMap
        {
            PlayStation = false, Confirm = 0, Back = 1, Punch = 2, Camera = 3,
            Gps = 4, Horn = 5, Pause = 7, Run = 8, AltGps = 6,
            Choice1 = 0, Choice2 = 2, Choice3 = 3
        };
    }
}

public static class Pad
{
    static string cachedName; static float cacheT = -10f;
    public static string ControllerName
    {
        get
        {
            if (Time.time - cacheT > 2f)
            {
                cacheT = Time.time; cachedName = null;
                foreach (string n in Input.GetJoystickNames())
                    if (!string.IsNullOrEmpty(n)) { cachedName = n; break; }
            }
            return cachedName;
        }
    }
    public static bool Connected { get { return ControllerName != null; } }
    public static PadMap Map { get { return PadMap.ForName(ControllerName); } }
    public static string LayoutLabel { get { return Map.PlayStation ? "PlayStation" : "Xbox"; } }
    // Rotulos p/ HUD/prompts conforme o layout
    public static string ConfirmLabel { get { return Map.PlayStation ? "X" : "A"; } }
    public static string BackLabel { get { return Map.PlayStation ? "Circulo" : "B"; } }

    static float Axis(string name)
    {
        try { return Input.GetAxisRaw(name); } catch { return 0f; }
    }
    static bool BtnDown(int idx) { return Input.GetKeyDown(KeyCode.JoystickButton0 + idx); }
    static bool BtnHeld(int idx) { return Input.GetKey(KeyCode.JoystickButton0 + idx); }

    // --- Analogicos ---
    public static float Steer { get { return PadMath.SteerCurve(Axis("PadLX")); } }
    public static Vector2 MoveStick
    {
        get
        {
            Vector2 v = new Vector2(PadMath.Deadzone(Axis("PadLX")), PadMath.Deadzone(Axis("PadLY")));
            return v.magnitude > 1f ? v.normalized : v;
        }
    }
    // RT acelera, LT freia/re. Reserva: analogico direito p/ cima/baixo.
    public static void Pedals(out float throttle, out float brake)
    {
        if (Map.PlayStation)
        {
            PadMath.TriggersPS(Axis("PadAxis3"), Axis("PadAxis4"), out throttle, out brake);
            if (BtnHeld(7)) throttle = 1f; // R2 digital (alguns drivers)
            if (BtnHeld(6)) brake = 1f;    // L2 digital
            float ry = PadMath.Deadzone(Axis("PadAxis5"));
            if (ry > 0.1f) throttle = Mathf.Max(throttle, ry);
            if (ry < -0.1f) brake = Mathf.Max(brake, -ry);
        }
        else
        {
            PadMath.TriggersXbox(Axis("PadAxis2"), out throttle, out brake);
            // Gatilhos separados (eixos 9/10) quando o driver os expoe
            float rt = Axis("PadAxis9"), lt = Axis("PadAxis8");
            if (rt > 0.12f) throttle = Mathf.Max(throttle, Mathf.Clamp01(rt));
            if (lt > 0.12f) brake = Mathf.Max(brake, Mathf.Clamp01(lt));
            float ry = PadMath.Deadzone(Axis("PadAxis4")); // analogico direito Y
            if (ry > 0.1f) throttle = Mathf.Max(throttle, ry);
            if (ry < -0.1f) brake = Mathf.Max(brake, -ry);
        }
        if (throttle < 0.04f) throttle = 0f;
        if (brake < 0.04f) brake = 0f;
    }

    // --- Botoes (contextuais, mesmo significado nos dois layouts) ---
    public static bool ConfirmDown { get { return BtnDown(Map.Confirm); } }
    public static bool BackDown { get { return BtnDown(Map.Back); } }
    public static bool InteractDown { get { return BtnDown(Map.Confirm); } }
    public static bool ExitCarDown { get { return BtnDown(Map.Back); } }
    public static bool PunchDown { get { return BtnDown(Map.Punch); } }
    public static bool HandbrakeHeld { get { return BtnHeld(Map.Punch); } } // X/Quadrado dirigindo
    public static bool CameraDown { get { return BtnDown(Map.Camera); } }
    public static bool GpsDown { get { return BtnDown(Map.Gps) || BtnDown(Map.AltGps); } }
    public static bool HornDown { get { return BtnDown(Map.Horn); } }
    public static bool PauseDown { get { return BtnDown(Map.Pause); } }
    public static bool RunHeld { get { return BtnHeld(Map.Run) || BtnHeld(Map.Gps); } }
    public static bool MenuStartDown { get { return BtnDown(Map.Confirm) || BtnDown(Map.Pause); } }
    // Escolhas do dialogo de acidente: 1 desculpas / 2 culpar / 3 policia (0 = nenhuma)
    public static int DialogueChoiceDown
    {
        get
        {
            if (BtnDown(Map.Choice1)) return 1;
            if (BtnDown(Map.Choice2)) return 2;
            if (BtnDown(Map.Choice3)) return 3;
            return 0;
        }
    }
}
