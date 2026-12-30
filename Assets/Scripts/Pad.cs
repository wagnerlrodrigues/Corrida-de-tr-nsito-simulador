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
    // Eixo combinado dos gatilhos (3o eixo): RT positivo, LT negativo
    // (confirmado no controle generico do Wagner; o sinal anterior invertia).
    public static void TriggersXbox(float combined, out float throttle, out float brake)
    {
        throttle = Mathf.Clamp01(combined);
        brake = Mathf.Clamp01(-combined);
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
    public int Confirm, Back, Punch, Camera, Gps, Horn, Pause, Run, AltGps, Rescue, Phone;
    public int Choice1, Choice2, Choice3;
    public bool PlayStation;
    public static PadMap ForName(string name)
    {
        if (PadMath.IsPlayStationName(name))
            // PS: Quadrado0 X1 Circulo2 Triangulo3 L1=4 R1=5 L2=6 R2=7 Share8 Options9 L3=10
            return new PadMap
            {
                PlayStation = true, Confirm = 1, Back = 2, Punch = 0, Camera = 3,
                Gps = 4, Horn = 5, Pause = 9, Run = 10, AltGps = 8, Rescue = 10, Phone = 11, // L3/R3
                Choice1 = 1, Choice2 = 0, Choice3 = 3
            };
        // Xbox/generico: A0 B1 X2 Y3 LB4 RB5 Back6 Start7 LS8 RS9
        return new PadMap
        {
            PlayStation = false, Confirm = 0, Back = 1, Punch = 2, Camera = 3,
            Gps = 4, Horn = 5, Pause = 7, Run = 8, AltGps = 6, Rescue = 8, Phone = 9, // LS/RS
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
    public static string RescueLabel { get { return Map.PlayStation ? "L3" : "LS"; } }

    static float Axis(string name)
    {
        try { return Input.GetAxisRaw(name); } catch { return 0f; }
    }
    // Eixos varridos pela calibracao (indices 0..9 = eixos 1..10 do Unity).
    public static readonly string[] AxisNames = {
        "PadLX", "PadLY", "PadAxis2", "PadAxis3", "PadAxis4",
        "PadAxis5", "PadAxis6", "PadAxis7", "PadAxis8", "PadAxis9" };
    public static float[] ReadAllAxes()
    {
        var v = new float[AxisNames.Length];
        for (int i = 0; i < v.Length; i++) v[i] = Axis(AxisNames[i]);
        return v;
    }
    public static bool[] ReadAllButtons()
    {
        var b = new bool[20];
        for (int i = 0; i < b.Length; i++) b[i] = Input.GetKey(KeyCode.JoystickButton0 + i);
        return b;
    }

    // ---- Calibracao salva (controle generico) ----
    static bool calibLoaded;
    public static bool IsCalibrated { get { LoadCalibration(); return calibOn; } }
    static bool calibOn;
    static bool gasIsAxis, brakeIsAxis;
    static int gasIdx, brakeIdx, confirmBtn = -1, backBtn = -1, steerAxis = -1;
    static float gasSign = 1f, brakeSign = 1f, gasRest, brakeRest, steerMul = 1f;
    static void LoadCalibration()
    {
        if (calibLoaded) return;
        calibLoaded = true;
        calibOn = PlayerPrefs.GetInt("pad_calibrated", 0) == 1;
        if (!calibOn) return;
        gasIsAxis = PlayerPrefs.GetInt("pad_gas_axis", 1) == 1;
        gasIdx = PlayerPrefs.GetInt("pad_gas_idx", 2);
        gasSign = PlayerPrefs.GetFloat("pad_gas_sign", 1f);
        gasRest = PlayerPrefs.GetFloat("pad_gas_rest", 0f);
        brakeIsAxis = PlayerPrefs.GetInt("pad_brake_axis", 1) == 1;
        brakeIdx = PlayerPrefs.GetInt("pad_brake_idx", 2);
        brakeSign = PlayerPrefs.GetFloat("pad_brake_sign", -1f);
        brakeRest = PlayerPrefs.GetFloat("pad_brake_rest", 0f);
        confirmBtn = PlayerPrefs.GetInt("pad_confirm_btn", -1);
        backBtn = PlayerPrefs.GetInt("pad_back_btn", -1);
        steerAxis = PlayerPrefs.GetInt("pad_steer_axis", -1);
        steerMul = PlayerPrefs.GetFloat("pad_steer_mul", 1f);
    }
    public static void SaveCalibration(bool gAxis, int gIdx, float gSign, float gRest,
        bool bAxis, int bIdx, float bSign, float bRest, int confirm, int back,
        int steerAx, float steerMultiplier)
    {
        calibLoaded = true; calibOn = true;
        gasIsAxis = gAxis; gasIdx = gIdx; gasSign = gSign; gasRest = gRest;
        brakeIsAxis = bAxis; brakeIdx = bIdx; brakeSign = bSign; brakeRest = bRest;
        confirmBtn = confirm; backBtn = back; steerAxis = steerAx; steerMul = steerMultiplier;
        PlayerPrefs.SetInt("pad_calibrated", 1);
        PlayerPrefs.SetInt("pad_gas_axis", gAxis ? 1 : 0);
        PlayerPrefs.SetInt("pad_gas_idx", gIdx);
        PlayerPrefs.SetFloat("pad_gas_sign", gSign);
        PlayerPrefs.SetFloat("pad_gas_rest", gRest);
        PlayerPrefs.SetInt("pad_brake_axis", bAxis ? 1 : 0);
        PlayerPrefs.SetInt("pad_brake_idx", bIdx);
        PlayerPrefs.SetFloat("pad_brake_sign", bSign);
        PlayerPrefs.SetFloat("pad_brake_rest", bRest);
        PlayerPrefs.SetInt("pad_confirm_btn", confirm);
        PlayerPrefs.SetInt("pad_back_btn", back);
        PlayerPrefs.SetInt("pad_steer_axis", steerAx);
        PlayerPrefs.SetFloat("pad_steer_mul", steerMultiplier);
        PlayerPrefs.Save();
    }
    public static void ClearCalibration()
    {
        calibLoaded = true; calibOn = false;
        confirmBtn = -1; backBtn = -1; steerAxis = -1;
        PlayerPrefs.SetInt("pad_calibrated", 0);
        PlayerPrefs.Save();
    }
    public static string CalibrationSummary
    {
        get
        {
            LoadCalibration();
            if (!calibOn) return "padrao (" + LayoutLabel + ")";
            return "calibrado: acelerar=" + (gasIsAxis ? "eixo " + (gasIdx + 1) : "botao " + gasIdx) +
                   " frear=" + (brakeIsAxis ? "eixo " + (brakeIdx + 1) : "botao " + brakeIdx) +
                   " confirmar=botao " + confirmBtn + " voltar=botao " + backBtn;
        }
    }
    static bool BtnDown(int idx) { return Input.GetKeyDown(KeyCode.JoystickButton0 + idx); }
    static bool BtnHeld(int idx) { return Input.GetKey(KeyCode.JoystickButton0 + idx); }

    // --- Analogicos ---
    public static float Steer
    {
        get
        {
            LoadCalibration();
            if (calibOn && steerAxis >= 0)
                return PadMath.SteerCurve(Axis(AxisNames[steerAxis]) * steerMul);
            return PadMath.SteerCurve(Axis("PadLX"));
        }
    }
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
        LoadCalibration();
        if (calibOn)
        {
            // Bindings calibrados pelo jogador (qualquer controle generico).
            throttle = PadCalib.BindingValue(gasIsAxis,
                gasIsAxis ? Axis(AxisNames[gasIdx]) : 0f, gasRest, gasSign,
                !gasIsAxis && BtnHeld(gasIdx));
            brake = PadCalib.BindingValue(brakeIsAxis,
                brakeIsAxis ? Axis(AxisNames[brakeIdx]) : 0f, brakeRest, brakeSign,
                !brakeIsAxis && BtnHeld(brakeIdx));
            if (throttle < 0.04f) throttle = 0f;
            if (brake < 0.04f) brake = 0f;
            return;
        }
        if (Map.PlayStation)
        {
            PadMath.TriggersPS(Axis("PadAxis3"), Axis("PadAxis4"), out throttle, out brake);
            if (BtnHeld(7)) throttle = 1f; // R2 digital (alguns drivers)
            if (BtnHeld(6)) brake = 1f;    // L2 digital
            // V7: analogico direito e da CAMERA de rotacao (sem reserva de pedal).
        }
        else
        {
            // Padrao: 3o eixo combinado (RT positivo / LT negativo).
            // Nao usamos os eixos separados 9/10: em controle generico eles
            // podem vir trocados e inverteriam o pedal. Quem tiver problema
            // usa a tela "Calibrar controle" do menu.
            PadMath.TriggersXbox(Axis("PadAxis2"), out throttle, out brake);
            // V7: analogico direito e da CAMERA de rotacao (sem reserva de pedal).
        }
        if (throttle < 0.04f) throttle = 0f;
        if (brake < 0.04f) brake = 0f;
    }

    // Analogico DIREITO (camera de rotacao V7). Xbox/generico: eixos 4/5
    // (PadAxis3/PadAxis4); PlayStation: eixo 3 = RX (PadAxis2), eixo 6 = RY
    // (PadAxis5). Se a calibracao do controle generico amarrou algum desses
    // eixos a acelerar/frear/virar, o componente e zerado (sem conflito).
    public static Vector2 RightStick
    {
        get
        {
            LoadCalibration();
            int ix = Map.PlayStation ? 2 : 3;
            int iy = Map.PlayStation ? 5 : 4;
            float x = PadMath.Deadzone(Axis(AxisNames[ix]), 0.15f);
            float y = -PadMath.Deadzone(Axis(AxisNames[iy]), 0.15f); // cima = +1
            if (calibOn)
            {
                if (steerAxis == ix || (gasIsAxis && gasIdx == ix) || (brakeIsAxis && brakeIdx == ix)) x = 0f;
                if (steerAxis == iy || (gasIsAxis && gasIdx == iy) || (brakeIsAxis && brakeIdx == iy)) y = 0f;
            }
            Vector2 v = new Vector2(x, y);
            return v.magnitude > 1f ? v.normalized : v;
        }
    }

    // --- Botoes (contextuais, mesmo significado nos dois layouts) ---
    public static bool ConfirmDown { get { LoadCalibration(); return BtnDown(calibOn && confirmBtn >= 0 ? confirmBtn : Map.Confirm); } }
    public static bool BackDown { get { LoadCalibration(); return BtnDown(calibOn && backBtn >= 0 ? backBtn : Map.Back); } }
    public static bool InteractDown { get { return ConfirmDown; } }
    public static bool ExitCarDown { get { return BackDown; } }
    public static bool PunchDown { get { return BtnDown(Map.Punch); } }
    public static bool HandbrakeHeld { get { return BtnHeld(Map.Punch); } } // X/Quadrado dirigindo
    public static bool CameraDown { get { return BtnDown(Map.Camera); } }
    public static bool GpsDown { get { return BtnDown(Map.Gps) || BtnDown(Map.AltGps); } }
    public static bool HornDown { get { return BtnDown(Map.Horn); } }
    public static bool RescueDown { get { return BtnDown(Map.Rescue); } }
    public static bool PhoneDown { get { return BtnDown(Map.Phone); } } // clique analogico direito: celular (V9)
    public static bool PauseDown { get { return BtnDown(Map.Pause); } }
    public static bool RunHeld { get { return BtnHeld(Map.Run) || BtnHeld(Map.Gps); } }
    public static bool MenuStartDown { get { return ConfirmDown || BtnDown(Map.Pause); } }
    // Escolhas do dialogo de acidente: 1 desculpas / 2 culpar / 3 policia (0 = nenhuma)
    public static int DialogueChoiceDown
    {
        get
        {
            if (ConfirmDown) return 1;
            if (BtnDown(Map.Choice2)) return 2;
            if (BtnDown(Map.Choice3)) return 3;
            return 0;
        }
    }
}

// Deteccao p/ tela de calibracao (funcoes puras, testaveis com valores simulados).
public static class PadCalib
{
    // Maior desvio de eixo em relacao a linha de base; true se passar do limiar.
    public static bool DetectAxis(float[] values, float[] baseline, float threshold,
        out int index, out float sign, out float magnitude)
    {
        index = -1; sign = 0f; magnitude = 0f;
        for (int i = 0; i < values.Length; i++)
        {
            float d = values[i] - baseline[i];
            if (Mathf.Abs(d) > magnitude) { magnitude = Mathf.Abs(d); index = i; sign = Mathf.Sign(d); }
        }
        return index >= 0 && magnitude >= threshold;
    }
    // Primeiro botao apertado que nao estava apertado na linha de base.
    public static int DetectButton(bool[] pressed, bool[] baseline)
    {
        for (int i = 0; i < pressed.Length; i++)
            if (pressed[i] && (baseline == null || !baseline[i])) return i;
        return -1;
    }
    // Valor normalizado 0..1 de um gatilho calibrado (eixo ou botao).
    public static float BindingValue(bool isAxis, float axisValue, float rest, float sign, bool buttonHeld)
    {
        if (!isAxis) return buttonHeld ? 1f : 0f;
        float range = sign > 0 ? (1f - rest) : (rest + 1f);
        if (range < 0.2f) range = 0.2f;
        return Mathf.Clamp01((axisValue - rest) * sign / range);
    }
}
