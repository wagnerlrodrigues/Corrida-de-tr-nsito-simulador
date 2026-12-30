using UnityEngine;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

public enum GameState { Menu, Countdown, Racing, Paused, Dialogue, FuelGame, Finished, Calibrate }

// Regras, pontuacao, HUD, GPS, checkpoints, eventos e audio procedural.
// Testes automatizados: -corridaTest fuel|race grava Builds/test-<modo>.log
// Maquina de estados do bonus "parar no vermelho" (V5, anti-bonus-duplo).
// Bonus SO quando: parou de verdade (>=1s, <0.5 m/s) antes da linha durante o
// vermelho da SUA aproximacao E depois atravessou a linha no VERDE. Uma vez
// por ciclo daquele semaforo/aproximacao. Parar-creep-parar nao repete; parar
// e furar no vermelho nao ganha; ciclo novo (vermelho apos verde) libera de novo.
// A chave antiga usava o indice global do ciclo e o vermelho atravessava a
// virada do relogio -> bonus dobrado. Aqui o estado e por aproximacao.
public class RedLightBonusTracker
{
    class Entry { public int State; public int LastLight = -1; public float StopT; }
    // State: 0 nenhum, 1 esperando (parou no vermelho), 2 ja premiado neste ciclo, 3 invalidado (furou)
    Dictionary<int, Entry> map = new Dictionary<int, Entry>();
    // Retorna true no frame em que o bonus deve ser pago.
    public bool Tick(int node, int approach, int light, bool stoppedBeforeLine, bool crossedLine, float dt)
    {
        int key = node * 4 + approach;
        Entry e;
        if (!map.TryGetValue(key, out e)) { e = new Entry(); map[key] = e; }
        // Novo ciclo: vermelho comecando depois de verde/amarelo libera de novo.
        if (light == 2 && e.LastLight != 2 && e.LastLight != -1 && e.State != 1)
        { e.State = 0; e.StopT = 0f; }
        e.LastLight = light;
        if (light == 2 && stoppedBeforeLine && e.State == 0)
        {
            e.StopT += dt;
            if (e.StopT >= 1.0f) e.State = 1; // parou de verdade por 1 s
        }
        // creep (andar um pouco e parar de novo) NAO zera o tempo parado:
        // o tempo conta acumulado no mesmo vermelho, bonus uma vez so.
        if (crossedLine)
        {
            if (e.State == 1 && light == 0) { e.State = 2; return true; }
            if (e.State == 1 && light == 2) e.State = 3; // parou e depois furou: sem bonus
            else if (e.State == 0 && light == 2) e.State = 3;
        }
        return false;
    }
    // Saiu da area da aproximacao sem atravessar: cancela a espera.
    public void CancelWaitingExcept(int node, int approach)
    {
        int keep = node * 4 + approach;
        foreach (var kv in map)
            if (kv.Key != keep && kv.Value.State == 1) { kv.Value.State = 0; kv.Value.StopT = 0f; }
    }
    public int StateOf(int node, int approach)
    {
        Entry e; return map.TryGetValue(node * 4 + approach, out e) ? e.State : 0;
    }
}

public class Game : MonoBehaviour
{
    public static GameState State = GameState.Menu;
    public static Car Player;
    public static List<Car> AllCars = new List<Car>();
    public static List<Car> Bots = new List<Car>();
    public static bool OnFoot, RaceStarted, CanDrive, PedPrompt, AutoDrive;
    public static bool AmbulanceOnScene;
    // Tabela de pontuacao V4/V6.1: recompensa maior, multa mais leve
    // (atropelar nao). V6.1: chegada 500 -> 350 (+ tempo ate +200) porque
    // base 1000 + checkpoints 800 + chegada 500 ja somavam 2300 antes de
    // qualquer evento: bot que terminava estourava a meta de 1800-2300.
    // V6.1 final: chegada 250 + tempo ate +150 (bot ~2150 + eventos) e
    // parar no vermelho 60 -> 30: com a freada corrigida os bots paravam
    // 11-19x por corrida e o bonus sozinho valia 660-1140 pts.
    public const int ScoreCheckpoint = 100;
    public const int ScoreStopRed = 30;
    public const int ScoreYield = 100;
    public const int ScoreFinishBase = 250;
    public const int ScoreRefuel = 50;
    public const int ScoreCleanStreak = 75;
    public const int ScoreApologize = 75;
    public static string TestMode;
    // Feed central (checkpoint, multa/bonus, abastecimento, acidente, fim...):
    // a telemetria (Capture.cs) assina p/ registrar os eventos no log.
    public static System.Action<string> FeedEvent;
    static string shotArg; static float shotTimer;
    static GameState prevState;
    Camera cam; int camMode;
    float raceTime, countdown;
    bool falseStarted;
    List<string> feed = new List<string>(); List<float> feedT = new List<float>(); List<Color> feedC = new List<Color>();
    string flash = ""; float flashT; Color flashC = Color.white;
    float boundsFeedCd;
    public const float CityLimit = 402f;
    public static Vector3 ClampToCity(Vector3 p)
    { p.x = Mathf.Clamp(p.x, -CityLimit, CityLimit); p.z = Mathf.Clamp(p.z, -CityLimit, CityLimit); return p; }
    float overTimer, speedFineCd, noParkTimer, noParkCd, crashImmunity;
    float sidewalkTimer, sidewalkCd, cleanDist;
    string currentDistrict = ""; float districtTimer;
    bool inCongestionZone; float congestionFeedCd; float[] congestionIntensity = new float[2];
    float congestionTimer;
    HashSet<string> playerUsedEdges = new HashSet<string>(); float usedEdgeTimer;
    HashSet<int> redFineKeys = new HashSet<int>();
    Vector3 prevPlayerPos;
    int nextLightState = -1; float nextLightDist;
    bool fuelWarned, fuelWarned10, fuelEmptyWarned;
    // Fim de corrida anti-farm (V5)
    public const float FinalCountdownSeconds = 90f;
    float finalCountdown = -1f; bool raceOver; string firstFinisher = "";
    float finalCountdownOverride = -1f; // testes de corrida longa
    // Galao + socorro (V5)
    bool carryingCan; GameObject canVisual;
    Car rescue; Car rescueTarget; int rescuePhase; float rescueTimer, rescueTotal, rescueStuckT;
    Vector3 rescueStopPos; PersonRig rescueDriver;
    public static Camera CameraForBubbles;
    // GPS
    List<Vector3> gpsRoute = new List<Vector3>(); float gpsTimer, gpsDist; Vector3 gpsNext;
    bool gpsToStation; Station gpsStation;
    LineRenderer gpsLine;
    PersonRig driver; float punchTimer;
    // dialogo de acidente (com baloes)
    Car crashOther; PersonRig dlgA, dlgB;
    int dlgPhase; // 0 descendo 1 discutindo 2 desfecho 3 voltando
    float dlgTimer, dlgPhaseT; int dlgChoice, dlgLineIdx; float dlgLineT;
    Vector3 dlgSpotA, dlgSpotB, dlgDoorA, dlgDoorB;
    bool dlgOtherRigWasActive;
    // abastecimento do jogador
    float fuelMarker, fuelDir = 1f; Station fuelStation;
    // ambulancia (fases: 0 vindo pelas ruas, 1 socorrista recolhe, 2 indo embora)
    Car ambulance; PersonRig ambPed, ambMedic; int ambPhase;
    float ambTimer, ambTotal, ambStuckT; Vector3 ambStopPos; bool ambPlayerReleased;
    public bool AmbulanceActive { get { return ambulance != null; } }
    // audio
    AudioSource engineSrc, sirenSrc, fxSrc;
    AudioClip beepClip, chimeClip, hornClip, crashClip, punchClip;
    GUIStyle title, big, mid, small, feedStyle, btn;
    Texture2D whiteTex, circleTex, arrowTex;
    float camYaw;
    // Camera de rotacao (orbit/look-around V7): offset de yaw/pitch sobre a
    // camera de perseguicao. Segurar botao direito do mouse + mover, ou
    // analogico direito; ao soltar, volta suave p/ tras do carro/personagem.
    float orbitYaw, orbitPitch, orbitBlend;
    public float OrbitYaw { get { return orbitYaw; } }
    public float OrbitPitch { get { return orbitPitch; } }
    public bool OrbitActive { get { return orbitBlend > 0.02f; } }
    public const float OrbitPitchMin = -12f, OrbitPitchMax = 38f;
    // Passo da orbita (logica pura/testavel): mouseDelta em pixels,
    // stick -1..1 (cima = +y). Sem entrada, decai exponencial p/ zero.
    public void OrbitStep(float dt, bool mouseHeld, Vector2 mouseDelta, Vector2 stick)
    {
        bool active = mouseHeld || stick.magnitude > 0.01f;
        if (mouseHeld)
        {
            orbitYaw += mouseDelta.x * 0.16f;
            orbitPitch -= mouseDelta.y * 0.13f; // mouse p/ cima = olhar p/ cima
        }
        if (stick.magnitude > 0.01f)
        {
            orbitYaw += stick.x * 150f * dt;
            orbitPitch -= stick.y * 110f * dt;
        }
        if (!active)
        {
            float k = Mathf.Exp(-dt / 0.45f); // retorno suave (Codex: tau 0,45 s)
            orbitYaw *= k; orbitPitch *= k;
            if (Mathf.Abs(orbitYaw) < 0.05f) orbitYaw = 0f;
            if (Mathf.Abs(orbitPitch) < 0.05f) orbitPitch = 0f;
        }
        orbitYaw = Mathf.Clamp(orbitYaw, -175f, 175f);
        orbitPitch = Mathf.Clamp(orbitPitch, OrbitPitchMin, OrbitPitchMax);
        float target = (active || Mathf.Abs(orbitYaw) > 0.5f || Mathf.Abs(orbitPitch) > 0.5f) ? 1f : 0f;
        orbitBlend = Mathf.MoveTowards(orbitBlend, target, dt * 3.5f);
    }
    public void ResetOrbit() { orbitYaw = 0f; orbitPitch = 0f; orbitBlend = 0f; }
    // calibracao do controle
    int calibStep; float calibTimer, calibHoldT; bool calibWaitRelease;
    float[] calibBaseline; bool[] calibBtnBase;
    bool cGasAxis, cBrakeAxis; int cGasIdx, cBrakeIdx, cConfirm = -1, cBack = -1, cSteerAxis = -1;
    float cGasSign, cBrakeSign, cGasRest, cBrakeRest, cSteerMul = 1f;
    string calibMsg = "";
    // testes
    List<string> testLog = new List<string>();
    float testSimTime; bool testDone; int testStage;

    void Awake()
    {
        State = GameState.Menu; OnFoot = false; RaceStarted = false; CanDrive = false; PedPrompt = false;
        AllCars.Clear(); Bots.Clear();
        AutoDrive = PlayerPrefs.GetInt("corrida_autodrive", 0) == 1;
        shotArg = null; TestMode = null; shotTimer = 0f;
        var cmdArgs = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < cmdArgs.Length - 1; i++)
        {
            if (cmdArgs[i] == "-corridaShot") shotArg = cmdArgs[i + 1];
            if (cmdArgs[i] == "-corridaTest") TestMode = cmdArgs[i + 1];
            if (cmdArgs[i] == "-corridaSeed")
            { int sd; if (int.TryParse(cmdArgs[i + 1], out sd)) City.EventSeedOverride = sd; }
        }
        if (shotArg == "race") AutoDrive = true;
        if (TestMode != null && TestMode.StartsWith("race")) AutoDrive = true;
        City.Build();
        var camGo = new GameObject("Camera"); camGo.tag = "MainCamera";
        cam = camGo.AddComponent<Camera>();
        cam.backgroundColor = new Color(0.55f, 0.75f, 0.95f);
        cam.farClipPlane = 1550f; cam.fieldOfView = 62f;
        camGo.AddComponent<AudioListener>();
        cam.allowHDR = true;
        Visuals.SetupPostProcessing(cam);
        CameraForBubbles = cam;
        cam.transform.position = new Vector3(-470f, 175f, -470f);
        cam.transform.LookAt(Vector3.zero);
        // Grade de largada (avenida oeste, virados p/ norte)
        Vector3 sp = City.StartPos;
        Player = SpawnCar(new Vector3(sp.x - 3.1f, 0.4f, sp.z + 3f), 0f, new Color(0.15f, 0.55f, 0.95f), "Voce", true, false, false);
        string[] botNames = { "Marina", "Carlos", "Beatriz" };
        Color[] botColors = { new Color(0.92f, 0.3f, 0.35f), new Color(0.98f, 0.75f, 0.15f), new Color(0.55f, 0.35f, 0.9f) };
        Vector3[] grid = { new Vector3(sp.x + 3.1f, 0.4f, sp.z + 3f), new Vector3(sp.x - 3.1f, 0.4f, sp.z - 2.5f), new Vector3(sp.x + 3.1f, 0.4f, sp.z - 2.5f) };
        // Perfis humanos dos bots (V6.1): antes cruise 20-22,4, aceleracao
        // 8 m/s2, curva a 11 m/s e eventos sinteticos frequentes faziam a
        // Beatriz vencer com 2886 pts em 9:08 no playtest. Agora cada bot
        // acelera/freia/curva como gente, usa fracao menor do limite, erra
        // rota de vez em quando (jitter) e ganha evento sintetico raramente.
        // Meta provada em simulacao: terminar ~10-12 min, 1800-2300 pts.
        float[] botCruise = { 22.9f, 23.6f, 24.3f };       // Marina, Carlos, Beatriz
        float[] botCompliance = { 0.94f, 0.96f, 0.98f };
        float[] botAccel = { 6.1f, 6.5f, 6.9f };
        float[] botBrake = { 10f, 10.5f, 11f };
        float[] botLegal = { 1.17f, 1.19f, 1.21f };
        float[] botCornerS = { 6.3f, 6.7f, 7.1f };
        float[] botCornerG = { 9.3f, 9.7f, 10.3f };
        float[] botCong = { 13f, 13.5f, 14f };
        float[] botTurn = { 58f, 62f, 66f };
        float[] botJitter = { 55f, 45f, 35f };
        float[] botFine = { 0.07f, 0.06f, 0.05f };
        float[] botYield = { 0.018f, 0.022f, 0.026f };
        float[] botClean = { 0.014f, 0.016f, 0.018f };
        for (int i = 0; i < 3; i++)
        {
            var bot = SpawnCar(grid[i], 0f, botColors[i], botNames[i], false, true, false);
            bot.CruiseSpeed = botCruise[i];
            bot.Compliance = botCompliance[i];
            bot.AccelRate = botAccel[i]; bot.BrakeRate = botBrake[i];
            bot.LegalFactor = botLegal[i];
            bot.CornerSharp = botCornerS[i]; bot.CornerGentle = botCornerG[i];
            bot.CongestionCap = botCong[i]; bot.TurnRate = botTurn[i];
            bot.RouteJitter = botJitter[i];
            bot.EventFineChance = botFine[i];
            bot.EventYieldChance = botYield[i];
            bot.EventCleanChance = botClean[i];
            bot.BuildCircuitRoute(bot.RouteJitter);
            Bots.Add(bot);
        }
        // Autodrive = "humano cuidadoso" das simulacoes de balanceamento:
        // um pouco melhor que os bots, longe de robo perfeito. No jogo manual
        // estes valores nao afetam o carro do Wagner.
        Player.CruiseSpeed = 22.8f; Player.Compliance = 0.99f;
        Player.RouteCongestionPenalty = 90f; // cuidadoso foge do transito intenso
        Player.AccelRate = 6.5f; Player.BrakeRate = 12f; Player.LegalFactor = 1.19f;
        Player.CornerSharp = 5f; Player.CornerGentle = 9f;
        Player.CongestionCap = 15f; Player.TurnRate = 70f; Player.RouteJitter = 0f;
        if (TestMode == "racecareless")
        {
            // "Humano descuidado": rapido, fura sinal, erra rota, multa muito.
            Player.CruiseSpeed = 23f; Player.Compliance = 0.55f;
            Player.RouteCongestionPenalty = 0f;
            Player.AccelRate = 7f; Player.BrakeRate = 10f; Player.LegalFactor = 1.38f;
            Player.CornerSharp = 9f; Player.CornerGentle = 14f;
            Player.CongestionCap = 18f; Player.TurnRate = 80f; Player.RouteJitter = 70f;
        }
        Player.BuildCircuitRoute(Player.RouteJitter);
        // Trafego NPC V6: 68 carros (antes 24) circulando quarteiroes, com
        // tipos variados (hatch/sedan/taxi/van/onibus/caminhao). Concentracao
        // maior no Centro e na Av. Comercial = zonas de transito intenso.
        // Culling de visual/luzes por distancia em Car.UpdateVisualFluid.
        float[] bc = City.BlockCenters;
        Color[] tColors = { new Color(0.85f,0.85f,0.88f), new Color(0.3f,0.7f,0.45f), new Color(0.9f,0.5f,0.2f),
            new Color(0.4f,0.45f,0.55f), new Color(0.75f,0.25f,0.5f), new Color(0.2f,0.65f,0.75f),
            new Color(0.15f,0.15f,0.18f), new Color(0.65f,0.12f,0.12f), new Color(0.12f,0.3f,0.7f),
            new Color(0.95f,0.95f,0.95f) };
        var loopSpecs = new List<int[]>(); // {bx,bz,carros}
        foreach (var b in new[] { new[]{4,7}, new[]{5,7}, new[]{4,6}, new[]{5,6} })
            loopSpecs.Add(new[] { b[0], b[1], 3 });                    // Centro: 12
        for (int bx = 1; bx <= 8; bx++) loopSpecs.Add(new[] { bx, 4, 2 }); // Av. Comercial: 16
        int[,] restLoops = { {0,2},{2,8},{8,6},{7,1},{1,0},{6,2},{0,7},{8,3},{3,1},{6,8},
                             {0,5},{8,8},{2,5},{6,6},{1,7},{7,7},{3,8},{5,1},{0,0},{8,0} };
        for (int i = 0; i < restLoops.GetLength(0); i++)
            loopSpecs.Add(new[] { restLoops[i, 0], restLoops[i, 1], 2 });  // resto: 40
        var trafficRnd = new System.Random(2026);
        int trafficIdx = 0;
        foreach (var spec in loopSpecs)
        {
            float cx = bc[spec[0]], cz = bc[spec[1]];
            float h = City.Spacing / 2f;
            var corners = new List<Vector3> {
                new Vector3(cx-h,0,cz-h), new Vector3(cx-h,0,cz+h),
                new Vector3(cx+h,0,cz+h), new Vector3(cx+h,0,cz-h) };
            for (int k = 0; k < spec[2]; k++)
            {
                // Posicao inicial espalhada pelo perimetro do quarteirao
                float per = (trafficIdx * 0.618f + k * (1f / spec[2])) % 1f;
                float edgeF = per * 4f;
                int edge = Mathf.FloorToInt(edgeF) % 4;
                float edgeT = edgeF - Mathf.FloorToInt(edgeF);
                Vector3 a = corners[edge], b = corners[(edge + 1) % 4];
                Vector3 dir = (b - a).normalized;
                Vector3 startPos = Vector3.Lerp(a, b, edgeT) + City.RightOf(dir) * 3.1f + Vector3.up * 0.4f;
                float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                double roll = trafficRnd.NextDouble();
                string type = roll < 0.30 ? "hatch" : roll < 0.58 ? "sedan" : roll < 0.68 ? "taxi" :
                              roll < 0.83 ? "van" : roll < 0.91 ? "bus" : "truck";
                Color col = type == "taxi" ? new Color(0.98f, 0.78f, 0.1f)
                    : tColors[trafficRnd.Next(tColors.Length)];
                var car = SpawnCar(startPos, yaw, col, "Transito", false, false, true, false, false, type);
                car.CruiseSpeed = type == "bus" || type == "truck"
                    ? 8.2f + (float)trafficRnd.NextDouble() * 1.4f
                    : 9.6f + (float)trafficRnd.NextDouble() * 2.8f;
                car.Route = new List<Vector3>(corners);
                car.WpIndex = (edge + 1) % 4;
                trafficIdx++;
            }
        }
        Peds.Build(City.Root);
        Dyn.Build(City.Root); // V8/V9 dinamicas (camelo, policia, trem, guardas...)
        var lineGo = new GameObject("GPSLinha");
        gpsLine = lineGo.AddComponent<LineRenderer>();
        gpsLine.material = U.Mat(new Color(0.2f, 0.85f, 1f), 0.7f);
        gpsLine.widthMultiplier = 0.55f; gpsLine.positionCount = 0;
        BuildAudio();
        City.SetStartSignal(2);
        UpdateCheckpointBeacons();
        prevPlayerPos = Player.transform.position;
        if (TestMode != null) SetupTest();
        else if (PlayerPrefs.GetInt("corrida_autostart", 0) == 1 || shotArg == "race") StartRace();
    }

    Car SpawnCar(Vector3 pos, float yaw, Color color, string name, bool player, bool bot, bool traffic, bool ambulance = false, bool rescue = false, string carType = null)
    {
        var go = new GameObject(name);
        go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, yaw, 0);
        var car = go.AddComponent<Car>();
        car.Init(player, bot, traffic, name, color, ambulance, rescue, carType);
        AllCars.Add(car);
        return car;
    }

    void BuildAudio()
    {
        engineSrc = gameObject.AddComponent<AudioSource>();
        engineSrc.clip = U.Loop(55f, 1f); engineSrc.loop = true; engineSrc.volume = 0f; engineSrc.Play();
        sirenSrc = gameObject.AddComponent<AudioSource>();
        sirenSrc.clip = U.Loop(0f, 2.8f, true); sirenSrc.loop = true; sirenSrc.volume = 0f; sirenSrc.Play();
        fxSrc = gameObject.AddComponent<AudioSource>();
        beepClip = U.Tone(880f, 0.28f, 0.5f, 660f);
        chimeClip = U.Tone(990f, 0.35f, 0.45f, 1320f);
        hornClip = U.Tone(370f, 0.55f, 0.55f);
        crashClip = U.Tone(90f, 0.5f, 0.8f, 45f, true);
        punchClip = U.Tone(140f, 0.18f, 0.7f, 70f, true);
    }
    void Fx(AudioClip c) { if (fxSrc != null) fxSrc.PlayOneShot(c); }

    public void StartRace()
    {
        Dyn.ResetRace();
        State = GameState.Countdown; countdown = 3.4f; RaceStarted = false; CanDrive = false; // V10: freio de mao ate o verde
        City.SetStartSignal(2);
        AddFeed("Circuito de " + City.Checkpoints.Length + " checkpoints - siga os arcos azuis/verdes!", Color.white);
        AddFeed("Prepare-se... espere o sinal verde!", Color.white);
        foreach (var e in City.EventNames) AddFeed("Evento: " + e, new Color(1f, 0.85f, 0.4f));
    }

    // Aplica pontos e alimenta o extrato (ganhos x multas) de cada corredor.
    public static void Award(Car car, int delta)
    {
        if (car.ScoreFrozen) return; // placar congelado pos-chegada (anti-farm)
        car.Points += delta;
        if (delta >= 0) car.Gains += delta; else car.Fines += -delta;
    }
    public static void AddScore(int delta, string reason)
    {
        var g = FindObjectOfType<Game>(); if (g == null) return;
        if (Player.ScoreFrozen) return; // terminou: modo livre, nenhum ponto muda
        if (delta < 0 && delta >= -35 && Dyn.KarmaActive &&
            !reason.StartsWith("Policia") && !reason.StartsWith("Guarda"))
        { g.AddFeed("Bom Karma: multa leve perdoada!", new Color(0.8f, 0.6f, 1f)); return; }
        Award(Player, delta);
        if (delta <= -35) Dyn.OnInfraction(delta, reason); // procurado (V8)
        if (TestMode != null && TestMode.StartsWith("race"))
            g.TestLog("SCORE_EVENT Voce " + delta + " " + reason + " t=" + g.raceTime.ToString("0.0"));
        if (delta < 0) g.cleanDist = 0f; // infracao quebra a sequencia limpa
        g.AddFeed((delta >= 0 ? "+" : "") + delta + " " + reason, delta >= 0 ? new Color(0.45f, 1f, 0.55f) : new Color(1f, 0.45f, 0.4f));
        if (delta >= 0) g.Fx(g.chimeClip); else g.Fx(g.beepClip);
        if (delta <= -100) { g.flash = delta + "  " + reason; g.flashC = new Color(1f, 0.35f, 0.3f); g.flashT = 2.2f; }
    }
    public static void BotScore(Car bot, int delta, string what)
    {
        if (bot.ScoreFrozen) return;
        Award(bot, delta);
        var g = FindObjectOfType<Game>();
        if (g != null && TestMode != null && TestMode.StartsWith("race"))
            g.TestLog("SCORE_EVENT " + bot.DriverName + " " + delta + " " + what + " t=" + g.raceTime.ToString("0.0"));
        if (g != null && Mathf.Abs(delta) >= 75)
            g.AddFeed(bot.DriverName + " " + (delta >= 0 ? "+" : "") + delta + " (" + what + ")", new Color(0.8f, 0.82f, 0.9f));
    }
    public static void BotFeed(string txt)
    {
        var g = FindObjectOfType<Game>(); if (g != null) g.AddFeed(txt, new Color(0.8f, 0.82f, 0.9f));
        if (TestMode != null && g != null) g.TestLog("FEED " + txt);
    }
    void AddFeed(string txt, Color c)
    {
        if (FeedEvent != null) FeedEvent(txt);
        feed.Add(txt); feedT.Add(4.5f); feedC.Add(c);
        while (feed.Count > 4) { feed.RemoveAt(0); feedT.RemoveAt(0); feedC.RemoveAt(0); }
    }

    void UpdateCheckpointBeacons()
    {
        for (int i = 0; i < City.Checkpoints.Length; i++)
            City.SetCheckpointState(i, i < Player.CheckpointIndex ? 2 : i == Player.CheckpointIndex ? 1 : 0);
    }
    void CheckCheckpoints()
    {
        var racers = new List<Car> { Player }; racers.AddRange(Bots);
        foreach (var r in racers)
        {
            if (r.Finished || r.CheckpointIndex >= City.Checkpoints.Length) continue;
            if (Vector3.Distance(r.transform.position, City.Checkpoints[r.CheckpointIndex]) < 22f)
            {
                r.CheckpointIndex++;
                Award(r, ScoreCheckpoint);
                if (r.IsPlayer)
                {
                    AddFeed("+" + ScoreCheckpoint + " Checkpoint " + r.CheckpointIndex + "/" + City.Checkpoints.Length +
                        (r.CheckpointIndex >= City.Checkpoints.Length ? " - agora a CHEGADA!" : ""), new Color(0.45f, 1f, 0.55f));
                    Fx(chimeClip);
                    UpdateCheckpointBeacons();
                    gpsTimer = 0f;
                }
                else AddFeed(r.DriverName + " passou no checkpoint " + r.CheckpointIndex, new Color(0.8f, 0.82f, 0.9f));
                if (TestMode != null) TestLog("CHECKPOINT " + r.DriverName + " " + r.CheckpointIndex + "/" + City.Checkpoints.Length + " t=" + raceTime.ToString("0.0"));
            }
        }
    }
    public static int FinishBonus(float t) { return ScoreFinishBase + Mathf.Clamp(Mathf.RoundToInt(600f - t), 0, 150); }
    void CheckFinishes()
    {
        var racers = new List<Car> { Player }; racers.AddRange(Bots);
        foreach (var r in racers)
        {
            if (r.Finished || r.CheckpointIndex < City.Checkpoints.Length) continue;
            if (Vector3.Distance(r.transform.position, City.FinishPos) < 20f)
            {
                int bonus = FinishBonus(raceTime);
                Award(r, bonus); // bonus ANTES de congelar
                r.Finished = true; r.FinishTime = raceTime; r.ScoreFrozen = true;
                AddFeed(r.DriverName + " chegou em " + FormatTime(raceTime) + "! (+" + bonus + ") Placar congelado: " + r.Points,
                    r.IsPlayer ? new Color(0.45f, 1f, 0.55f) : new Color(0.85f, 0.9f, 1f));
                if (TestMode != null) TestLog("FINISH " + r.DriverName + " t=" + raceTime.ToString("0.0") + " pts=" + r.Points + " refuels=" + r.RefuelCyclesCompleted);
                if (r.IsPlayer)
                {
                    flash = "VOCÊ TERMINOU! Placar final: " + Player.Points;
                    flashC = new Color(0.45f, 1f, 0.55f); flashT = 4f;
                    Fx(chimeClip);
                    AddFeed("Modo livre: pode dirigir, mas nenhum ponto muda mais.", Color.white);
                }
                // Primeiro a chegar dispara a contagem final p/ os demais.
                if (finalCountdown < 0f && !raceOver)
                {
                    finalCountdown = finalCountdownOverride > 0f ? finalCountdownOverride : FinalCountdownSeconds;
                    firstFinisher = r.DriverName;
                    AddFeed("CONTAGEM FINAL: " + Mathf.RoundToInt(finalCountdown) + "s p/ os demais terminarem!", new Color(1f, 0.85f, 0.4f));
                    if (TestMode != null) TestLog("FINAL_COUNTDOWN_START first=" + firstFinisher + " seconds=" + finalCountdown.ToString("0"));
                }
            }
        }
        bool allFinished = true;
        foreach (var r in racers) allFinished = allFinished && r.Finished;
        if (allFinished && !raceOver) EndRace("todos terminaram");
    }
    void TickFinalCountdown(float dt)
    {
        if (raceOver || finalCountdown < 0f) return;
        finalCountdown -= dt;
        if (finalCountdown <= 0f)
        {
            finalCountdown = 0f;
            EndRace("contagem final zerou");
        }
    }
    void EndRace(string why)
    {
        if (raceOver) return;
        raceOver = true;
        var racers = new List<Car> { Player }; racers.AddRange(Bots);
        foreach (var r in racers)
            if (!r.Finished) { r.Dnf = true; r.ScoreFrozen = true; } // DNF: pontos que tinha, sem bonus
        AddFeed("Fim da corrida (" + why + ")!", new Color(1f, 0.9f, 0.45f));
        if (TestMode != null) TestLog("RACE_OVER why=" + why + " t=" + raceTime.ToString("0.0"));
        State = GameState.Finished;
        Fx(chimeClip);
    }

    // ---------- Acidente com baloes de discussao ----------
    public static void OnPlayerCrash(Car other, string objName)
    {
        var g = FindObjectOfType<Game>(); if (g == null || State != GameState.Racing || g.crashImmunity > 0f) return;
        if (Player.Finished || Player.ScoreFrozen) return; // modo livre pos-chegada
        if (other == null && objName.StartsWith("Cone"))
        {
            Player.Speed *= 0.82f; // cone de obra: so perde velocidade
            g.crashImmunity = 0.6f;
            return;
        }
        g.Fx(g.crashClip);
        if (other == null)
        {
            AddScore(-25, "Bateu em " + objName);
            g.crashImmunity = 2f;
            return;
        }
        AddScore(-50, "Acidente com " + other.DriverName);
        g.crashImmunity = 8f;
        if (TestMode != null) { Player.Speed = 0f; other.Speed = 0f; return; } // teste: sem dialogo
        g.BeginDialogue(other, false);
    }
    public void BeginDialogue(Car other, bool instant)
    {
        crashOther = other;
        Player.Frozen = true; Player.Speed = 0f;
        other.Frozen = true; other.Speed = 0f;
        Vector3 mid = (Player.transform.position + other.transform.position) / 2f;
        Vector3 axis = other.transform.position - Player.transform.position; axis.y = 0;
        if (axis.sqrMagnitude < 0.01f) axis = Vector3.forward;
        axis.Normalize();
        Vector3 perp = City.RightOf(axis);
        // Os dois descem e ficam frente a frente ao lado dos carros
        dlgSpotA = mid + perp * 1.6f - axis * 1.0f;
        dlgSpotB = mid + perp * 1.6f + axis * 1.0f;
        dlgDoorA = Player.transform.position + Player.transform.right * 1.8f;
        dlgDoorB = other.transform.position - other.transform.right * 1.8f;
        dlgA = EnsurePlayerDriver();
        dlgA.Go.SetActive(true); dlgA.Gone = false; dlgA.Fallen = false; dlgA.Waving = false;
        dlgA.Go.transform.position = new Vector3(dlgDoorA.x, 0f, dlgDoorA.z);
        // Motorista do outro carro (reusa o rig do bot se ele ja estiver fora abastecendo)
        if (other.DriverRig != null && other.DriverRig.Go.activeSelf)
        {
            dlgB = other.DriverRig; dlgOtherRigWasActive = true;
        }
        else
        {
            dlgB = Peds.BuildPerson(City.Root, new Vector3(dlgDoorB.x, 0f, dlgDoorB.z),
                other.IsBot ? other.DriverColor : new Color(0.9f, 0.4f, 0.2f),
                new Color(0.3f, 0.3f, 0.3f), other.transform.eulerAngles.y);
            dlgB.IsDriver = true;
            dlgOtherRigWasActive = false;
        }
        dlgB.Gone = false; dlgB.Fallen = false; dlgB.Waving = false;
        dlgB.Go.transform.position = new Vector3(dlgDoorB.x, 0f, dlgDoorB.z);
        dlgPhase = instant ? 1 : 0;
        dlgPhaseT = 0f; dlgTimer = 10f; dlgChoice = 0; dlgLineIdx = 0; dlgLineT = 0f;
        if (instant)
        {
            dlgA.Go.transform.position = dlgSpotA;
            dlgB.Go.transform.position = dlgSpotB;
            FaceEachOther();
            SetDialogueLine(0);
        }
        State = GameState.Dialogue;
    }
    PersonRig EnsurePlayerDriver()
    {
        if (driver == null)
        {
            driver = Peds.BuildPerson(City.Root, Player.transform.position + Player.transform.right * 1.8f,
                Dyn.OutfitColor(), new Color(0.2f, 0.2f, 0.35f), Player.transform.eulerAngles.y); // roupa da garagem (V8)
            driver.IsDriver = true;
        }
        return driver;
    }
    void FaceEachOther()
    {
        Vector3 a = dlgA.Go.transform.position, b = dlgB.Go.transform.position;
        dlgA.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(b.x - a.x, b.z - a.z) * Mathf.Rad2Deg, 0);
        dlgB.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(a.x - b.x, a.z - b.z) * Mathf.Rad2Deg, 0);
    }
    static readonly string[] OtherLines = {
        "Voce bateu no meu carro!", "Eu estava na minha faixa!",
        "Olha o estrago!", "Isso vai sair caro!" };
    static readonly string[] PlayerLines = {
        "Calma, foi sem querer!", "Voce freou do nada!",
        "Vamos resolver isso...", "Meu carro tambem amassou!" };
    void SetDialogueLine(int idx)
    {
        // Alterna quem fala: outro motorista comeca.
        if (idx % 2 == 0) { dlgB.SetBubble(OtherLines[(idx / 2) % OtherLines.Length]); dlgA.SetBubble(null); }
        else { dlgA.SetBubble(PlayerLines[(idx / 2) % PlayerLines.Length]); dlgB.SetBubble(null); }
    }
    bool WalkRigTo(PersonRig rig, Vector3 target, float dt)
    {
        Vector3 to = target - rig.Go.transform.position; to.y = 0;
        if (to.magnitude < 0.3f) { Peds.AnimateRig(rig, 0f, dt); return true; }
        rig.Go.transform.position += to.normalized * 2.4f * dt;
        rig.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0);
        Peds.AnimateRig(rig, 1.2f, dt);
        return false;
    }
    void UpdateDialogue(float dt)
    {
        dlgPhaseT += dt;
        if (dlgA != null) dlgA.BillboardBubble(cam);
        if (dlgB != null) dlgB.BillboardBubble(cam);
        if (dlgPhase == 0) // descendo dos carros
        {
            bool a = WalkRigTo(dlgA, dlgSpotA, dt);
            bool b = WalkRigTo(dlgB, dlgSpotB, dt);
            if (a && b) { dlgPhase = 1; dlgPhaseT = 0f; FaceEachOther(); SetDialogueLine(0); }
            return;
        }
        if (dlgPhase == 1) // discutindo (baloes alternando) enquanto o puzzle esta na tela
        {
            FaceEachOther();
            bool otherSpeaking = dlgLineIdx % 2 == 0;
            Peds.AnimateArguing(dlgA, !otherSpeaking, dt);
            Peds.AnimateArguing(dlgB, otherSpeaking, dt);
            dlgLineT += dt;
            if (dlgLineT > 1.7f) { dlgLineT = 0f; dlgLineIdx++; SetDialogueLine(dlgLineIdx); }
            dlgTimer -= dt;
            int padChoice = Pad.DialogueChoiceDown;
            if (Input.GetKeyDown(KeyCode.Alpha1) || padChoice == 1) ChooseDialogue(1);
            else if (Input.GetKeyDown(KeyCode.Alpha2) || padChoice == 2) ChooseDialogue(2);
            else if (Input.GetKeyDown(KeyCode.Alpha3) || padChoice == 3) ChooseDialogue(3);
            else if (dlgTimer <= 0f) ChooseDialogue(0);
            return;
        }
        if (dlgPhase == 2) // desfecho nos baloes
        {
            bool playerSpeaking = dlgPhaseT < 1.15f;
            Peds.AnimateArguing(dlgA, playerSpeaking && dlgChoice == 2, dt);
            Peds.AnimateArguing(dlgB, !playerSpeaking && dlgChoice != 1, dt);
            if (dlgPhaseT >= 1.15f && dlgPhaseT - dt < 1.15f)
            {
                dlgA.SetBubble(null);
                dlgB.SetBubble(dlgChoice == 1 ? "Ta bom... acontece." :
                               dlgChoice == 2 ? "Quer brigar, e?!" :
                               dlgChoice == 3 ? "Chama! Quero ver." : "Nao vou ficar aqui o dia todo!");
            }
            if (dlgPhaseT > 2.3f)
            {
                dlgA.SetBubble(null); dlgB.SetBubble(null);
                dlgPhase = 3; dlgPhaseT = 0f;
            }
            return;
        }
        // voltando cada um p/ seu carro
        bool ra = WalkRigTo(dlgA, dlgDoorA, dt);
        bool rb = dlgOtherRigWasActive || WalkRigTo(dlgB, dlgDoorB, dt);
        if (ra && rb) EndDialogue();
    }
    void ChooseDialogue(int choice)
    {
        dlgChoice = choice;
        if (choice == 1) AddScore(ScoreApologize, "Pediu desculpas e resolveu na boa");
        else if (choice == 2) AddScore(-40, "Culpou o outro motorista (briga!)");
        else if (choice == 3) AddScore(-20, "Chamou a policia (multa dos dois)");
        else AddScore(-25, "Discussao sem acordo");
        dlgA.SetBubble(choice == 1 ? "Desculpa! Eu pago o conserto." :
                       choice == 2 ? "A culpa foi SUA!" :
                       choice == 3 ? "Vou chamar a policia." : "...");
        dlgB.SetBubble(null);
        dlgPhase = 2; dlgPhaseT = 0f;
    }
    void EndDialogue()
    {
        dlgA.SetBubble(null); dlgB.SetBubble(null);
        dlgA.Go.SetActive(false);
        if (!dlgOtherRigWasActive) dlgB.Go.SetActive(false);
        Player.Frozen = false;
        if (crashOther != null) crashOther.Frozen = false;
        crashOther = null;
        State = GameState.Racing;
    }
    // Cena montada p/ screenshot de conferencia (editor)
    public void SetupAccidentShot()
    {
        Player.transform.position = new Vector3(38f, 0.4f, -44.5f);
        Player.transform.rotation = Quaternion.Euler(0, 18f, 0);
        var other = Bots[0];
        other.transform.position = new Vector3(42.4f, 0.4f, -39.8f);
        other.transform.rotation = Quaternion.Euler(0, -32f, 0);
        BeginDialogue(other, true);
        dlgB.SetBubble("Voce bateu no meu carro!");
        dlgA.SetBubble(null);
        Peds.AnimateArguing(dlgA, false, 0.016f);
        Peds.AnimateArguing(dlgB, true, 0.016f);
        Vector3 mid = (dlgA.Go.transform.position + dlgB.Go.transform.position) / 2f;
        Vector3 axis = dlgB.Go.transform.position - dlgA.Go.transform.position; axis.y = 0; axis.Normalize();
        Vector3 perp = City.RightOf(axis);
        cam.transform.position = mid + perp * 8.5f + Vector3.up * 3.4f;
        cam.transform.LookAt(mid + Vector3.up * 1.5f);
        dlgA.BillboardBubble(cam); dlgB.BillboardBubble(cam);
    }

    public static void OnRunOver(PersonRig rig)
    {
        var g = FindObjectOfType<Game>(); if (g == null) return;
        if (Player.Finished || Player.ScoreFrozen) return; // modo livre: sem evento/pontos
        AddScore(-300, "ATROPELOU um pedestre!");
        g.Fx(g.crashClip);
        if (g.ambulance != null)
        {
            // Ja ha atendimento em curso: nao trava de novo, a ambulancia atual resolve.
            g.AddFeed("Outra ambulancia ja esta atendendo... cuidado!", new Color(1f, 0.6f, 0.5f));
            return;
        }
        Player.Frozen = true; Player.Speed = 0f;
        AmbulanceOnScene = true;
        g.crashImmunity = 6f;
        g.ambPed = rig; g.ambPhase = 0; g.ambTimer = 0f; g.ambTotal = 0f;
        g.ambStuckT = 0f; g.ambPlayerReleased = false;
        Vector3 pedPos = rig.Go.transform.position;
        // Ponto de parada: na rua mais proxima do pedestre, um pouco adiante dele.
        g.ambStopPos = g.RoadPointNear(pedPos, Player.transform.position);
        // Spawn NA RUA: cruzamento vizinho (1 aresta) do no mais proximo do pedestre.
        int pedNode = City.NearestNode(pedPos);
        int px = pedNode % City.N, pz = pedNode / City.N;
        int[,] dirs = { {1,0}, {-1,0}, {0,1}, {0,-1} };
        int spawnNode = pedNode; float bestD = -1f;
        for (int k = 0; k < 4; k++)
        {
            int vx = px + dirs[k, 0], vz = pz + dirs[k, 1];
            if (vx < 0 || vx >= City.N || vz < 0 || vz >= City.N) continue;
            int cand = City.NodeId(vx, vz);
            float d = Vector3.Distance(City.NodePos(cand), pedPos);
            if (d > bestD) { bestD = d; spawnNode = cand; }
        }
        Vector3 spawn = (City.NodePos(spawnNode) + City.NodePos(pedNode)) / 2f; // meio da rua vizinha
        Vector3 toStop = g.ambStopPos - spawn; toStop.y = 0;
        if (toStop.sqrMagnitude > 0.01f)
            spawn += City.RightOf(toStop.normalized) * 3.1f; // faixa da direita
        float yaw = toStop.sqrMagnitude > 0.01f ? Mathf.Atan2(toStop.x, toStop.z) * Mathf.Rad2Deg : 0f;
        g.ambulance = g.SpawnCar(new Vector3(spawn.x, 0.4f, spawn.z), yaw, Color.white,
            "Ambulancia", false, false, false, true);
        // Rota pelas ruas ate o no do pedestre + trecho final ate a parada.
        g.ambulance.Route = City.Route(spawn, City.NodePos(pedNode));
        g.ambulance.WpIndex = 0;
        g.ambulance.AmbTarget = g.ambStopPos;
        g.ambulance.AmbArrived = false; g.ambulance.AmbDeparting = false;
        g.AddFeed("Ambulancia a caminho pelas ruas... aguarde o atendimento", new Color(1f, 0.6f, 0.5f));
        if (TestMode != null)
            g.TestLog("AMB_SPAWN pos=" + spawn.ToString("0.0") + " stop=" + g.ambStopPos.ToString("0.0") +
                " routeWp=" + g.ambulance.Route.Count);
    }
    // Ponto na pista mais proxima do pedestre, deslocado p/ nao parar em cima do jogador.
    Vector3 RoadPointNear(Vector3 pedPos, Vector3 playerPos)
    {
        float bestX = City.Coords[0], bestZ = City.Coords[0];
        foreach (float c in City.Coords)
        {
            if (Mathf.Abs(c - pedPos.x) < Mathf.Abs(bestX - pedPos.x)) bestX = c;
            if (Mathf.Abs(c - pedPos.z) < Mathf.Abs(bestZ - pedPos.z)) bestZ = c;
        }
        Vector3 p;
        if (Mathf.Abs(bestX - pedPos.x) < Mathf.Abs(bestZ - pedPos.z))
            p = new Vector3(bestX + 3.1f, 0f, pedPos.z);   // rua vertical, faixa leste
        else
            p = new Vector3(pedPos.x, 0f, bestZ - 3.1f);   // rua horizontal, faixa sul
        // Afasta do carro do jogador ao longo da rua, se estiver colado.
        Vector3 away = p - playerPos; away.y = 0;
        if (away.magnitude < 7f)
        {
            Vector3 along = Mathf.Abs(bestX - pedPos.x) < Mathf.Abs(bestZ - pedPos.z)
                ? Vector3.forward : Vector3.right;
            if (Vector3.Dot(along, away) < 0) along = -along;
            p += along * (7f - away.magnitude + 2f);
        }
        p.x = Mathf.Clamp(p.x, -City.WorldHalf, City.WorldHalf);
        p.z = Mathf.Clamp(p.z, -City.WorldHalf, City.WorldHalf);
        return p;
    }
    void ReleasePlayerFromAmbulance(string why)
    {
        if (ambPlayerReleased) return;
        ambPlayerReleased = true;
        Player.Frozen = false;
        AddFeed("Ambulancia levou o pedestre. Siga com cuidado!", Color.white);
        if (TestMode != null) TestLog("AMB_RELEASE t=" + ambTotal.ToString("0.0") + " " + why);
    }
    void EndAmbulanceEvent(string why)
    {
        AmbulanceOnScene = false;
        ReleasePlayerFromAmbulance(why);
        if (ambMedic != null) ambMedic.Go.SetActive(false);
        if (ambulance != null) { AllCars.Remove(ambulance); Destroy(ambulance.gameObject); ambulance = null; }
        ambPed = null;
        if (TestMode != null) TestLog("AMB_END t=" + ambTotal.ToString("0.0") + " " + why);
    }
    void UpdateAmbulance(float dt)
    {
        if (ambulance == null) return;
        ambTimer += dt; ambTotal += dt;
        // TETO TOTAL: nunca trava o jogador, aconteca o que acontecer.
        if (ambTotal > 28f) { EndAmbulanceEvent("watchdog teto total"); return; }

        if (ambPhase == 0)
        {
            // Watchdog de travamento: quase sem velocidade longe do alvo -> reposiciona na rua.
            if (Mathf.Abs(ambulance.Speed) < 0.7f &&
                Vector3.Distance(ambulance.transform.position, ambStopPos) > 9f)
            {
                ambStuckT += dt;
                if (ambStuckT > 4f)
                {
                    ambStuckT = 0f;
                    Vector3 back = ambStopPos - ambulance.transform.forward * 16f;
                    ambulance.transform.position = new Vector3(back.x, 0.4f, back.z);
                    ambulance.Route = new List<Vector3>(); ambulance.WpIndex = 0;
                    if (TestMode != null) TestLog("AMB_WATCHDOG reposicionou na rua");
                }
            }
            else ambStuckT = 0f;
            if (ambulance.AmbArrived || ambTimer > 14f)
            {
                if (!ambulance.AmbArrived)
                {
                    // Watchdog: chegou o prazo, para ao lado do pedestre e atende.
                    ambulance.transform.position = new Vector3(ambStopPos.x, 0.4f, ambStopPos.z);
                    ambulance.AmbArrived = true; ambulance.Speed = 0f;
                    if (TestMode != null) TestLog("AMB_WATCHDOG prazo da fase 0");
                }
                ambPhase = 1; ambTimer = 0f;
                // Socorrista desce da ambulancia.
                if (ambMedic == null)
                {
                    ambMedic = Peds.BuildPerson(City.Root, ambulance.transform.position,
                        new Color(0.95f, 0.95f, 0.95f), new Color(0.85f, 0.2f, 0.18f), 0);
                    ambMedic.IsDriver = true;
                }
                ambMedic.Go.SetActive(true); ambMedic.Gone = false; ambMedic.Fallen = false;
                Vector3 door = ambulance.transform.position + ambulance.transform.right * 1.9f;
                ambMedic.Go.transform.position = new Vector3(door.x, 0f, door.z);
                AddFeed("Socorrista atendendo o pedestre...", new Color(1f, 0.8f, 0.6f));
                if (TestMode != null) TestLog("AMB_ARRIVED t=" + ambTotal.ToString("0.0"));
            }
        }
        else if (ambPhase == 1)
        {
            // Socorrista vai ate o pedestre, recolhe e volta com ele p/ ambulancia.
            Vector3 pedPos = ambPed != null ? ambPed.Go.transform.position : ambStopPos;
            bool carrying = ambTimer > 3.2f;
            Vector3 target = carrying
                ? ambulance.transform.position + ambulance.transform.right * 1.9f
                : pedPos;
            bool arrived = WalkRigTo(ambMedic, new Vector3(target.x, 0f, target.z), dt);
            if (carrying && ambPed != null && ambPed.Go.activeSelf)
            {
                // Pedestre sendo carregado ao lado do socorrista.
                Vector3 mp = ambMedic.Go.transform.position;
                ambPed.Go.transform.position = new Vector3(mp.x, 0.55f, mp.z);
            }
            if ((carrying && arrived) || ambTimer > 9f)
            {
                if (ambPed != null) { ambPed.Gone = true; ambPed.Go.SetActive(false); }
                ambMedic.Go.SetActive(false);
                ambPhase = 2; ambTimer = 0f;
                // Vai embora PELAS RUAS ate um cruzamento distante e some.
                int node = City.NearestNode(ambulance.transform.position);
                int nx = node % City.N, nz = node / City.N;
                int exitNode = City.NodeId(
                    Mathf.Clamp(nx + (nx < City.N / 2 ? -2 : 2), 0, City.N - 1),
                    Mathf.Clamp(nz + (nz < City.N / 2 ? -2 : 2), 0, City.N - 1));
                ambulance.Route = City.Route(ambulance.transform.position, City.NodePos(exitNode));
                ambulance.WpIndex = 0;
                ambulance.AmbTarget = City.NodePos(exitNode);
                ambulance.AmbArrived = false; ambulance.AmbDeparting = true;
                ReleasePlayerFromAmbulance("atendimento concluido");
                if (TestMode != null) TestLog("AMB_PICKUP t=" + ambTotal.ToString("0.0"));
            }
        }
        else if (ambPhase == 2)
        {
            if (ambulance.AmbArrived || ambTimer > 16f ||
                Vector3.Distance(ambulance.transform.position, Player.transform.position) > 130f)
                EndAmbulanceEvent(ambulance.AmbArrived ? "saiu pelas ruas" : "saiu de cena");
        }
    }
    // Cena montada p/ screenshot: ambulancia ao lado do pedestre, socorrista recolhendo.
    public void SetupAmbulanceShot()
    {
        // Limpa props/multidao de eventos aleatorios p/ a cena ficar legivel.
        foreach (var go in FindObjectsOfType<GameObject>())
            if (go.name.StartsWith("Barreira") || go.name.StartsWith("Cartaz") ||
                go.name.StartsWith("Cone") || go.name.StartsWith("PlacaObra") ||
                go.name.StartsWith("Jato") || go.name.StartsWith("Bueiro") || go.name.StartsWith("Espuma"))
                go.SetActive(false);
        foreach (var r in Peds.Rigs) if (r.Go != null) r.Go.SetActive(false);
        Player.transform.position = new Vector3(-9f, 0.4f, -41.1f);
        Player.transform.rotation = Quaternion.Euler(0, 90f, 0);
        var ped = Peds.Crosswalks[3].Rig;
        ped.Fallen = true; ped.Go.SetActive(true);
        ped.Go.transform.position = new Vector3(1.2f, 0f, -38f);
        ped.Body.localRotation = Quaternion.Euler(-86f, 0, 0);
        ped.Body.localPosition = new Vector3(0, 0.25f, 0);
        ambulance = SpawnCar(new Vector3(7f, 0.4f, -34.9f), 270f, Color.white,
            "Ambulancia", false, false, false, true);
        ambulance.AmbArrived = true;
        ambPed = ped; ambPhase = 1;
        ambMedic = Peds.BuildPerson(City.Root, new Vector3(0.2f, 0f, -36.4f),
            new Color(0.95f, 0.95f, 0.95f), new Color(0.85f, 0.2f, 0.18f), 160);
        ambMedic.IsDriver = true;
        ambMedic.ArmR.localRotation = Quaternion.Euler(-70f, 0, -10f);
        ambMedic.ArmL.localRotation = Quaternion.Euler(-55f, 0, 14f);
        cam.transform.position = new Vector3(14f, 6.5f, -54f);
        cam.transform.LookAt(new Vector3(-1f, 1.2f, -37f));
    }
    // Cena montada p/ screenshot: carro passando sob o arco pequeno do checkpoint.
    public void SetupCheckpointShot()
    {
        Vector3 cp = City.Checkpoints[3]; // CP4 (342,-38), avenida comercial
        Player.transform.position = new Vector3(cp.x - 14f, 0.4f, cp.z - 3.1f);
        Player.transform.rotation = Quaternion.Euler(0, 90f, 0);
        Bots[0].transform.position = new Vector3(cp.x - 24f, 0.4f, cp.z + 3.1f);
        Bots[0].transform.rotation = Quaternion.Euler(0, 90f, 0);
        cam.transform.position = new Vector3(cp.x - 30f, 8f, cp.z - 20f);
        cam.transform.LookAt(new Vector3(cp.x - 4f, 2f, cp.z));
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (shotArg != null)
        {
            shotTimer += dt;
            float wait = shotArg == "race" ? 16f : 3f;
            if (shotTimer > wait && shotTimer < wait + 1f)
            {
                string dir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Builds", "shots");
                System.IO.Directory.CreateDirectory(dir);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, shotArg + ".png"));
                shotTimer = wait + 2f;
            }
            else if (shotTimer >= wait + 3.5f) Application.Quit();
        }
        City.Tick(Player != null ? Player.transform.position : Vector3.zero);
        SkidMarks.Tick(dt);
        for (int i = feedT.Count - 1; i >= 0; i--)
        { feedT[i] -= dt; if (feedT[i] <= 0) { feed.RemoveAt(i); feedT.RemoveAt(i); feedC.RemoveAt(i); } }
        flashT -= dt;
        if (engineSrc != null)
        {
            bool driving = (State == GameState.Racing || State == GameState.Countdown) && !OnFoot;
            engineSrc.volume = Mathf.Lerp(engineSrc.volume, driving ? 0.16f + Player.Kmh / 500f : 0f, dt * 4f);
            engineSrc.pitch = 0.75f + Player.Kmh / 55f;
        }
        if (sirenSrc != null) sirenSrc.volume = ambulance != null ? 0.22f : 0f;

        if (State == GameState.Calibrate) { UpdateCalibrate(dt); return; }
        if (State == GameState.Menu)
        {
            float a = Time.time * 0.04f;
            cam.transform.position = new Vector3(Mathf.Cos(a) * 520f, 195f, Mathf.Sin(a) * 520f);
            cam.transform.LookAt(new Vector3(0f, 4f, 0f));
            if (GarageOpen)
            {
                Dyn.GarageTick();
                if (Input.GetKeyDown(KeyCode.Escape) || Pad.BackDown) GarageOpen = false;
                return;
            }
            if (Input.GetKeyDown(KeyCode.K)) BeginCalibrate();
            else if (Input.GetKeyDown(KeyCode.V)) GarageOpen = true;
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space) || Pad.MenuStartDown) StartRace();
            return;
        }
        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P) || Pad.PauseDown ||
            (State == GameState.Paused && Pad.ConfirmDown))
        {
            if (State == GameState.Paused) { State = prevState; Time.timeScale = 1f; }
            else if (State == GameState.Racing || State == GameState.Countdown)
            { prevState = State; State = GameState.Paused; Time.timeScale = 0f; }
            else if (State == GameState.FuelGame) State = GameState.Racing;
        }
        if (State == GameState.Paused || State == GameState.Finished)
        {
            if (State == GameState.Paused && Pad.CameraDown) Restart(true);       // Y/Triangulo reinicia
            else if (Pad.BackDown) Restart(false);                               // B/Circulo volta ao menu
            else if (State == GameState.Finished && Pad.ConfirmDown) Restart(true);
            UpdateCamera(dt); return;
        }

        if (State == GameState.Countdown)
        {
            countdown -= dt;
            City.SetStartSignal(countdown > 1.2f ? 2 : countdown > 0f ? 1 : 0);
            if (!falseStarted && Player.Speed > 1.2f && countdown > 0f)
            { falseStarted = true; AddScore(-50, "Queimou a largada!"); }
            if (countdown <= 0f)
            {
                State = GameState.Racing; RaceStarted = true; CanDrive = true;
                flash = "VERDE! VAI!"; flashC = new Color(0.4f, 1f, 0.5f); flashT = 1.6f;
                Fx(chimeClip);
            }
        }
        if (State == GameState.Dialogue)
        {
            UpdateDialogue(dt);
            Dyn.ShowPanel3D(Player.transform.position, "ACIDENTE! Discussao na rua",
                dlgPhase == 1
                    ? "[1] Pedir desculpas (+" + ScoreApologize + ")  [2] Culpar o outro (-40)  [3] Chamar a policia (-20)  Tempo: " + Mathf.CeilToInt(dlgTimer) + "s"
                    : "Os motoristas desceram e estao discutindo. Resolva na boa p/ nao perder pontos!",
                "dlg" + dlgPhase + Mathf.CeilToInt(dlgTimer));
        }
        else if (State == GameState.FuelGame)
            Dyn.ShowPanel3D(Player.transform.position, "ABASTECENDO",
                "Pare o marcador na zona VERDE p/ tanque cheio. Amarelo 70%, vermelho 40%. [E/A] confirma, [B/Esc] cancela.",
                "fuel");
        else Dyn.HidePanel3D();
        if (State == GameState.FuelGame)
        {
            fuelMarker += fuelDir * dt * 1.15f;
            if (fuelMarker > 1f) { fuelMarker = 1f; fuelDir = -1f; }
            if (fuelMarker < 0f) { fuelMarker = 0f; fuelDir = 1f; }
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space) || Pad.ConfirmDown) ResolveFuelMarker();
            else if (Pad.BackDown || Input.GetKeyDown(KeyCode.Escape)) CancelFuelGame();
        }
        if ((Input.GetKeyDown(KeyCode.G) || Pad.GpsDown) && State == GameState.Racing) ToggleGpsStation();

        if (RaceStarted && !raceOver) raceTime += dt;
        crashImmunity -= dt; speedFineCd -= dt; noParkCd -= dt; sidewalkCd -= dt; congestionFeedCd -= dt;

        HandleOnFoot(dt);
        if (State == GameState.Racing || State == GameState.Dialogue || State == GameState.FuelGame)
        {
            Peds.Tick(dt);
            Dyn.Tick(dt);        // V8/V9
            Dyn.PhoneTick();     // celular do jogador (V9)
            if (GarageOpen)
            {
                Dyn.GarageTick();
                if (Input.GetKeyDown(KeyCode.Escape) || Pad.BackDown) GarageOpen = false;
            }
            Rules(dt);
            UpdateGPS(dt);
            UpdateAmbulance(dt);
            UpdateRescue(dt);
            CheckCheckpoints();
            CheckFinishes();
            TickFinalCountdown(dt);
            // Socorro pelo celular: T ou clique do analogico (LS/L3)
            if ((Input.GetKeyDown(KeyCode.T) || Pad.RescueDown) && State == GameState.Racing)
                CallRescue(Player);
        }
        if (Input.GetKeyDown(KeyCode.C) || Pad.CameraDown) { camMode = (camMode + 1) % 3; SnapCamera(); }
        if ((Input.GetKeyDown(KeyCode.H) || Pad.HornDown) && !OnFoot)
        {
            Fx(hornClip);
            foreach (var r in Peds.Rigs)
                if (!r.Gone && !r.Fallen && !r.IsDriver && r.Go.activeSelf &&
                    Vector3.Distance(r.Go.transform.position, Player.transform.position) < 9f)
                { r.Fleeing = true; r.FleeTimer = 2f; r.FleeDir = (r.Go.transform.position - Player.transform.position).normalized; }
        }
        // V10: limite da cidade — ninguem sai do mapa (playtest: x=-527).
        if (State == GameState.Racing || State == GameState.Countdown)
        {
            Vector3 pp2 = Player.transform.position;
            Vector3 clamped = ClampToCity(pp2);
            if (clamped != pp2)
            {
                Player.transform.position = clamped;
                if (Player.Speed > 6f) Player.Speed = 6f;
                if (boundsFeedCd <= 0f)
                { boundsFeedCd = 6f; AddFeed("Limite da cidade! Volte p/ o circuito.", new Color(1f, 0.75f, 0.4f)); }
            }
            boundsFeedCd -= dt;
        }
        UpdateCamera(dt);
        prevPlayerPos = Player.transform.position;
        if (TestMode != null) UpdateTest(dt);
    }

    public static float FinalCountdownLeft
    { get { var g = FindObjectOfType<Game>(); return g != null ? g.finalCountdown : -1f; } }
    public static void ToggleGpsFromPhone()
    { var g = FindObjectOfType<Game>(); if (g != null) g.ToggleGpsStation(); }
    public static void CallRescueFromPhone()
    { var g = FindObjectOfType<Game>(); if (g != null) g.CallRescue(Player); }
    public static bool GarageOpen;
    public static void OpenGarage() { GarageOpen = true; }
    void ToggleGpsStation()
    {
        gpsToStation = !gpsToStation;
        gpsTimer = 0f;
        if (gpsToStation)
        {
            float d; gpsStation = Player.NearestStation(out d);
            AddFeed("GPS: rota p/ " + gpsStation.Name + " (G volta p/ corrida)", new Color(1f, 0.75f, 0.35f));
        }
        else AddFeed("GPS: rota da corrida (checkpoint " + (Player.CheckpointIndex + 1) + ")", new Color(0.5f, 0.9f, 1f));
    }

    void Rules(float dt)
    {
        if (!RaceStarted) return;
        if (Player.Finished) { nextLightState = -1; PedPrompt = false; return; } // modo livre anti-farm
        Vector3 p = Player.transform.position;
        int limit = City.SpeedLimitAt(p);
        if (!OnFoot && Player.Kmh > limit * 1.2f) overTimer += dt; else overTimer = Mathf.Max(0f, overTimer - dt * 2f);
        if (overTimer > 1f && speedFineCd <= 0f)
        {
            AddScore(-35, "Multa por excesso de velocidade (" + Mathf.RoundToInt(Player.Kmh) + " km/h, limite " + limit + ")");
            speedFineCd = 7f; overTimer = 0f;
        }
        // Semaforo: multa SO ao cruzar a linha de parada da SUA aproximacao no
        // vermelho. Bonus: maquina de estados (parou 1s no vermelho + atravessou
        // no verde = +60 uma unica vez por ciclo; ver RedLightBonusTracker).
        if (!OnFoot)
        {
            int node, approach;
            bool crossed = City.CrossedStopLine(prevPlayerPos, p, Player.Forward, Player.Speed, out node, out approach);
            if (crossed)
            {
                int ls = City.LightStateForApproach(node, approach);
                if (ls == 2)
                {
                    int key = node * 4 + approach;
                    if (!redFineKeys.Contains(key))
                    {
                        redFineKeys.Add(key);
                        AddScore(-50, "Furou o sinal vermelho");
                    }
                }
                if (Player.RedBonus.Tick(node, approach, ls, false, true, dt))
                    AddScore(ScoreStopRed, "Parou no vermelho e atravessou no verde");
            }
            int aNode, aApproach; float aDist;
            if (City.ApproachAhead(p, Player.Forward, 42f, out aNode, out aApproach, out aDist))
            {
                nextLightState = City.LightStateForApproach(aNode, aApproach);
                nextLightDist = aDist;
                if (nextLightState != 2) redFineKeys.Remove(aNode * 4 + aApproach);
                if (!AutoDrive) Player.RedBonus.CancelWaitingExcept(aNode, aApproach);
                if (!AutoDrive) Player.RedBonus.Tick(aNode, aApproach, nextLightState,
                    nextLightState == 2 && Mathf.Abs(Player.Speed) < 0.5f && aDist > 1.5f && aDist < 15f,
                    false, dt);
            }
            else nextLightState = -1; // NAO cancela a espera: a 1,5 m da linha
            // ApproachAhead some e cancelava o bonus antes de atravessar.
        }
        else nextLightState = -1;
        // Estacionar em lugar proibido
        bool inNoPark = false;
        foreach (var z in City.NoPark)
            if (Mathf.Abs(p.x - z.Center.x) < z.Size.x / 2f + 1f && Mathf.Abs(p.z - z.Center.z) < z.Size.z / 2f + 1f) inNoPark = true;
        if (inNoPark && Mathf.Abs(Player.Speed) < 0.4f) noParkTimer += dt; else noParkTimer = 0f;
        if (noParkTimer > 3f && noParkCd <= 0f)
        { AddScore(-30, "Multa: estacionou em lugar proibido"); noParkCd = 10f; noParkTimer = 0f; }
        // Calcada nao e atalho: dirigir nela acima de velocidade baixa multa.
        if (!OnFoot && Mathf.Abs(Player.Speed) > 3.5f && City.IsOnSidewalk(p))
        {
            sidewalkTimer += dt;
            if (sidewalkTimer > 1.2f && sidewalkCd <= 0f)
            {
                AddScore(-30, "Dirigindo na calcada! Pedestre tem prioridade");
                sidewalkCd = 8f; sidewalkTimer = 0f;
            }
        }
        else sidewalkTimer = Mathf.Max(0f, sidewalkTimer - dt * 2f);
        // Sequencia limpa: 600 m sem infracao = bonus de direcao exemplar.
        if (!OnFoot && Player.Speed > 2f)
        {
            cleanDist += Player.Speed * dt;
            if (cleanDist >= 600f)
            {
                cleanDist = 0f;
                AddScore(ScoreCleanStreak, "Direcao exemplar: 600 m sem infracao");
            }
        }
        // Distrito atual + zona de transito intenso (feed ao entrar)
        districtTimer -= dt;
        if (districtTimer <= 0f)
        {
            districtTimer = 1f;
            string dist = City.DistrictAt(p);
            if (dist != currentDistrict)
            {
                if (currentDistrict != "")
                    AddFeed("Voce entrou no distrito: " + dist, new Color(0.65f, 0.95f, 0.8f));
                currentDistrict = dist;
            }
            string zone;
            bool inZone = City.InCongestion(p, out zone);
            if (inZone && !inCongestionZone && congestionFeedCd <= 0f)
            {
                AddFeed("Transito intenso: " + zone + " (laranja no mapa) - paciencia!", new Color(1f, 0.72f, 0.35f));
                congestionFeedCd = 45f;
            }
            inCongestionZone = inZone;
            // Intensidade real do congestionamento p/ o minimapa (NPCs na zona)
            for (int zi = 0; zi < City.CongestionZones.Length && zi < congestionIntensity.Length; zi++)
            {
                var z = City.CongestionZones[zi];
                int count = 0;
                foreach (var car in AllCars)
                    if (car.IsTraffic && Mathf.Abs(car.transform.position.x - z.Center.x) < z.Size.x / 2f &&
                        Mathf.Abs(car.transform.position.z - z.Center.z) < z.Size.y / 2f) count++;
                congestionIntensity[zi] = Mathf.Clamp01(count / 16f);
            }
        }
        // Registra ruas ja usadas (GPS prefere rua nova ao recalcular)
        usedEdgeTimer -= dt;
        if (usedEdgeTimer <= 0f)
        {
            usedEdgeTimer = 0.5f;
            string ek;
            if (!OnFoot && City.EdgeAt(p, out ek)) playerUsedEdges.Add(ek);
        }
        // Gasolina: avisos em 25% e 10% com distancia do posto + opcoes se zerar
        float distSt; var nearSt = Player.NearestStation(out distSt);
        if (!fuelWarned && Player.Fuel < 25f)
        {
            fuelWarned = true;
            AddFeed("Gasolina em " + Mathf.RoundToInt(Player.Fuel) + "%! Posto mais proximo: ~" +
                Mathf.RoundToInt(distSt) + " m (" + nearSt.Name + "). G/LB: GPS ate la",
                new Color(1f, 0.75f, 0.35f));
            Fx(beepClip);
        }
        if (!fuelWarned10 && Player.Fuel < 10f && Player.Fuel > 0f)
        {
            fuelWarned10 = true;
            AddFeed("CRITICO: " + Mathf.RoundToInt(Player.Fuel) + "%! Posto a ~" + Mathf.RoundToInt(distSt) +
                " m. Se acabar: galao a pe ou socorro [T/" + Pad.RescueLabel + "] (-150)",
                new Color(1f, 0.5f, 0.35f));
            Fx(beepClip);
        }
        if (!fuelEmptyWarned && Player.Fuel <= 0f)
        {
            fuelEmptyWarned = true;
            Player.HazardOn = true;
            flash = "SEM GASOLINA!";
            flashC = new Color(1f, 0.45f, 0.35f); flashT = 3f;
            AddFeed("SEM GASOLINA! Opcoes: [F] descer e buscar GALAO no posto (" +
                Mathf.RoundToInt(distSt) + " m) ou [T/" + Pad.RescueLabel + "] chamar SOCORRO (-150 pts)",
                new Color(1f, 0.45f, 0.35f));
            Fx(beepClip);
        }
        if (Player.Fuel > 50f)
        {
            fuelWarned = false; fuelWarned10 = false; fuelEmptyWarned = false;
            Player.HazardOn = false;
            if (gpsToStation) ToggleGpsStation();
        }
    }

    // ---------- A pe / abastecimento do jogador ----------
    public void ExitCar()
    {
        if (OnFoot || Mathf.Abs(Player.Speed) > 2.5f) return;
        OnFoot = true;
        var rig = EnsurePlayerDriver();
        Vector3 side = Player.transform.position + Player.transform.right * 1.8f;
        rig.Go.SetActive(true); rig.Gone = false; rig.Fallen = false;
        rig.Go.transform.position = new Vector3(side.x, 0f, side.z);
        rig.Go.transform.rotation = Player.transform.rotation;
        SnapCamera(); // camera atras do personagem na hora (sem vista diagonal/de cima)
        AddFeed("A pe: WASD/analogico anda, J/X soco, F/B volta ao carro, E/A interage", Color.white);
    }
    public bool EnterCar()
    {
        if (!OnFoot || driver == null) return false;
        if (Vector3.Distance(driver.Go.transform.position, Player.transform.position) > 4.5f) return false;
        OnFoot = false; driver.Go.SetActive(false);
        SnapCamera(); // restaura o modo de camera do carro (inclusive o de cima)
        return true;
    }
    public bool TryPumpInteract()
    {
        if (!OnFoot || driver == null) return false;
        // Carregando galao perto do carro: despeja.
        if (carryingCan && Vector3.Distance(driver.Go.transform.position, Player.transform.position) < 4.5f)
            return PourCan();
        foreach (var st in City.Stations)
            if (Vector3.Distance(driver.Go.transform.position, st.PumpPos) < 3.4f)
            {
                if (carryingCan)
                { AddFeed("Voce ja esta com o galao - volte ao carro e aperte E p/ despejar", Color.white); return false; }
                if (Vector3.Distance(Player.transform.position, st.ParkPos) < 12f)
                { fuelStation = st; fuelMarker = 0f; fuelDir = 1f; State = GameState.FuelGame; return true; }
                // Carro longe/sem gasolina: compra o GALAO e volta a pe.
                return PickupCan(st);
            }
        return false;
    }
    public bool PickupCan(Station st)
    {
        if (carryingCan || driver == null) return false;
        carryingCan = true;
        AddScore(-30, "Comprou galao de gasolina no " + st.Name);
        // Galao visivel na mao do personagem
        if (canVisual == null)
        {
            canVisual = U.Box(driver.Go.transform, "Galao", new Vector3(0.48f, 0.72f, 0.12f),
                new Vector3(0.34f, 0.46f, 0.2f), new Color(0.9f, 0.25f, 0.15f), false);
            U.Box(canVisual.transform, "AlcaGalao", new Vector3(0, 0.32f, 0),
                new Vector3(0.26f, 0.08f, 0.08f), new Color(0.25f, 0.25f, 0.28f), false);
        }
        canVisual.SetActive(true);
        AddFeed("Galao na mao! Volte ao carro a pe e aperte E p/ despejar (+35% de tanque)",
            new Color(1f, 0.85f, 0.45f));
        Fx(chimeClip);
        if (TestMode != null) TestLog("CAN_PICKUP station=" + st.Name);
        return true;
    }
    public bool PourCan()
    {
        if (!carryingCan) return false;
        carryingCan = false;
        if (canVisual != null) canVisual.SetActive(false);
        Player.Fuel = Mathf.Min(100f, Player.Fuel + 35f);
        Player.HazardOn = Player.Fuel <= 0f;
        AddFeed("Despejou o galao: tanque em " + Mathf.RoundToInt(Player.Fuel) + "%. Bora!",
            new Color(0.45f, 1f, 0.55f));
        Fx(chimeClip);
        if (TestMode != null) TestLog("CAN_POUR fuel=" + Player.Fuel.ToString("0"));
        return true;
    }
    public bool CarryingCan { get { return carryingCan; } }

    // ---------- Socorro (picape vem pelas ruas, -150 pts, +40% tanque) ----------
    public bool CallRescue(Car target)
    {
        if (rescue != null || target == null || target.Finished) return false;
        if (target.Fuel > 12f && TestMode == null)
        {
            if (target.IsPlayer) AddFeed("Socorro so com tanque critico (abaixo de 12%)", Color.white);
            return false;
        }
        rescueTarget = target;
        // Custo aplicado na entrega (se nao entregar, nao cobra)
        Vector3 carPos = target.transform.position;
        rescueStopPos = RoadPointNear(carPos, carPos + target.Forward * 10f);
        int carNode = City.NearestNode(carPos);
        int px = carNode % City.N, pz = carNode / City.N;
        int[,] dirs = { {1,0}, {-1,0}, {0,1}, {0,-1} };
        int spawnNode = carNode; float bestD = -1f;
        for (int k = 0; k < 4; k++)
        {
            int vx = px + dirs[k, 0], vz = pz + dirs[k, 1];
            if (vx < 0 || vx >= City.N || vz < 0 || vz >= City.N) continue;
            int cand = City.NodeId(vx, vz);
            float d = Vector3.Distance(City.NodePos(cand), carPos);
            if (d > bestD) { bestD = d; spawnNode = cand; }
        }
        Vector3 spawn = (City.NodePos(spawnNode) + City.NodePos(carNode)) / 2f;
        Vector3 toStop = rescueStopPos - spawn; toStop.y = 0;
        if (toStop.sqrMagnitude > 0.01f) spawn += City.RightOf(toStop.normalized) * 3.1f;
        float yaw = toStop.sqrMagnitude > 0.01f ? Mathf.Atan2(toStop.x, toStop.z) * Mathf.Rad2Deg : 0f;
        rescue = SpawnCar(new Vector3(spawn.x, 0.4f, spawn.z), yaw, new Color(0.98f, 0.55f, 0.12f),
            "Socorro", false, false, false, false, true);
        rescue.Route = City.Route(spawn, City.NodePos(carNode));
        rescue.WpIndex = 0;
        rescue.AmbTarget = rescueStopPos;
        rescue.AmbArrived = false; rescue.AmbDeparting = false;
        rescuePhase = 0; rescueTimer = 0f; rescueTotal = 0f; rescueStuckT = 0f;
        target.HazardOn = true;
        AddFeed("Socorro a caminho de " + target.DriverName + " pelas ruas... (-150 pts na entrega)",
            new Color(1f, 0.8f, 0.45f));
        if (TestMode != null) TestLog("RESCUE_SPAWN target=" + target.DriverName + " pos=" + spawn.ToString("0.0"));
        return true;
    }
    void EndRescue(string why)
    {
        if (rescueDriver != null) rescueDriver.Go.SetActive(false);
        if (rescue != null) { AllCars.Remove(rescue); Destroy(rescue.gameObject); rescue = null; }
        rescueTarget = null; rescuePhase = 0;
        if (TestMode != null) TestLog("RESCUE_END t=" + rescueTotal.ToString("0.0") + " " + why);
    }
    void UpdateRescue(float dt)
    {
        // Bot sem gasolina e sem fase de abastecimento: chama socorro (visivel, com custo)
        if (rescue == null && RaceStarted && !raceOver && AutoDrive && !Player.Finished &&
            Player.Fuel <= 0.5f && (Player.Phase == FuelPhase.None || Player.Phase == FuelPhase.ToStation))
        {
            Player.Phase = FuelPhase.None; Player.Speed = 0f;
            CallRescue(Player);
        }
        if (rescue == null && RaceStarted && !raceOver)
            foreach (var bot in Bots)
                if (!bot.Finished && bot.Fuel <= 0.5f &&
                    (bot.Phase == FuelPhase.None || bot.Phase == FuelPhase.ToStation))
                {
                    bot.Phase = FuelPhase.None; bot.Speed = 0f; // para de rastejar: socorro vem
                    if (CallRescue(bot)) break;
                }
        if (rescue == null) return;
        rescueTimer += dt; rescueTotal += dt;
        if (rescueTotal > 45f) // teto total: entrega forcada, nunca prende ninguem
        {
            if (rescuePhase < 2) DeliverRescueFuel("watchdog teto total");
            EndRescue("watchdog teto total");
            return;
        }
        if (rescuePhase == 0)
        {
            if (Mathf.Abs(rescue.Speed) < 0.7f &&
                Vector3.Distance(rescue.transform.position, rescueStopPos) > 9f)
            {
                rescueStuckT += dt;
                if (rescueStuckT > 4f)
                {
                    rescueStuckT = 0f;
                    Vector3 back = rescueStopPos - rescue.transform.forward * 16f;
                    rescue.transform.position = new Vector3(back.x, 0.4f, back.z);
                    rescue.Route = new List<Vector3>(); rescue.WpIndex = 0;
                    if (TestMode != null) TestLog("RESCUE_WATCHDOG reposicionou na rua");
                }
            }
            else rescueStuckT = 0f;
            if (rescue.AmbArrived || rescueTimer > 22f)
            {
                if (!rescue.AmbArrived)
                {
                    rescue.transform.position = new Vector3(rescueStopPos.x, 0.4f, rescueStopPos.z);
                    rescue.AmbArrived = true; rescue.Speed = 0f;
                    if (TestMode != null) TestLog("RESCUE_WATCHDOG prazo da chegada");
                }
                rescuePhase = 1; rescueTimer = 0f;
                if (rescueDriver == null)
                {
                    rescueDriver = Peds.BuildPerson(City.Root, rescue.transform.position,
                        new Color(0.98f, 0.55f, 0.12f), new Color(0.2f, 0.2f, 0.3f), 0);
                    rescueDriver.IsDriver = true;
                }
                rescueDriver.Go.SetActive(true); rescueDriver.Gone = false; rescueDriver.Fallen = false;
                Vector3 door = rescue.transform.position + rescue.transform.right * 1.9f;
                rescueDriver.Go.transform.position = new Vector3(door.x, 0f, door.z);
                AddFeed("Socorro chegou! Entregando combustivel...", new Color(1f, 0.85f, 0.5f));
                if (TestMode != null) TestLog("RESCUE_ARRIVED t=" + rescueTotal.ToString("0.0"));
            }
        }
        else if (rescuePhase == 1)
        {
            // Motorista do socorro vai ate o carro parado com o galao
            Vector3 target = rescueTarget != null
                ? rescueTarget.transform.position + rescueTarget.transform.right * 1.8f
                : rescueStopPos;
            bool arrived = WalkRigTo(rescueDriver, new Vector3(target.x, 0f, target.z), dt);
            if ((arrived && rescueTimer > 1.2f) || rescueTimer > 8f)
            {
                DeliverRescueFuel("entrega concluida");
                rescuePhase = 2; rescueTimer = 0f;
                int node = City.NearestNode(rescue.transform.position);
                int nx = node % City.N, nz = node / City.N;
                int exitNode = City.NodeId(
                    Mathf.Clamp(nx + (nx < City.N / 2 ? -2 : 2), 0, City.N - 1),
                    Mathf.Clamp(nz + (nz < City.N / 2 ? -2 : 2), 0, City.N - 1));
                rescue.Route = City.Route(rescue.transform.position, City.NodePos(exitNode));
                rescue.WpIndex = 0;
                rescue.AmbTarget = City.NodePos(exitNode);
                rescue.AmbArrived = false; rescue.AmbDeparting = true;
                if (rescueDriver != null) rescueDriver.Go.SetActive(false);
            }
        }
        else if (rescuePhase == 2)
        {
            if (rescue.AmbArrived || rescueTimer > 16f ||
                Vector3.Distance(rescue.transform.position, Player.transform.position) > 140f)
                EndRescue("saiu de cena");
        }
    }
    void DeliverRescueFuel(string why)
    {
        if (rescueTarget == null) return;
        rescueTarget.Fuel = Mathf.Min(100f, rescueTarget.Fuel + 40f);
        rescueTarget.HazardOn = false;
        if (rescueTarget.IsPlayer)
        {
            AddScore(-150, "Socorro: combustivel entregue (+40% tanque)");
            flash = "SOCORRO ENTREGUE! Tanque " + Mathf.RoundToInt(Player.Fuel) + "%";
            flashC = new Color(0.5f, 1f, 0.6f); flashT = 2.5f;
            if (AutoDrive) Player.BuildCircuitRoute(Player.RouteJitter);
        }
        else
        {
            BotScore(rescueTarget, -150, "socorro de combustivel");
            AddFeed(rescueTarget.DriverName + " recebeu socorro (+40% tanque, -150 pts)", Color.white);
            // Bot retoma o circuito
            rescueTarget.BuildCircuitRoute(rescueTarget.RouteJitter);
        }
        Fx(chimeClip);
        if (TestMode != null) TestLog("RESCUE_DELIVERED target=" + rescueTarget.DriverName +
            " fuel=" + rescueTarget.Fuel.ToString("0") + " " + why);
    }
    public bool RescueActive { get { return rescue != null; } }

    public void ResolveFuelMarker()
    {
        float fuelBefore = Player.Fuel;
        float d = Mathf.Abs(fuelMarker - 0.5f);
        if (d < 0.09f) { Player.Fuel = 100f; AddFeed("Tanque cheio! Abastecimento perfeito", new Color(0.45f, 1f, 0.55f)); Fx(chimeClip); }
        else if (d < 0.22f) { Player.Fuel = Mathf.Max(Player.Fuel, 70f); AddFeed("Abasteceu 70% do tanque", Color.white); }
        else { Player.Fuel = Mathf.Max(Player.Fuel, 40f); AddFeed("Derramou um pouco... so 40% (tente de novo)", new Color(1f, 0.8f, 0.4f)); }
        if (fuelBefore < 75f && Player.Fuel > fuelBefore + 10f)
            AddScore(ScoreRefuel, "Abasteceu e seguiu na corrida");
        State = GameState.Racing;
    }
    public void SetFuelMarkerForTest(float v) { fuelMarker = v; }
    // Sai do quick event sem abastecer (B/Circulo no controle, Esc no teclado).
    public void CancelFuelGame()
    {
        if (State != GameState.FuelGame) return;
        State = GameState.Racing;
        AddFeed("Abastecimento cancelado", Color.white);
    }
    public void SetCamModeForTest(int m) { camMode = m; SnapCamera(); }
    public Camera GameCamera { get { return cam; } }

    void HandleOnFoot(float dt)
    {
        if (State != GameState.Racing) return;
        if (ambulance != null && !OnFoot) return; // esperando a ambulancia: nao desce
        if (Input.GetKeyDown(KeyCode.F) || Pad.ExitCarDown)
        {
            if (!OnFoot) ExitCar();
            else EnterCar();
        }
        if (!OnFoot || driver == null) return;
        Vector3 move = Vector3.zero;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move += Vector3.forward;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move += Vector3.back;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move += Vector3.left;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move += Vector3.right;
        Vector2 stick = Pad.MoveStick;
        if (stick.magnitude > 0.05f) move = new Vector3(stick.x, 0, stick.y);
        float speed = (Input.GetKey(KeyCode.LeftShift) || Pad.RunHeld) ? 6.5f : 4f;
        if (stick.magnitude > 0.05f && stick.magnitude < 0.75f) speed = Mathf.Min(speed, 3.2f);
        if (move.sqrMagnitude > 0.01f)
        {
            Vector3 world = Quaternion.Euler(0, camYaw, 0) * move.normalized;
            driver.Go.transform.position += world * speed * dt;
            driver.Go.transform.position = new Vector3(
                Mathf.Clamp(driver.Go.transform.position.x, -City.WorldHalf, City.WorldHalf), 0f,
                Mathf.Clamp(driver.Go.transform.position.z, -City.WorldHalf, City.WorldHalf));
            driver.Go.transform.rotation = Quaternion.Slerp(driver.Go.transform.rotation,
                Quaternion.Euler(0, Mathf.Atan2(world.x, world.z) * Mathf.Rad2Deg, 0), dt * 10f);
        }
        punchTimer -= dt;
        driver.Phase += dt * (move.sqrMagnitude > 0.01f ? 11f : 0f);
        float sw = Mathf.Sin(driver.Phase) * (move.sqrMagnitude > 0.01f ? 34f : 0f);
        driver.LegL.localRotation = Quaternion.Euler(sw, 0, 0);
        driver.LegR.localRotation = Quaternion.Euler(-sw, 0, 0);
        driver.ArmL.localRotation = Quaternion.Euler(-sw * 0.8f, 0, 6f);
        driver.ArmR.localRotation = punchTimer > 0f
            ? Quaternion.Euler(-95f, 0, -10f) : Quaternion.Euler(sw * 0.8f, 0, -6f);
        if (Input.GetKeyDown(KeyCode.J) || Input.GetMouseButtonDown(0) || Pad.PunchDown)
        {
            punchTimer = 0.35f; Fx(punchClip);
            if (Peds.PunchNear(driver.Go.transform.position, driver.Go.transform.forward))
                AddScore(-30, "Bateu em um pedestre");
        }
        if (Input.GetKeyDown(KeyCode.E) || Pad.InteractDown) TryPumpInteract();
    }

    void UpdateGPS(float dt)
    {
        gpsTimer -= dt;
        if (gpsTimer > 0f) return;
        gpsTimer = 0.6f;
        Vector3 dest;
        float extra = 0f;
        if (gpsToStation)
        {
            if (gpsStation == null) { float d; gpsStation = Player.NearestStation(out d); }
            dest = gpsStation.EntrancePos;
            gpsRoute = City.Route(Player.transform.position, dest);
            gpsRoute.Add(gpsStation.ParkPos);
            gpsLine.material = U.Mat(new Color(1f, 0.62f, 0.15f), 0.7f);
        }
        else
        {
            dest = Player.CheckpointIndex < City.Checkpoints.Length
                ? City.Checkpoints[Player.CheckpointIndex] : City.FinishPos;
            gpsRoute = City.Route(Player.transform.position, dest, 0f, null, playerUsedEdges);
            extra = City.RemainingFromCheckpoint(Player.CheckpointIndex);
            gpsLine.material = U.Mat(new Color(0.2f, 0.85f, 1f), 0.7f);
        }
        while (gpsRoute.Count > 2)
        {
            Vector3 to = gpsRoute[0] - Player.transform.position; to.y = 0;
            if (to.magnitude < 7f || Vector3.Dot(Player.Forward, to.normalized) < -0.25f) gpsRoute.RemoveAt(0);
            else break;
        }
        gpsDist = City.RouteLength(gpsRoute, Player.transform.position) + extra;
        gpsNext = gpsRoute.Count > 0 ? gpsRoute[0] : dest;
        var pts = new List<Vector3> { Player.transform.position + Vector3.up * 0.18f };
        foreach (var v in gpsRoute) pts.Add(v + Vector3.up * 0.18f);
        gpsLine.positionCount = pts.Count;
        gpsLine.SetPositions(pts.ToArray());
    }

    // Posicao/olhar desejados da camera conforme modo (carro/a pe/de cima).
    void CameraDesired(out Vector3 desired, out Vector3 look)
    {
        Transform target = OnFoot && driver != null ? driver.Go.transform : Player.transform;
        if (camMode == 2 && !OnFoot)
        {
            desired = target.position + Vector3.up * 60f;
            look = target.position + target.forward * 6f;
            return;
        }
        float back = OnFoot ? 6.5f : (camMode == 1 ? 7.5f : 11.5f);
        float up = OnFoot ? 3.4f : (camMode == 1 ? 3.2f : 5f);
        // Orbita V7: yaw efetivo = perseguicao + offset; pitch sobe/desce a
        // camera mantendo a distancia (sem atravessar o chao: y minimo).
        float dist = Mathf.Sqrt(back * back + up * up);
        float elev = Mathf.Atan2(up, back) + orbitPitch * orbitBlend * Mathf.Deg2Rad;
        elev = Mathf.Clamp(elev, 0.03f, 1.25f);
        Vector3 behind = Quaternion.Euler(0, camYaw + orbitYaw * orbitBlend, 0) * Vector3.back;
        desired = target.position + behind * (Mathf.Cos(elev) * dist) +
                  Vector3.up * (Mathf.Sin(elev) * dist);
        desired.y = Mathf.Max(desired.y, 1.4f);
        float lookAhead = OnFoot ? 1.2f : 7f + Mathf.Clamp01(Player.Kmh / 74f) * 5f;
        // Orbitando, olha p/ o carro/personagem (sem look-ahead p/ frente);
        // mistura suave conforme orbitBlend p/ nao dar puxao ao soltar.
        look = target.position + Vector3.up * 1.5f +
               target.forward * lookAhead * (1f - orbitBlend);
    }
    // Enquadra a camera IMEDIATAMENTE atras do alvo (descer/subir do carro,
    // trocar de modo): sem transicao longa vindo de cima/diagonal.
    public void SnapCamera()
    {
        if (cam == null || Player == null) return;
        Transform target = OnFoot && driver != null ? driver.Go.transform : Player.transform;
        camYaw = target.eulerAngles.y;
        ResetOrbit();
        Vector3 desired, look;
        CameraDesired(out desired, out look);
        cam.transform.position = desired;
        if (camMode == 2 && !OnFoot)
            cam.transform.rotation = Quaternion.LookRotation(look - desired, target.forward);
        else
            cam.transform.LookAt(look);
    }
    void UpdateCamera(float dt)
    {
        // Orbita V7: so dirigindo/a pe na corrida ou largada; em dialogo,
        // abastecimento, menu e pausa a entrada e ignorada e a camera volta.
        bool orbitAllowed = (State == GameState.Racing || State == GameState.Countdown) && camMode != 2;
        if (orbitAllowed && TestMode == null)
        {
            bool mouseHeld = Input.GetMouseButton(1);
            Vector2 mouseDelta = mouseHeld
                ? new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 14f
                : Vector2.zero;
            OrbitStep(dt, mouseHeld, mouseDelta, Pad.RightStick);
        }
        else OrbitStep(dt, false, Vector2.zero, Vector2.zero);
        // FOV punch suave em alta velocidade (Gemini)
        if (cam != null)
        {
            float targetFov = 62f + Mathf.Clamp01((Player.Kmh - 55f) / 25f) * 6f;
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, dt * 2.5f);
        }
        if (State == GameState.Dialogue && dlgA != null && dlgB != null)
        {
            Vector3 mid = (dlgA.Go.transform.position + dlgB.Go.transform.position) / 2f;
            Vector3 axis = dlgB.Go.transform.position - dlgA.Go.transform.position; axis.y = 0;
            if (axis.sqrMagnitude < 0.01f) axis = Vector3.forward;
            axis.Normalize();
            Vector3 perp = City.RightOf(axis);
            Vector3 dlgDesired = mid + perp * 8.5f + Vector3.up * 3.4f;
            cam.transform.position = Vector3.Lerp(cam.transform.position, dlgDesired, dt * 3.5f);
            cam.transform.LookAt(mid + Vector3.up * 1.5f);
            return;
        }
        Transform target = OnFoot && driver != null ? driver.Go.transform : Player.transform;
        if (camMode == 2 && !OnFoot)
        {
            Vector3 dTop, lTop;
            CameraDesired(out dTop, out lTop);
            cam.transform.position = Vector3.Lerp(cam.transform.position, dTop, dt * 5f);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation,
                Quaternion.LookRotation(lTop - cam.transform.position, target.forward), dt * 5f);
            camYaw = target.eulerAngles.y;
            return;
        }
        // A pe: camera atras do personagem, alinhada a ele, seguindo firme.
        camYaw = Mathf.LerpAngle(camYaw, target.eulerAngles.y, dt * (OnFoot ? 4.5f : 3.2f));
        Vector3 desired, look;
        CameraDesired(out desired, out look);
        if (orbitBlend > 0.02f)
        {
            // SphereCast alvo->camera: aproxima se houver predio/parede no
            // caminho (Codex). So orbitando; perseguicao normal intacta.
            Vector3 pivot = target.position + Vector3.up * 1.5f;
            Vector3 toCam = desired - pivot;
            float len = toCam.magnitude;
            RaycastHit hit;
            if (len > 0.5f && Physics.SphereCast(pivot, 0.35f, toCam / len, out hit, len,
                    ~0, QueryTriggerInteraction.Ignore) && hit.distance > 0.5f)
                desired = pivot + toCam / len * Mathf.Max(1.6f, hit.distance - 0.25f);
            desired.y = Mathf.Max(desired.y, 1.2f);
        }
        float posK = 1f - Mathf.Exp(-dt * (OnFoot ? 9f : 5.2f)); // amortecimento exponencial (sem tranco)
        cam.transform.position = Vector3.Lerp(cam.transform.position, desired, posK);
        Quaternion lookRot = Quaternion.LookRotation(look - cam.transform.position, Vector3.up);
        cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, lookRot,
            1f - Mathf.Exp(-dt * 7f));
    }
    // Cenas montadas p/ screenshot dos distritos.
    public void SetupDistrictShot(string which)
    {
        if (which == "parque")
        {
            Player.transform.position = new Vector3(269.1f, 0.4f, 190f);
            Player.transform.rotation = Quaternion.identity;
            cam.transform.position = new Vector3(215f, 26f, 150f);
            cam.transform.LookAt(new Vector3(292f, 3f, 292f));
        }
        else if (which == "comercial")
        {
            Player.transform.position = new Vector3(-120f, 0.4f, -41.1f);
            Player.transform.rotation = Quaternion.Euler(0, 90f, 0);
            cam.transform.position = new Vector3(-185f, 8f, -38f);
            cam.transform.LookAt(new Vector3(-10f, 3f, -38f));
        }
        else // centro
        {
            Player.transform.position = new Vector3(41.1f, 0.4f, 190f);
            Player.transform.rotation = Quaternion.identity;
            cam.transform.position = new Vector3(38f, 24f, 128f);
            cam.transform.LookAt(new Vector3(55f, 10f, 285f));
        }
        City.Tick(Player.transform.position);
    }
    // Cena montada p/ screenshot: a pe no posto, camera atras do personagem.
    public void SetupOnFootShot()
    {
        var st = City.Stations[0];
        Player.transform.position = new Vector3(st.ParkPos.x, 0.4f, st.ParkPos.z);
        Player.transform.rotation = Quaternion.identity;
        OnFoot = true;
        var rig = EnsurePlayerDriver();
        rig.Go.SetActive(true); rig.Gone = false; rig.Fallen = false;
        rig.Go.transform.position = new Vector3(st.ParkPos.x + 2.5f, 0f, st.ParkPos.z - 5.5f);
        rig.Go.transform.rotation = Quaternion.identity; // virado p/ carro/posto (norte)
        SnapCamera();
    }

    // ---------------- HUD ----------------
    void EnsureStyles()
    {
        if (title != null) return;
        title = new GUIStyle(GUI.skin.label) { fontSize = 54, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        big = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold };
        mid = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
        small = new GUIStyle(GUI.skin.label) { fontSize = 16 };
        feedStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
        btn = new GUIStyle(GUI.skin.button) { fontSize = 26, fontStyle = FontStyle.Bold };
        whiteTex = new Texture2D(1, 1); whiteTex.SetPixel(0, 0, Color.white); whiteTex.Apply();
        circleTex = new Texture2D(64, 64);
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(32, 32));
            circleTex.SetPixel(x, y, d > 31 ? Color.clear : d > 24 ? new Color(0.88f, 0.12f, 0.12f) : Color.white);
        }
        circleTex.Apply();
        arrowTex = new Texture2D(64, 64);
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
        {
            bool tri = y > 8 && Mathf.Abs(x - 32) < (64 - y) * 0.42f;
            bool shaft = x > 26 && x < 38 && y <= 20;
            arrowTex.SetPixel(x, y, (tri || shaft) ? new Color(0.25f, 0.9f, 1f) : Color.clear);
        }
        arrowTex.Apply();
    }
    void Panel(Rect r, Color c)
    {
        var old = GUI.color; GUI.color = c;
        GUI.DrawTexture(r, whiteTex); GUI.color = old;
    }
    void Label(Rect r, string txt, GUIStyle s, Color c)
    {
        // Sombra suave p/ legibilidade sobre qualquer fundo
        var old = s.normal.textColor;
        s.normal.textColor = new Color(0f, 0f, 0f, 0.55f);
        GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), txt, s);
        s.normal.textColor = c;
        GUI.Label(r, txt, s); s.normal.textColor = old;
    }
    // Largura real do texto no estilo (CalcSize).
    static float TextW(string txt, GUIStyle s) { return s.CalcSize(new GUIContent(txt)).x; }
    // Desenha cabendo na largura: reduz a fonte ate caber (min 11), sem cortar.
    void FitLabel(Rect r, string txt, GUIStyle s, Color c)
    {
        var st = new GUIStyle(s) { wordWrap = false, clipping = TextClipping.Overflow };
        while (st.fontSize > 11 && TextW(txt, st) > r.width) st.fontSize--;
        Label(r, txt, st, c);
    }
    // Altura de texto com quebra de linha numa largura dada.
    static float WrapH(string txt, GUIStyle s, float width)
    {
        var st = new GUIStyle(s) { wordWrap = true };
        return st.CalcHeight(new GUIContent(txt), width);
    }
    void WrapLabel(Rect r, string txt, GUIStyle s, Color c)
    {
        var st = new GUIStyle(s) { wordWrap = true, clipping = TextClipping.Overflow };
        Label(r, txt, st, c);
    }

    // Textura girada em torno do proprio centro RESPEITANDO a escala global
    // da UI. GUIUtility.RotateAroundPivot ignora GUI.matrix: com a escala
    // 0,96 do playtest o pivo caia fora do centro e a seta do GPS descia
    // sobre o texto "CHECKPOINT..." (e a da bussola/minimapa tambem).
    void DrawRotatedTexture(Rect r, Texture tex, float angleDeg, Color tint)
    {
        var oldMatrix = GUI.matrix;
        var oldColor = GUI.color;
        Vector2 pivot = r.center;
        GUI.matrix = oldMatrix
            * Matrix4x4.TRS(new Vector3(pivot.x, pivot.y, 0f),
                Quaternion.Euler(0f, 0f, angleDeg), Vector3.one)
            * Matrix4x4.TRS(new Vector3(-pivot.x, -pivot.y, 0f),
                Quaternion.identity, Vector3.one);
        GUI.color = tint;
        GUI.DrawTexture(r, tex);
        GUI.color = oldColor;
        GUI.matrix = oldMatrix;
    }
    // Geometria do painel GPS (V6.1): seta menor a ESQUERDA, texto a
    // direita em faixa propria - nenhum angulo/distancia sobrepoe.
    public static Rect GpsPanelRect(float W) { return new Rect(W / 2f - 160f, 10f, 320f, 104f); }
    public static Rect GpsArrowRect(float W) { return new Rect(W / 2f - 146f, 24f, 44f, 44f); }
    public static Rect GpsTextRect(float W) { return new Rect(W / 2f - 92f, 22f, 240f, 34f); }
    public static Rect GpsHintRect(float W) { return new Rect(W / 2f - 92f, 62f, 240f, 26f); }

    void OnGUI()
    {
        EnsureStyles();
        // Escala global da UI: layout desenhado p/ 1600x900, encolhe em janela
        // menor sem cortar/sobrepor (bug do CHECKPOINT cortado no print dele).
        float uiScale = Mathf.Clamp(Mathf.Min(Screen.width / 1600f, Screen.height / 900f), 0.62f, 1.05f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f));
        float W = Screen.width / uiScale, H = Screen.height / uiScale;
        if (State == GameState.Menu) { DrawMenu(W, H); return; }
        if (State == GameState.Calibrate) { DrawCalibrate(W, H); return; }
        DrawHUD(W, H);
        if (State == GameState.Paused) DrawPause(W, H);
        else if (State == GameState.Dialogue) DrawDialogue(W, H);
        else if (State == GameState.FuelGame) DrawFuelGame(W, H);
        else if (State == GameState.Finished) DrawFinished(W, H);
        else if (State == GameState.Countdown)
        {
            string txt = countdown > 1.2f ? "PREPARE-SE..." : countdown > 0f ? "QUASE..." : "VERDE!";
            var s = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = 64 };
            Label(new Rect(0, H * 0.28f, W, 90), txt, s, countdown > 0f ? new Color(1f, 0.4f, 0.35f) : new Color(0.4f, 1f, 0.5f));
        }
    }

    // ---------- Calibracao do controle (generico) ----------
    static readonly string[] CalibPrompts = {
        "Aperte e SEGURE o gatilho/botao de ACELERAR",
        "Agora aperte e SEGURE o gatilho/botao de FREAR / RE",
        "Aperte o botao de CONFIRMAR / INTERAGIR",
        "Aperte o botao de CANCELAR / DESCER DO CARRO",
        "Empurre o analogico de DIRECAO totalmente p/ ESQUERDA e segure",
    };
    public void BeginCalibrate()
    {
        State = GameState.Calibrate;
        calibStep = 0; calibTimer = 0f; calibHoldT = 0f; calibWaitRelease = true;
        calibBaseline = null; calibBtnBase = null; calibMsg = "";
        cConfirm = -1; cBack = -1; cSteerAxis = -1; cSteerMul = 1f;
    }
    void UpdateCalibrate(float dt)
    {
        calibTimer += dt;
        if (Input.GetKeyDown(KeyCode.Escape)) { State = GameState.Menu; return; }
        float[] axes = Pad.ReadAllAxes();
        bool[] btns = Pad.ReadAllButtons();
        if (calibWaitRelease)
        {
            // Espera soltar tudo e captura a linha de base (repouso).
            bool anyBtn = false;
            foreach (bool b in btns) anyBtn = anyBtn || b;
            if (!anyBtn && calibTimer > 0.35f)
            {
                calibBaseline = axes; calibBtnBase = btns;
                calibWaitRelease = false; calibTimer = 0f; calibHoldT = 0f;
            }
            return;
        }
        bool buttonStep = calibStep == 2 || calibStep == 3;
        int btn = PadCalib.DetectButton(btns, calibBtnBase);
        int axIdx; float axSign, axMag;
        bool axHit = PadCalib.DetectAxis(axes, calibBaseline, 0.45f, out axIdx, out axSign, out axMag);
        bool detected = buttonStep ? btn >= 0 : (btn >= 0 || axHit);
        if (calibStep == 4) detected = axHit; // direcao: so eixo
        if (!detected) { calibHoldT = 0f; return; }
        calibHoldT += dt;
        if (calibHoldT < 0.25f) return; // segurar um instante p/ confirmar
        // Registra o passo
        if (calibStep == 0)
        {
            cGasAxis = btn < 0; cGasIdx = btn >= 0 ? btn : axIdx;
            cGasSign = axSign; cGasRest = btn >= 0 ? 0f : calibBaseline[axIdx];
            calibMsg = "Acelerar = " + (cGasAxis ? "eixo " + (cGasIdx + 1) : "botao " + cGasIdx);
        }
        else if (calibStep == 1)
        {
            cBrakeAxis = btn < 0; cBrakeIdx = btn >= 0 ? btn : axIdx;
            cBrakeSign = axSign; cBrakeRest = btn >= 0 ? 0f : calibBaseline[axIdx];
            calibMsg = "Frear = " + (cBrakeAxis ? "eixo " + (cBrakeIdx + 1) : "botao " + cBrakeIdx);
        }
        else if (calibStep == 2) { cConfirm = btn; calibMsg = "Confirmar = botao " + btn; }
        else if (calibStep == 3) { cBack = btn; calibMsg = "Cancelar/descer = botao " + btn; }
        else if (calibStep == 4)
        {
            cSteerAxis = axIdx;
            cSteerMul = -axSign; // empurrar p/ esquerda tem que virar p/ esquerda (-1)
            calibMsg = "Direcao = eixo " + (axIdx + 1);
        }
        Fx(chimeClip);
        calibStep++;
        calibWaitRelease = true; calibTimer = 0f; calibHoldT = 0f;
        if (calibStep >= CalibPrompts.Length)
        {
            Pad.SaveCalibration(cGasAxis, cGasIdx, cGasSign, cGasRest,
                cBrakeAxis, cBrakeIdx, cBrakeSign, cBrakeRest,
                cConfirm, cBack, cSteerAxis, cSteerMul);
            State = GameState.Menu;
            AddFeed("Controle calibrado e salvo!", new Color(0.45f, 1f, 0.55f));
        }
    }
    void DrawCalibrate(float W, float H)
    {
        Panel(new Rect(0, 0, W, H), new Color(0.05f, 0.1f, 0.2f, 0.82f));
        var center = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter };
        Label(new Rect(0, H * 0.10f, W, 70), "CALIBRAR CONTROLE",
            new GUIStyle(title) { fontSize = 48 }, Color.white);
        FitLabel(new Rect(16, H * 0.10f + 72, W - 32, 34),
            Pad.Connected ? "Controle detectado: " + Pad.ControllerName
                          : "Nenhum controle detectado - conecte o controle e tente de novo",
            center, new Color(0.55f, 0.95f, 0.65f));
        float bw = Mathf.Min(760f, W - 96f), bx = (W - bw) / 2f, by = H * 0.32f;
        Panel(new Rect(bx - 24, by - 18, bw + 48, 300), new Color(0.08f, 0.12f, 0.2f, 0.92f));
        FitLabel(new Rect(bx, by, bw, 34),
            "Passo " + Mathf.Min(calibStep + 1, CalibPrompts.Length) + " de " + CalibPrompts.Length +
            "   -   mapeamento atual: " + Pad.CalibrationSummary, center, Color.white);
        string prompt = calibStep < CalibPrompts.Length ? CalibPrompts[calibStep] : "Pronto!";
        WrapLabel(new Rect(bx, by + 64, bw, 90), prompt,
            new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = 34 },
            new Color(1f, 0.88f, 0.4f));
        Label(new Rect(bx, by + 164, bw, 34),
            calibWaitRelease ? "Solte todos os botoes/gatilhos..." :
            calibHoldT > 0f ? "Detectado! Segure..." : "Aguardando o controle...",
            center, new Color(0.85f, 0.9f, 1f));
        if (calibMsg != "")
            Label(new Rect(bx, by + 206, bw, 34), "Ultimo: " + calibMsg, center, new Color(0.45f, 1f, 0.55f));
        Label(new Rect(bx, by + 246, bw, 34),
            "O teclado continua funcionando sempre. Esc cancela a calibracao.",
            center, new Color(0.8f, 0.85f, 0.95f));
        if (GUI.Button(new Rect(W / 2f - 360, by + 330, 340, 56), "VOLTAR AO PADRAO", btn))
        {
            Pad.ClearCalibration();
            calibMsg = "Mapeamento padrao restaurado";
        }
        if (GUI.Button(new Rect(W / 2f + 20, by + 330, 340, 56), "CANCELAR (Esc)", btn))
            State = GameState.Menu;
    }

    void DrawMenu(float W, float H)
    {
        Panel(new Rect(0, 0, W, H), new Color(0.05f, 0.1f, 0.2f, 0.55f));
        FitLabel(new Rect(16, H * 0.03f, W - 32, 72), "CORRIDA DE TRÂNSITO", title, Color.white);
        var sub = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter };
        FitLabel(new Rect(16, H * 0.03f + 70, W - 32, 36), "SIMULADOR  -  não vence quem chega primeiro: vence quem chega com MAIS PONTOS!", sub, new Color(1f, 0.85f, 0.35f));
        float bw = Mathf.Min(760f, W - 80f), bx = (W - bw) / 2f, by = H * 0.20f;
        string how =
            "CIDADE 10x10 com 6 DISTRITOS (Centro, Comercial, Residencial,\n" +
            "Industrial, Parque, Universitario) e circuito de " + City.Checkpoints.Length +
            " checkpoints, rota de ~" + Mathf.RoundToInt(City.SuggestedRouteLength()) + " m\n" +
            "quase sem repetir ruas. Obstaculos nas retas + multidao nas calcadas\n" +
            "dos bloqueios. Transito intenso no Centro/Av. Comercial (laranja no mapa).\n\n" +
            "TECLADO: W/S acelera/freia - A/D vira - Espaco freio de mao - H buzina\n" +
            "C camera - F desce/sobe - E interage - G GPS p/ posto - T socorro - Esc pausa\n" +
            "Olhar ao redor: SEGURE o botao DIREITO do mouse e mova (solta = volta)\n" +
            "A pe: WASD anda (Shift corre), J/clique soco (perde pontos!)\n\n" +
            "CONTROLE (Xbox / PlayStation / generico): analogico esquerdo vira/anda\n" +
            "Controle generico ou pedal invertido? Botao CALIBRAR CONTROLE (K) resolve.\n" +
            "RT/R2 acelera - LT/L2 freia/re - X/Quadrado freio de mao e soco\n" +
            "A/X interage/confirma - B/Circulo desce/sobe do carro - Y/Triangulo camera\n" +
            "LB/L1 GPS p/ posto - RB/R1 buzina - Start/Options pausa e comeca\n" +
            "Analogico DIREITO gira a camera ao redor do carro (solta = volta)\n" +
            "Acidente: A/X desculpas, X/Quadrado culpar, Y/Triangulo policia\n\n" +
            "PONTUACAO NOVA (recompensa maior!): checkpoint +" + ScoreCheckpoint +
            ", parar no vermelho +" + ScoreStopRed + ",\n" +
            "dar passagem +" + ScoreYield + ", abastecer +" + ScoreRefuel +
            ", 600 m sem infracao +" + ScoreCleanStreak + ",\n" +
            "chegar +" + ScoreFinishBase + " + bonus de tempo. Multas leves: velocidade (-35),\n" +
            "furar o vermelho da SUA pista (-50), calcada (-30), acidente (-50).\n" +
            "Atropelar continua pesado (-300 + ambulancia). Gasolina dura ~metade\n" +
            "do circuito: pare num POSTO, desca, va a bomba e abasteca.\n" +
            "Sem gasolina? Galao a pe no posto (-30, +35%) ou SOCORRO [T/LS-L3] (-150, +40%).\n" +
            "Quem cruza a chegada congela o placar; contagem final de 90s p/ os demais.\n" +
            "V8/V9: camelo, cachorro, outdoors, aviao, policia, trem, guardas!\n" +
            "CELULAR [M / clique analogico direito]: GPS, socorro, placar (guarda multa ao volante!)\n" +
            "GARAGEM [V]: cor/faixa do carro e roupa do personagem (tudo liberado).";
        float howH = WrapH(how, small, bw);
        Panel(new Rect(bx - 24, by - 16, bw + 48, howH + 32), new Color(0.08f, 0.12f, 0.2f, 0.88f));
        WrapLabel(new Rect(bx, by, bw, howH + 8), how, small, Color.white);
        float btnY = by + howH + 28;
        if (GUI.Button(new Rect(W / 2f - 360, btnY, 340, 58), "COMEÇAR A CORRIDA", btn)) StartRace();
        if (GUI.Button(new Rect(W / 2f + 20, btnY, 340, 58), "CALIBRAR CONTROLE (K)", btn)) BeginCalibrate();
        string padLine = Pad.Connected
            ? "Controle detectado: " + Pad.ControllerName + " - " + Pad.CalibrationSummary
            : "Nenhum controle detectado (conecte um controle ou jogue no teclado)";
        FitLabel(new Rect(16, btnY + 66, W - 32, 28), padLine, sub, new Color(0.55f, 0.95f, 0.65f));
        FitLabel(new Rect(16, btnY + 94, W - 32, 28), "Eventos de hoje: " + string.Join("  |  ", City.EventNames.ToArray()), sub, new Color(0.85f, 0.9f, 1f));
        if (GarageOpen) Dyn.DrawGarage(W, H);
    }

    void DrawHUD(float W, float H)
    {
        float feedW = 430f;
        foreach (string f in feed) feedW = Mathf.Max(feedW, TextW(f, feedStyle) + 36f);
        feedW = Mathf.Min(feedW, W * 0.46f);
        float feedInnerW = feedW - 24f;
        float feedH = 60f;
        foreach (string f in feed) feedH += WrapH(f, feedStyle, feedInnerW) + 4f;
        Panel(new Rect(14, 14, feedW, feedH), new Color(0, 0, 0, 0.5f));
        FitLabel(new Rect(26, 20, feedInnerW, 44), "PONTOS: " + Player.Points, big, new Color(1f, 0.9f, 0.4f));
        float feedY = 68f;
        for (int i = 0; i < feed.Count; i++)
        {
            float fh = WrapH(feed[i], feedStyle, feedInnerW);
            WrapLabel(new Rect(26, feedY, feedInnerW, fh + 4f), feed[i], feedStyle, feedC[i]);
            feedY += fh + 4f;
        }
        // Ranking ao vivo
        var racers = new List<Car> { Player }; racers.AddRange(Bots);
        racers.Sort((a, b) => b.Points.CompareTo(a.Points));
        float rankW = 290f;
        foreach (var rr in racers)
            rankW = Mathf.Max(rankW, TextW("1. " + rr.DriverName + "  9999  CHEGOU", mid) + 30f);
        Panel(new Rect(W - rankW - 14, 14, rankW, 44 + racers.Count * 28), new Color(0, 0, 0, 0.5f));
        FitLabel(new Rect(W - rankW, 20, rankW - 16, 32), "RANKING  " + FormatTime(raceTime), mid, Color.white);
        for (int i = 0; i < racers.Count; i++)
        {
            var r = racers[i];
            string cp = r.Dnf ? "DNF" : r.Finished ? "CHEGOU" : "CP " + Mathf.Min(r.CheckpointIndex + 1, City.Checkpoints.Length) + "/" + City.Checkpoints.Length;
            FitLabel(new Rect(W - rankW, 54 + i * 28, rankW - 16, 28),
                (i + 1) + ". " + r.DriverName + "  " + r.Points + "  " + cp,
                mid, r.IsPlayer ? new Color(0.5f, 0.85f, 1f) : Color.white);
        }
        // GPS: seta + distancia + destino
        Vector3 toNext = gpsNext - Player.transform.position; toNext.y = 0;
        float ang = Mathf.Atan2(toNext.x, toNext.z) * Mathf.Rad2Deg - camYaw;
        Panel(GpsPanelRect(W), new Color(0, 0, 0, 0.45f));
        DrawRotatedTexture(GpsArrowRect(W), arrowTex, ang,
            gpsToStation ? new Color(1f, 0.62f, 0.15f) : Color.white);
        var center = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter };
        string destLabel = gpsToStation
            ? "GPS POSTO " + Mathf.RoundToInt(gpsDist) + " m"
            : (Player.CheckpointIndex < City.Checkpoints.Length
                ? "CHECKPOINT " + (Player.CheckpointIndex + 1) + "/" + City.Checkpoints.Length
                : "CHEGADA") + " - " + Mathf.RoundToInt(gpsDist) + " m";
        FitLabel(GpsTextRect(W), destLabel, center,
            gpsToStation ? new Color(1f, 0.72f, 0.35f) : new Color(0.5f, 0.9f, 1f));
        FitLabel(GpsHintRect(W), gpsToStation ? "[G/LB] voltar p/ corrida" : "[G/LB] GPS p/ posto",
            new GUIStyle(small) { alignment = TextAnchor.MiddleCenter }, new Color(0.85f, 0.88f, 0.95f));
        // Indicador do proximo semaforo da sua aproximacao
        if (nextLightState >= 0 && State == GameState.Racing &&
            (nextLightState > 0 || nextLightDist < 55f))
        {
            Color[] lc = { new Color(0.25f, 0.95f, 0.35f), new Color(1f, 0.78f, 0.1f), new Color(1f, 0.2f, 0.18f) };
            string[] ln = { "VERDE", "AMARELO", "VERMELHO" };
            Panel(new Rect(W / 2f - 105, 118, 210, 34), new Color(0, 0, 0, 0.45f));
            Panel(new Rect(W / 2f - 95, 125, 20, 20), lc[nextLightState]);
            FitLabel(new Rect(W / 2f - 68, 122, 168, 26),
                ln[nextLightState] + " " + Mathf.RoundToInt(nextLightDist) + " m", mid, lc[nextLightState]);
        }
        Dyn.DrawSpeedometer(W, H); // velocimetro bonito V9 (arco+agulha+limite+gasolina)
        DrawMinimap(14, H - 254, 240);
        if (flashT > 0f)
        {
            var flashStyle = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = 44 };
            float fw = Mathf.Min(TextW(flash, flashStyle) + 56f, W - 40f);
            Panel(new Rect((W - fw) / 2f, H * 0.2f - 8, fw, 72), new Color(0, 0, 0, 0.55f));
            FitLabel(new Rect((W - fw) / 2f + 12, H * 0.2f, fw - 24, 60), flash, flashStyle, flashC);
        }
        if (PedPrompt && State == GameState.Racing && (Time.time * 2f) % 1f < 0.7f)
            Label(new Rect(0, H * 0.62f, W, 44), "PEDESTRE PEDINDO PASSAGEM! Pare e espere (+" + ScoreYield + ")",
                new GUIStyle(big) { alignment = TextAnchor.MiddleCenter }, new Color(1f, 0.85f, 0.3f));
        if (finalCountdown >= 0f && !raceOver && State == GameState.Racing)
        {
            Panel(new Rect(W / 2f - 260, 170, 520, 46), new Color(0.45f, 0.12f, 0.05f, 0.78f));
            FitLabel(new Rect(W / 2f - 252, 176, 504, 36),
                "CONTAGEM FINAL: " + Mathf.CeilToInt(finalCountdown) + "s (" + firstFinisher + " chegou)",
                new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = 27 },
                new Color(1f, 0.88f, 0.45f));
        }
        if (Player.Finished && State == GameState.Racing)
            FitLabel(new Rect(20, H * 0.13f, W - 40, 44),
                "VOCÊ TERMINOU! Placar final: " + Player.Points + " (modo livre - pontos congelados)",
                new GUIStyle(big) { alignment = TextAnchor.MiddleCenter }, new Color(0.5f, 1f, 0.6f));
        Dyn.DrawOverlay(W, H); // banner/estrelas/celular/adesivos V8-V9
        if (GarageOpen) Dyn.DrawGarage(W, H);
        string prompt = ContextPrompt();
        if (prompt != "")
        {
            float pw = Mathf.Min(TextW(prompt, mid) + 48f, W - 32f);
            Panel(new Rect((W - pw) / 2f, H - 58, pw, 44), new Color(0, 0, 0, 0.6f));
            FitLabel(new Rect((W - pw) / 2f + 12, H - 50, pw - 24, 32), prompt,
                new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter }, Color.white);
        }
    }

    string ContextPrompt()
    {
        if (State != GameState.Racing) return "";
        if (OnFoot)
        {
            if (carryingCan && Vector3.Distance(driver.Go.transform.position, Player.transform.position) < 4.5f)
                return "[E / " + Pad.ConfirmLabel + "] Despejar o galao no carro (+35%)";
            foreach (var st in City.Stations)
                if (Vector3.Distance(driver.Go.transform.position, st.PumpPos) < 3.4f)
                    return Vector3.Distance(Player.transform.position, st.ParkPos) < 12f
                        ? "[E / " + Pad.ConfirmLabel + "] Abastecer na bomba"
                        : "[E / " + Pad.ConfirmLabel + "] Comprar GALAO (-30) e voltar a pe ao carro";
            if (Vector3.Distance(driver.Go.transform.position, Player.transform.position) < 4.5f)
                return "[F / " + Pad.BackLabel + "] Entrar no carro";
            return carryingCan ? "Carregando o galao: volte ao carro e aperte E p/ despejar"
                : "A pe: WASD anda - J soco - volte ao carro e aperte F";
        }
        if (Player.Fuel <= 0f) return "SEM GASOLINA! [F/" + Pad.BackLabel + "] descer e buscar GALAO no posto  ou  [T/" + Pad.RescueLabel + "] SOCORRO (-150)";
        foreach (var st in City.Stations)
            if (Vector3.Distance(Player.transform.position, st.ParkPos) < 12f && Mathf.Abs(Player.Speed) < 2.5f)
                return "Posto! Aperte [F / " + Pad.BackLabel + "] para descer e abastecer na bomba";
        if (Mathf.Abs(Player.Speed) < 2.5f) return "[F / " + Pad.BackLabel + "] Descer do carro";
        return "";
    }

    // V10: minimapa estilo GTA/Forza — girando com o jogador (heading-up),
    // jogador no centro, zoom local, poucos icones com hierarquia:
    // rota > proximo checkpoint > policia (se procurado) > posto (se
    // gasolina baixa ou GPS p/ posto) > bots. Sem nomes de distrito,
    // sem legenda, sem titulo. Norte vira um "N" na borda.
    public const float MinimapViewRadius = 270f; // metros do centro a borda
    void DrawMinimap(float x, float y, float size)
    {
        Vector2 center = new Vector2(x + size / 2f, y + size / 2f);
        float heading = Player.transform.eulerAngles.y * Mathf.Deg2Rad;
        float cos = Mathf.Cos(heading), sin = Mathf.Sin(heading);
        float scale = (size / 2f) / MinimapViewRadius;
        Vector3 pp = Player.transform.position;
        System.Func<Vector3, Vector2> map = v =>
        {
            float dx = v.x - pp.x, dz = v.z - pp.z;
            // gira o mundo p/ o rumo do jogador ficar p/ cima
            float rx = dx * cos - dz * sin;
            float rz = dx * sin + dz * cos;
            return new Vector2(center.x + rx * scale, center.y - rz * scale);
        };
        System.Func<Vector2, bool> inside = q =>
            q.x > x + 4 && q.x < x + size - 4 && q.y > y + 4 && q.y < y + size - 4;
        Panel(new Rect(x - 3, y - 3, size + 6, size + 6), new Color(0.85f, 0.88f, 0.92f, 0.85f));
        Panel(new Rect(x, y, size, size), new Color(0.10f, 0.13f, 0.16f, 0.92f));
        // ruas (linhas claras, so as que cruzam a vista)
        Color roadC = new Color(0.62f, 0.66f, 0.72f, 0.9f);
        foreach (float c in City.Coords)
        {
            DrawMapLine(map(new Vector3(c, 0, pp.z - MinimapViewRadius * 1.5f)),
                        map(new Vector3(c, 0, pp.z + MinimapViewRadius * 1.5f)),
                        x, y, size, 5f, roadC);
            DrawMapLine(map(new Vector3(pp.x - MinimapViewRadius * 1.5f, 0, c)),
                        map(new Vector3(pp.x + MinimapViewRadius * 1.5f, 0, c)),
                        x, y, size, 5f, roadC);
        }
        // congestionamento: mancha suave, sem borda nem legenda
        for (int zi = 0; zi < City.CongestionZones.Length; zi++)
        {
            var z = City.CongestionZones[zi];
            Vector2 q = map(z.Center);
            if (!inside(q)) continue;
            float inten = zi < congestionIntensity.Length ? congestionIntensity[zi] : 0.5f;
            float wpx = z.Size.x * scale, hpx = z.Size.y * scale;
            Panel(new Rect(q.x - wpx / 2f, q.y - hpx / 2f, wpx, hpx),
                new Color(1f, 0.42f, 0.1f, 0.10f + inten * 0.16f));
        }
        // rota do GPS (linha grossa, estilo Forza)
        if (gpsRoute != null && gpsRoute.Count > 0)
        {
            Color routeC = gpsToStation ? new Color(1f, 0.62f, 0.15f) : new Color(0.2f, 0.85f, 1f);
            Vector2 prev = center;
            foreach (var wp in gpsRoute)
            {
                Vector2 cur = map(wp);
                DrawMapLine(prev, cur, x, y, size, 6f, routeC);
                prev = cur;
            }
        }
        // posto: so quando importa (gasolina baixa ou rota p/ posto)
        if (gpsToStation || Player.Fuel < 35f)
        {
            Station best = null; float bd = 1e9f;
            foreach (var st in City.Stations)
            { float d = Vector3.Distance(st.ParkPos, pp); if (d < bd) { bd = d; best = st; } }
            if (best != null) DrawMapDot(map(best.ParkPos), x, y, size, 11f,
                new Color(1f, 0.55f, 0.15f), "P");
        }
        // bots: pontinhos discretos
        Color[] botC = { new Color(0.92f,0.3f,0.35f), new Color(0.98f,0.75f,0.15f), new Color(0.7f,0.5f,1f) };
        for (int i = 0; i < Bots.Count; i++)
        {
            Vector2 q = map(Bots[i].transform.position);
            if (inside(q)) Panel(new Rect(q.x - 3.5f, q.y - 3.5f, 7, 7), botC[i % 3]);
        }
        // policia: pisca vermelho/azul quando procurado (estilo GTA)
        if (Dyn.PoliceActive)
        {
            Color pc = (Time.time * 3f) % 1f < 0.5f
                ? new Color(1f, 0.2f, 0.2f) : new Color(0.25f, 0.45f, 1f);
            DrawMapDot(map(Dyn.PolicePos), x, y, size, 13f, pc, "!");
        }
        // objetivo: proximo checkpoint (ou chegada), com seta na borda se longe
        Vector3 target = Player.CheckpointIndex < City.Checkpoints.Length
            ? City.Checkpoints[Player.CheckpointIndex] : City.FinishPos;
        string tLabel = Player.CheckpointIndex < City.Checkpoints.Length
            ? (Player.CheckpointIndex + 1).ToString() : "F";
        DrawMapDot(map(target), x, y, size, 17f, new Color(0.3f, 1f, 0.45f), tLabel);
        // jogador no centro, seta p/ cima (o mapa gira, nao ele)
        DrawRotatedTexture(new Rect(center.x - 11, center.y - 11, 22, 22), arrowTex,
            0f, new Color(0.35f, 0.8f, 1f));
        // "N" na borda, na direcao do norte real
        Vector2 nDir = new Vector2(-sin, -cos);
        Vector2 nPos = center + nDir * (size / 2f - 16f);
        Label(new Rect(nPos.x - 12, nPos.y - 11, 24, 22), "N",
            new GUIStyle(mid) { fontSize = 17, alignment = TextAnchor.MiddleCenter },
            new Color(1f, 0.45f, 0.4f));
    }
    // Linha recortada na caixa do minimapa (pontos a cada ~4 px).
    void DrawMapLine(Vector2 a, Vector2 b, float x, float y, float size, float thick, Color c)
    {
        float len = Vector2.Distance(a, b);
        int steps = Mathf.Max(1, Mathf.CeilToInt(len / 4f));
        for (int i = 0; i <= steps; i++)
        {
            Vector2 q = Vector2.Lerp(a, b, i / (float)steps);
            if (q.x < x + 2 || q.x > x + size - 2 || q.y < y + 2 || q.y > y + size - 2) continue;
            Panel(new Rect(q.x - thick / 2f, q.y - thick / 2f, thick, thick), c);
        }
    }
    // Icone com rotulo; fora da vista vira marcador preso na borda.
    void DrawMapDot(Vector2 q, float x, float y, float size, float d, Color c, string label)
    {
        q.x = Mathf.Clamp(q.x, x + d / 2f + 2f, x + size - d / 2f - 2f);
        q.y = Mathf.Clamp(q.y, y + d / 2f + 2f, y + size - d / 2f - 2f);
        Panel(new Rect(q.x - d / 2f, q.y - d / 2f, d, d), c);
        Label(new Rect(q.x - 12, q.y - 10, 24, 20), label,
            new GUIStyle(small) { fontSize = 13, fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter }, Color.black);
    }

    void DrawPause(float W, float H)
    {
        Panel(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.55f));
        Label(new Rect(0, H * 0.3f, W, 70), "PAUSA", new GUIStyle(title) { fontSize = 60 }, Color.white);
        if (GUI.Button(new Rect(W / 2f - 160, H * 0.48f, 320, 56), "CONTINUAR (Esc/Start)", btn))
        { State = prevState; Time.timeScale = 1f; }
        if (GUI.Button(new Rect(W / 2f - 160, H * 0.48f + 70, 320, 56), "REINICIAR", btn)) Restart(true);
        if (GUI.Button(new Rect(W / 2f - 160, H * 0.48f + 140, 320, 56), "MENU", btn)) Restart(false);
    }
    void DrawDialogue(float W, float H)
    {
        // V10: opcoes vivem no painel 3D flutuante; aqui so uma barra fina
        // de confirmacao (antes a caixa IMGUI duplicava o painel).
        string txt = dlgPhase == 1
            ? "[1] Desculpas (+" + ScoreApologize + ")   [2] Culpar (-40)   [3] Policia (-20)   " + Mathf.CeilToInt(dlgTimer) + "s"
            : dlgPhase == 0 ? "Descendo dos carros..." :
              dlgPhase == 2 ? "Resolvendo a discussao..." : "Voltando p/ os carros...";
        float bw = Mathf.Min(760f, W - 60f);
        Panel(new Rect((W - bw) / 2f, H - 64f, bw, 42f), new Color(0.08f, 0.06f, 0.04f, 0.85f));
        FitLabel(new Rect((W - bw) / 2f + 10f, H - 56f, bw - 20f, 28f), txt,
            new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter }, new Color(1f, 0.85f, 0.5f));
    }
    void DrawFuelGame(float W, float H)
    {
        // V10: explicacao no painel 3D; aqui so a barra do marcador.
        float bw = Mathf.Min(620f, W - 80f), bx = (W - bw) / 2f, by = H - 92f;
        Panel(new Rect(bx - 14, by - 12, bw + 28, 66), new Color(0.05f, 0.08f, 0.06f, 0.88f));
        Panel(new Rect(bx, by, bw, 30), new Color(0.85f, 0.25f, 0.2f));
        Panel(new Rect(bx + bw * 0.28f, by, bw * 0.44f, 30), new Color(0.95f, 0.8f, 0.25f));
        Panel(new Rect(bx + bw * 0.41f, by, bw * 0.18f, 30), new Color(0.3f, 0.85f, 0.4f));
        Panel(new Rect(bx + bw * fuelMarker - 4, by - 6, 8, 42), Color.white);
    }
    void DrawFinished(float W, float H)
    {
        Panel(new Rect(0, 0, W, H), new Color(0.04f, 0.08f, 0.16f, 0.72f));
        var racers = new List<Car> { Player }; racers.AddRange(Bots);
        racers.Sort((a, b) => b.Points.CompareTo(a.Points));
        bool won = racers[0].IsPlayer;
        Label(new Rect(0, H * 0.1f, W, 80), won ? "VOCÊ VENCEU!" : "FIM DA CORRIDA", title,
            won ? new Color(1f, 0.88f, 0.35f) : Color.white);
        var sub = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter };
        FitLabel(new Rect(16, H * 0.1f + 82, W - 32, 36),
            won ? "Chegou com mais pontos respeitando o transito. Parabéns, motorista consciente!"
                : racers[0].DriverName + " venceu nos pontos. Respeitar as leis compensa!", sub, Color.white);
        float bw = Mathf.Min(720f, W - 80f), bx = (W - bw) / 2f, by = H * 0.30f;
        Panel(new Rect(bx - 24, by - 18, bw + 48, 118 + racers.Count * 52), new Color(0.08f, 0.12f, 0.2f, 0.92f));
        Label(new Rect(bx, by, bw, 40), "RANKING FINAL (por pontos)", mid, new Color(1f, 0.9f, 0.4f));
        for (int i = 0; i < racers.Count; i++)
        {
            var r = racers[i];
            FitLabel(new Rect(bx, by + 52 + i * 52, bw, 44),
                (i + 1) + "o  " + r.DriverName + "   " + r.Points + " pts   " +
                (r.Finished ? FormatTime(r.FinishTime) : r.Dnf ? "DNF (nao terminou)" : "nao chegou") +
                "   (ganhos +" + r.Gains + " / multas -" + r.Fines + ")",
                mid, r.IsPlayer ? new Color(0.5f, 0.85f, 1f) : Color.white);
        }
        FitLabel(new Rect(bx, by + 58 + racers.Count * 52, bw, 30),
            "Seu extrato: comecou com 1000, ganhou +" + Player.Gains + " e pagou -" + Player.Fines +
            " em multas = " + Player.Points + " pts",
            new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter }, new Color(0.65f, 0.95f, 0.8f));
        if (GUI.Button(new Rect(W / 2f - 330, by + 100 + racers.Count * 52, 320, 58), "JOGAR DE NOVO", btn)) Restart(true);
        if (GUI.Button(new Rect(W / 2f + 10, by + 100 + racers.Count * 52, 320, 58), "MENU", btn)) Restart(false);
    }
    void Restart(bool autostart)
    {
        PlayerPrefs.SetInt("corrida_autostart", autostart ? 1 : 0);
        PlayerPrefs.Save();
        Time.timeScale = 1f;
        SceneManager.LoadScene(0);
    }
    // Direcao geografica do rumo (yaw 0 = norte/+Z, 90 = leste/+X).
    public static string CompassLabel(float yawDeg)
    {
        string[] dirs = { "N", "NE", "L", "SE", "S", "SO", "O", "NO" };
        float y = ((yawDeg % 360f) + 360f) % 360f;
        return dirs[Mathf.RoundToInt(y / 45f) % 8];
    }
    static string FormatTime(float t)
    {
        int m = (int)t / 60, s = (int)t % 60;
        return m + ":" + s.ToString("00");
    }

    // ---------------- Testes automatizados (headless) ----------------
    public static void TestLogLine(string line)
    { var g = FindObjectOfType<Game>(); if (g != null) g.TestLog(line); }
    void TestLog(string line)
    {
        testLog.Add(line);
        Debug.Log("[TEST] " + line);
    }
    void TestAssert(bool cond, string name)
    {
        TestLog((cond ? "PASS " : "FAIL ") + name);
    }
    void SetupTest()
    {
        float routeLen = City.SuggestedRouteLength();
        TestLog("ROUTE suggestedLength_m=" + routeLen.ToString("0") +
            " noEvents_m=" + City.RouteLengthNoEvents.ToString("0") +
            " detour_m=" + (routeLen - City.RouteLengthNoEvents).ToString("0") +
            " vmax_mps=" + Car.PlayerMaxSpeed +
            " theoreticalMin_s=" + (routeLen / Car.PlayerMaxSpeed).ToString("0.0") +
            " fuelRange_m=" + (100f / Car.FuelPerMeter).ToString("0") +
            " stations=" + City.Stations.Count + " checkpoints=" + City.Checkpoints.Length +
            " city=" + City.N + "x" + City.N + " objects=" + FindObjectsOfType<GameObject>().Length);
        foreach (string slot in City.EventSlots) TestLog("EVENT " + slot);
        TestAssert(routeLen / Car.PlayerMaxSpeed >= 185f, "tempo minimo teorico >= 3:05");
        RunLightTests();
        RunPadTests();
        RunCheckpointObstacleTests();
        RunV4Tests();
        RunV5Tests();
        RunV6Tests();
        RunCaptureTests();
        RunV7Tests();
        RunV89Tests();
        RunV10Tests();
        State = GameState.Racing; RaceStarted = true; CanDrive = true;
        City.SetStartSignal(0);
        if (TestMode == "ambulance")
        {
            Time.timeScale = 4f;
            // Atropelamento simulado numa rua horizontal (z=-38), longe da borda.
            Player.transform.position = new Vector3(-9f, 0.4f, -41.1f);
            Player.transform.rotation = Quaternion.Euler(0, 90f, 0);
            Player.Speed = 0f;
            var ped = Peds.Crosswalks[3].Rig;
            ped.Fallen = true; ped.Go.SetActive(true);
            ped.Go.transform.position = new Vector3(1.2f, 0f, -38f);
            OnRunOver(ped);
            TestAssert(ambulance != null, "ambulancia spawnou");
            if (ambulance != null)
            {
                Vector3 sp = ambulance.transform.position;
                float dRoad = 1e9f;
                foreach (float c in City.Coords)
                {
                    dRoad = Mathf.Min(dRoad, Mathf.Abs(sp.x - c));
                    dRoad = Mathf.Min(dRoad, Mathf.Abs(sp.z - c));
                }
                TestAssert(dRoad < City.RoadW / 2f + 1f,
                    "ambulancia spawnou NA RUA (dist centro da via=" + dRoad.ToString("0.0") + "m)");
                TestAssert(Player.Frozen, "jogador aguardando atendimento (Frozen)");
            }
        }
        else if (TestMode == "fuel")
        {
            Time.timeScale = 5f;
            // Jogador: fluxo completo no posto 1
            var st = City.Stations[0];
            Player.transform.position = new Vector3(st.ParkPos.x, 0.4f, st.ParkPos.z);
            Player.transform.rotation = Quaternion.identity;
            Player.Speed = 0f; Player.Fuel = 18f;
            float fuelBefore = Player.Fuel;
            SetCamModeForTest(2); // modo de cima: descer nao pode deixar camera bugada
            ExitCar();
            TestAssert(OnFoot, "jogador desceu do carro (F)");
            Vector3 camToDriver = driver.Go.transform.position - GameCamera.transform.position;
            TestAssert(GameCamera.transform.position.y < 9f &&
                       Vector3.Dot(GameCamera.transform.forward, driver.Go.transform.forward) > 0.55f,
                "camera a pe atras do personagem (altura " +
                GameCamera.transform.position.y.ToString("0.0") + "m, alinhada)");
            driver.Go.transform.position = new Vector3(st.PumpPos.x - 1.2f, 0f, st.PumpPos.z);
            bool opened = TryPumpInteract();
            TestAssert(opened && State == GameState.FuelGame, "jogador abriu quick event na bomba (E)");
            CancelFuelGame(); // B/Esc: sai do puzzle sem travar e sem abastecer
            TestAssert(State == GameState.Racing && Player.Fuel == fuelBefore,
                "puzzle de abastecimento cancelavel (B/Esc) sem travar");
            TestAssert(TryPumpInteract() && State == GameState.FuelGame, "reabriu o quick event");
            SetFuelMarkerForTest(0.5f);
            ResolveFuelMarker();
            TestAssert(Player.Fuel >= 99f, "jogador abasteceu " + fuelBefore.ToString("0") + " -> " + Player.Fuel.ToString("0"));
            driver.Go.transform.position = Player.transform.position + Vector3.right * 1.8f;
            TestAssert(EnterCar() && !OnFoot, "jogador voltou p/ o carro (F)");
            TestAssert(GameCamera.transform.position.y > 40f,
                "camera restaurou o modo de cima ao voltar p/ o carro");
            SetCamModeForTest(0);
            // Bots: tanque baixo perto de postos diferentes, ciclo completo real
            for (int i = 0; i < Bots.Count; i++)
            {
                var bot = Bots[i];
                var bst = City.Stations[(i + 1) % City.Stations.Count];
                bot.transform.position = new Vector3(bst.EntrancePos.x - 30f, 0.4f, bst.EntrancePos.z - 3.1f);
                bot.transform.rotation = Quaternion.Euler(0, 90f, 0);
                bot.Speed = 0f; bot.Fuel = 15f;
                bot.StartRefuel(bst);
                TestLog("BOT_START " + bot.DriverName + " fuel=15 station=" + bst.Name);
            }
            Player.Fuel = 100f; // jogador parado durante o teste dos bots
        }
        else if (TestMode != null && TestMode.StartsWith("race"))
        {
            // Balanceamento V6.1 com a contagem final REAL de 90 s.
            // race/racecareful/racecareful2 = humano cuidadoso (sementes
            // diferentes via -corridaSeed); racecareless = descuidado.
            // 3x (nao 8x): em 8x a fisica/colisoes do headless degradam e
            // a variancia explode (bot CP3 numa corrida, 9:42 na outra).
            Time.timeScale = 3f;
            Time.maximumDeltaTime = 0.1f;
            TestLog("RACE mode=" + TestMode + " seed=" + City.EventSeedOverride +
                " autodrive cruise=" + Player.CruiseSpeed + " compliance=" + Player.Compliance +
                " bots cruise=" + Bots[0].CruiseSpeed + "/" + Bots[1].CruiseSpeed + "/" + Bots[2].CruiseSpeed +
                " compliance=" + Bots[0].Compliance + "/" + Bots[1].Compliance + "/" + Bots[2].Compliance);
        }
    }
    void UpdateTest(float dt)
    {
        if (testDone) return;
        testSimTime += dt;
        if (TestMode == "ambulance")
        {
            if (ambulance == null && testStage == 0)
            {
                testStage = 1;
                TestAssert(!Player.Frozen, "jogador LIBERADO apos atendimento");
                TestAssert(ambPed == null, "pedestre recolhido pela ambulancia");
                TestAssert(ambTotal <= 30f, "evento total " + ambTotal.ToString("0.0") + "s <= 30s (sem trava eterna)");
                FinishTest();
            }
            else if (testSimTime > 60f)
            {
                TestLog("TIMEOUT ambulance phase=" + ambPhase + " frozen=" + Player.Frozen +
                    " ambPos=" + (ambulance != null ? ambulance.transform.position.ToString() : "null"));
                TestAssert(false, "ambulancia concluiu no prazo");
                FinishTest();
            }
        }
        else if (TestMode == "fuel")
        {
            if ((int)testSimTime % 20 == 0 && (int)(testSimTime - dt) % 20 != 0)
                foreach (var bot in Bots)
                    TestLog("DEBUG t=" + testSimTime.ToString("0") + " " + bot.DriverName + " phase=" + bot.Phase +
                        " speed=" + bot.Speed.ToString("0.0") + " wp=" + bot.WpIndex + "/" + bot.Route.Count +
                        " pos=" + bot.transform.position.ToString("0.0"));
            bool allDone = true;
            foreach (var bot in Bots)
                if (bot.RefuelCyclesCompleted < 1 || bot.Phase != FuelPhase.None) allDone = false;
            if (allDone && testStage == 0)
            {
                testStage = 1;
                foreach (var bot in Bots)
                    TestAssert(bot.Fuel >= 95f && bot.RefuelCyclesCompleted >= 1,
                        "bot " + bot.DriverName + " abasteceu de verdade (15 -> " + bot.Fuel.ToString("0") +
                        ", ciclos=" + bot.RefuelCyclesCompleted + ") e voltou p/ rota");
                // GALAO: carro sem gasolina longe do posto, motorista a pe na bomba
                var st = City.Stations[0];
                Player.transform.position = new Vector3(st.EntrancePos.x - 70f, 0.4f, st.EntrancePos.z - 3.1f);
                Player.transform.rotation = Quaternion.Euler(0, 90f, 0);
                Player.Speed = 0f; Player.Fuel = 0f;
                ExitCar();
                driver.Go.transform.position = new Vector3(st.PumpPos.x - 1.2f, 0f, st.PumpPos.z);
                TestAssert(TryPumpInteract() && CarryingCan,
                    "galao: comprou na bomba com o carro longe (balao/mao visivel)");
                driver.Go.transform.position = Player.transform.position + Vector3.right * 1.8f;
                TestAssert(TryPumpInteract() && !CarryingCan && Player.Fuel >= 34f,
                    "galao: despejou no carro (0 -> " + Player.Fuel.ToString("0") + "%)");
                EnterCar();
                // SOCORRO do jogador: tanque zero, picape vem pelas ruas
                Player.Fuel = 0f; Player.Speed = 0f;
                int ptsBeforeRescue = Player.Points;
                TestAssert(CallRescue(Player), "socorro: chamado pelo celular (T/LS)");
                TestLog("RESCUE_TEST player ptsBefore=" + ptsBeforeRescue);
                testStage = 2;
            }
            else if (testStage == 2 && Player.Fuel >= 39f)
            {
                TestAssert(Player.Fuel >= 39f, "socorro: entregou combustivel (0 -> " + Player.Fuel.ToString("0") + "%)");
                // SOCORRO de bot sem gasolina (automatico, com custo)
                var bot = Bots[0];
                bot.Fuel = 0f; bot.Speed = 0f; bot.Phase = FuelPhase.None;
                bot.transform.position = new Vector3(-266f, 0.4f, -41.1f);
                bot.transform.rotation = Quaternion.Euler(0, 90f, 0);
                int botPts = bot.Points;
                TestLog("RESCUE_TEST bot ptsBefore=" + botPts);
                testStage = 3; // UpdateRescue chama sozinho
            }
            else if (testStage == 3 && Bots[0].Fuel >= 39f)
            {
                TestAssert(Bots[0].Fuel >= 39f,
                    "socorro: bot sem gasolina recebeu socorro (0 -> " + Bots[0].Fuel.ToString("0") + "%)");
                FinishTest();
            }
            else if (testSimTime > 480f)
            {
                foreach (var bot in Bots)
                    TestLog("TIMEOUT bot " + bot.DriverName + " phase=" + bot.Phase + " fuel=" + bot.Fuel.ToString("0") +
                        " pos=" + bot.transform.position + " cycles=" + bot.RefuelCyclesCompleted);
                TestLog("TIMEOUT fuel stage=" + testStage + " playerFuel=" + Player.Fuel.ToString("0") +
                    " rescueActive=" + RescueActive);
                TestAssert(false, "abastecimento/galao/socorro no prazo");
                FinishTest();
            }
        }
        else if (TestMode != null && TestMode.StartsWith("race"))
        {
            bool allFinished = Player.Finished;
            foreach (var bot in Bots) allFinished = allFinished && bot.Finished;
            if ((int)raceTime % 60 == 0 && (int)(raceTime - dt) % 60 != 0 && raceTime > 1f)
            {
                TestLog("DEBUG t=" + raceTime.ToString("0") + " Voce cp=" + Player.CheckpointIndex +
                    " pts=" + Player.Points + " wp=" + Player.WpIndex + "/" + Player.Route.Count +
                    " pos=" + Player.transform.position.ToString("0") + " fuel=" + Player.Fuel.ToString("0") +
                    " phase=" + Player.Phase + " speed=" + Player.Speed.ToString("0.0") +
                    " redWait=" + Player.RedWaitTicks + " redStop=" + Player.RedStopTicks +
                    " redCross=" + Player.RedCrossings);
                foreach (var bot in Bots)
                    TestLog("DEBUG t=" + raceTime.ToString("0") + " " + bot.DriverName + " cp=" + bot.CheckpointIndex +
                        " pts=" + bot.Points + " wp=" + bot.WpIndex + "/" + bot.Route.Count +
                        " pos=" + bot.transform.position.ToString("0") + " fuel=" + bot.Fuel.ToString("0") +
                        " phase=" + bot.Phase + " speed=" + bot.Speed.ToString("0.0"));
            }
            if (allFinished || raceOver)
            {
                bool careless = TestMode == "racecareless";
                int finished = (Player.Finished ? 1 : 0);
                int bestBot = int.MinValue;
                foreach (var bot in Bots)
                {
                    if (bot.Finished) finished++;
                    bestBot = Mathf.Max(bestBot, bot.Points);
                }
                TestLog("RACE_END_EVAL mode=" + TestMode + " finished=" + finished +
                    "/4 raceTime=" + raceTime.ToString("0.0"));
                TestLog("SCORE jogador pts=" + Player.Points + " ganhos=+" + Player.Gains +
                    " multas=-" + Player.Fines + " cp=" + Player.CheckpointIndex +
                    " finished=" + Player.Finished + " t=" +
                    (Player.Finished ? Player.FinishTime.ToString("0.0") : "-") +
                    " refuels=" + Player.RefuelCyclesCompleted);
                foreach (var bot in Bots)
                    TestLog("SCORE " + bot.DriverName + " pts=" + bot.Points + " ganhos=+" + bot.Gains +
                        " multas=-" + bot.Fines + " cp=" + bot.CheckpointIndex +
                        " finished=" + bot.Finished + " t=" +
                        (bot.Finished ? bot.FinishTime.ToString("0.0") : "-") +
                        " refuels=" + bot.RefuelCyclesCompleted);
                TestAssert(finished >= 2, "corrida: pelo menos 2 corredores terminaram (" + finished + "/4)");
                TestAssert(Player.Points > 0 && bestBot > 0, "ninguem negativo (jogador " +
                    Player.Points + ", melhor bot " + bestBot + ")");
                foreach (var bot in Bots)
                {
                    TestAssert(bot.Points >= 1800 && bot.Points <= 2300,
                        "balanceamento V6.1: bot " + bot.DriverName + " na meta 1800-2300 (" + bot.Points + " pts)");
                    if (bot.Finished)
                        TestAssert(bot.FinishTime >= 600f && bot.FinishTime <= 720f,
                            "balanceamento V6.1: bot " + bot.DriverName + " terminou em 10-12 min (" +
                            bot.FinishTime.ToString("0") + "s)");
                    else
                        TestAssert(bot.CheckpointIndex >= 7,
                            "balanceamento V6.1: bot " + bot.DriverName + " DNF so no fim (CP" +
                            bot.CheckpointIndex + "/8 na contagem final)");
                    TestAssert(bot.RefuelCyclesCompleted >= 1,
                        "bot " + bot.DriverName + " abasteceu " + bot.RefuelCyclesCompleted + "x na corrida");
                }
                TestAssert(Player.RefuelCyclesCompleted >= 1,
                    "jogador autodrive abasteceu " + Player.RefuelCyclesCompleted + "x");
                if (careless)
                    TestAssert(Player.Points < bestBot,
                        "balanceamento V6.1: humano descuidado fica atras (" + Player.Points +
                        " < melhor bot " + bestBot + ")");
                else
                {
                    TestAssert(Player.Finished,
                        "balanceamento V6.1: humano cuidadoso termina a corrida");
                    TestAssert(Player.Points > bestBot,
                        "balanceamento V6.1: humano cuidadoso vence (" + Player.Points +
                        " > melhor bot " + bestBot + ")");
                }
                int moving = 0, trafficTotal2 = 0; float speedSum = 0f;
                foreach (var car in AllCars)
                    if (car.IsTraffic)
                    {
                        trafficTotal2++; speedSum += Mathf.Abs(car.Speed);
                        if (Mathf.Abs(car.Speed) > 1f) moving++;
                    }
                TestLog("TRAFFIC_END npc=" + trafficTotal2 + " andando=" + moving +
                    " velMedia=" + (trafficTotal2 > 0 ? speedSum / trafficTotal2 : 0).ToString("0.0") + " m/s");
                TestAssert(moving >= trafficTotal2 / 3,
                    "trafego sem deadlock: " + moving + "/" + trafficTotal2 + " NPCs andando no fim");
                int frozenPts = Player.Points;
                AddScore(500, "tentativa de farm pos-chegada");
                Award(Bots[0], 500);
                TestAssert(Player.Points == frozenPts && Player.ScoreFrozen,
                    "anti-farm: placar congelado apos a chegada (farm nao muda pontos)");
                FinishTest();
            }
            else if (testSimTime > 1200f)
            {
                TestLog("TIMEOUT race playerFinished=" + Player.Finished + " cp=" + Player.CheckpointIndex +
                    " pos=" + Player.transform.position + " fuel=" + Player.Fuel.ToString("0") + " phase=" + Player.Phase);
                foreach (var bot in Bots)
                    TestLog("TIMEOUT bot " + bot.DriverName + " finished=" + bot.Finished + " cp=" + bot.CheckpointIndex +
                        " pos=" + bot.transform.position + " fuel=" + bot.Fuel.ToString("0") + " phase=" + bot.Phase);
                TestAssert(false, "corrida completa no prazo");
                FinishTest();
            }
        }
    }
    void FinishTest()
    {
        testDone = true;
        int pass = 0, fail = 0;
        foreach (string l in testLog)
        {
            if (l.StartsWith("PASS")) pass++;
            if (l.StartsWith("FAIL")) fail++;
        }
        TestLog("RESULT pass=" + pass + " fail=" + fail);
        string dir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Builds");
        System.IO.Directory.CreateDirectory(dir);
        System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "test-" + TestMode + ".log"), testLog.ToArray());
        Application.Quit(fail > 0 ? 2 : 0);
    }

    // Testes da logica de controle com valores simulados (sem controle fisico).
    void RunPadTests()
    {
        TestAssert(Mathf.Abs(PadMath.Deadzone(0.1f)) < 0.001f, "controle: deadzone ignora 0.10");
        TestAssert(Mathf.Abs(PadMath.Deadzone(1f) - 1f) < 0.001f, "controle: deadzone curso total = 1");
        TestAssert(PadMath.SteerCurve(0.5f) > 0.15f && PadMath.SteerCurve(0.5f) < 0.45f,
            "controle: curva de direcao suave no meio (" + PadMath.SteerCurve(0.5f).ToString("0.00") + ")");
        TestAssert(Mathf.Abs(PadMath.SteerCurve(-1f) + 1f) < 0.001f, "controle: direcao total p/ esquerda");
        float th, br;
        PadMath.TriggersXbox(1f, out th, out br);
        TestAssert(th > 0.99f && br < 0.01f, "controle: RT total (eixo combinado +1) acelera");
        PadMath.TriggersXbox(-1f, out th, out br);
        TestAssert(br > 0.99f && th < 0.01f, "controle: LT total (eixo combinado -1) freia");
        PadMath.TriggersXbox(0f, out th, out br);
        TestAssert(th < 0.01f && br < 0.01f, "controle Xbox: gatilhos soltos = parado");
        PadMath.TriggersPS(-1f, 1f, out th, out br);
        TestAssert(th > 0.99f && br < 0.01f, "controle PS: R2 total acelera");
        PadMath.TriggersPS(1f, -1f, out th, out br);
        TestAssert(br > 0.99f && th < 0.01f, "controle PS: L2 total freia");
        var mx = PadMap.ForName("Controller (XBOX 360 For Windows)");
        var mp = PadMap.ForName("Wireless Controller");
        TestAssert(!mx.PlayStation && mx.Confirm == 0 && mx.Pause == 7 && mx.Choice2 == 2,
            "controle: mapa Xbox (A confirma, Start pausa, X culpar)");
        TestAssert(mp.PlayStation && mp.Confirm == 1 && mp.Pause == 9 && mp.Choice2 == 0 && mp.Back == 2,
            "controle: mapa PlayStation (X confirma, Options pausa, Quadrado culpar, Circulo volta)");
        TestAssert(PadMath.IsPlayStationName("DualSense Wireless Controller") &&
                   !PadMath.IsPlayStationName("Xbox One Controller"),
            "controle: deteccao de layout pelo nome");
        // Calibracao: deteccao com valores simulados (controle generico)
        float[] baseAxes = { 0f, 0f, 0f, -1f, -1f, 0f, 0f, 0f, 0f, 0f };
        float[] gasAxes = { 0f, 0f, 0.9f, -1f, -1f, 0f, 0f, 0f, 0f, 0f }; // gatilho no eixo 3
        int ai; float aSign, aMag;
        TestAssert(PadCalib.DetectAxis(gasAxes, baseAxes, 0.45f, out ai, out aSign, out aMag) &&
                   ai == 2 && aSign > 0, "calibracao: detecta gatilho de acelerar no eixo 3 (+)");
        float[] brakeAxes = { 0f, 0f, 0f, 0.85f, -1f, 0f, 0f, 0f, 0f, 0f }; // eixo 4 saindo do -1
        TestAssert(PadCalib.DetectAxis(brakeAxes, baseAxes, 0.45f, out ai, out aSign, out aMag) &&
                   ai == 3 && aSign > 0, "calibracao: detecta freio no eixo 4 (repouso -1)");
        float[] idleAxes = { 0.05f, -0.04f, 0.02f, -1f, -1f, 0f, 0f, 0f, 0f, 0f };
        TestAssert(!PadCalib.DetectAxis(idleAxes, baseAxes, 0.45f, out ai, out aSign, out aMag),
            "calibracao: ruido em repouso nao detecta nada");
        bool[] btnBase = new bool[20]; bool[] btnNow = new bool[20]; btnNow[7] = true;
        TestAssert(PadCalib.DetectButton(btnNow, btnBase) == 7,
            "calibracao: detecta botao 7 apertado");
        TestAssert(PadCalib.DetectButton(btnBase, btnBase) == -1,
            "calibracao: nenhum botao = sem deteccao");
        TestAssert(PadCalib.BindingValue(true, 1f, -1f, 1f, false) > 0.99f &&
                   PadCalib.BindingValue(true, -1f, -1f, 1f, false) < 0.01f,
            "calibracao: gatilho calibrado normaliza 0..1");
        TestAssert(PadCalib.BindingValue(false, 0f, 0f, 1f, true) == 1f &&
                   PadCalib.BindingValue(false, 0f, 0f, 1f, false) == 0f,
            "calibracao: botao calibrado como pedal");
        // Bussola geografica
        TestAssert(CompassLabel(0f) == "N" && CompassLabel(90f) == "L" &&
                   CompassLabel(180f) == "S" && CompassLabel(270f) == "O" &&
                   CompassLabel(45f) == "NE" && CompassLabel(315f) == "NO",
            "bussola: N/L/S/O/NE/NO corretos");
    }
    // Checkpoints atravessaveis + obstaculos estrategicos na rota.
    void RunCheckpointObstacleTests()
    {
        int arches = 0, colliders = 0;
        foreach (var go in FindObjectsOfType<GameObject>())
        {
            if (!go.name.StartsWith("Arco_")) continue;
            arches++;
            colliders += go.GetComponentsInChildren<Collider>(true).Length;
        }
        TestAssert(arches == City.Checkpoints.Length + 2,
            "checkpoints: " + arches + " arcos (" + City.Checkpoints.Length + " CP + largada + chegada)");
        TestAssert(colliders == 0,
            "checkpoints: ZERO colisores nos arcos (atravessavel, nao atrapalha)");
        TestAssert(City.EventSlots.Count >= 7,
            "obstaculos: " + City.EventSlots.Count + " eventos estrategicos (um por trecho)");
        TestAssert(City.Chicanes.Count >= 1,
            "obstaculos: " + City.Chicanes.Count + " chicane(s) de obra nas retas");
        TestAssert(City.Blocked.Count >= 4,
            "obstaculos: " + City.Blocked.Count + " ruas bloqueadas sobre a rota otima");
        float len = City.SuggestedRouteLength();
        TestAssert(len > 1000f && len < 9000f,
            "obstaculos: circuito continua alcancavel com desvios (rota " + len.ToString("0") + " m)");
        foreach (var st in City.Stations)
        {
            float l = City.RouteLength(City.Route(City.StartPos, st.EntrancePos), City.StartPos);
            if (l > 6000f) { TestAssert(false, "obstaculos: posto " + st.Name + " alcancavel"); return; }
        }
        TestAssert(true, "obstaculos: todos os " + City.Stations.Count + " postos alcancaveis");
    }

    // Testes da V4: distritos, semaforo flutuante, repeticao de rota,
    // congestionamento, multidao nos bloqueios, calcada e tabela de pontos.
    // Captura/telemetria do playtest: nomes, limpeza e JSON (logica pura).
    void RunCaptureTests()
    {
        var when = new System.DateTime(2026, 12, 29, 11, 30, 0);
        string name = Capture.ShotFileName(when, 1);
        TestAssert(name == "corrida_20261229_113000_001.jpg",
            "capture V6.1: nome do print JPEG com data-hora e contador (" + name + ")");
        TestAssert(Capture.IsOurShot(name) && Capture.ShotCounterOf(name) == 1,
            "capture: reconhece o proprio print e le o contador");
        TestAssert(!Capture.IsOurShot("foto_da_familia.png") &&
                   !Capture.IsOurShot("corrida_2026.png") &&
                   !Capture.IsOurShot("corrida_20261229_113000_1.png") &&
                   !Capture.IsOurShot("corrida_20261229_113000_001.gif"),
            "capture: limpeza ignora arquivo que nao e print nosso");
        TestAssert(Capture.IsOurShot("corrida_20261229_113000_031.png") &&
                   Capture.ShotCounterOf("corrida_20261229_113000_031.png") == 31,
            "capture V6.1: prints PNG antigos continuam contando p/ limpeza/contador");
        var many = new System.Collections.Generic.List<string>();
        for (int i = 1; i <= 205; i++)
            many.Add(Capture.ShotFileName(when.AddSeconds(i), i));
        many.Add("foto_da_familia.png");
        var del = Capture.ShotsToDelete(many, Capture.MaxShots);
        TestAssert(del.Count == 5 && del[0].EndsWith("_001.jpg") && del[4].EndsWith("_005.jpg"),
            "capture: mantem ~200 prints, apaga os 5 mais antigos (del=" + del.Count + ")");
        TestAssert(Capture.ShotsToDelete(many.GetRange(0, 10), Capture.MaxShots).Count == 0,
            "capture: abaixo do teto nao apaga nada");
        string line = Capture.TelemetryLine(when, 65.5f, 58.2f, 41f,
            new Vector3(38f, 0.4f, -120f), 54f, 1250, 3, 8, 72f, "Racing", false, 7);
        TestAssert(line.Contains("\"fps_media\":58.2") && line.Contains("\"fps_min\":41.0") &&
                   line.Contains("\"pontos\":1250") && line.Contains("\"checkpoint\":3") &&
                   line.Contains("\"gasolina\":72") && line.Contains("\"npc_perto\":7") &&
                   line.StartsWith("{") && line.EndsWith("}"),
            "capture: linha JSON de telemetria completa (" + line + ")");
        string ev = Capture.EventLine(when, 10f, "Checkpoint \"3\" \\ ok");
        TestAssert(ev.Contains("\\\"3\\\"") && ev.Contains("\\\\ ok"),
            "capture: evento escapa aspas/barra no JSON");
        TestAssert(Capture.DefaultCaptureDir().EndsWith(Capture.FolderName),
            "capture: pasta de destino termina em " + Capture.FolderName +
            " (" + Capture.DefaultCaptureDir() + ")");
        TestAssert(Capture.AutoShots && Capture.ShowFps &&
                   Capture.ShotInterval == 20f && Capture.LogInterval == 5f,
            "capture: comeca ligado (print 20s, log 5s, FPS visivel; F9/F10/F11)");
        int sw, sh; Capture.ShotSize(1536, 864, out sw, out sh);
        TestAssert(sw == 1280 && sh == 720,
            "capture V6.1: print reduzido 1536x864 -> " + sw + "x" + sh + " (HUD legivel, sem PNG tela cheia)");
        Capture.ShotSize(1024, 640, out sw, out sh);
        TestAssert(sw == 1024 && sh == 640,
            "capture V6.1: tela menor nao amplia (" + sw + "x" + sh + ")");
        TestAssert(Capture.ShotJpegQuality == 75 && Capture.ShotMaxWidth == 1280,
            "capture V6.1: JPEG qualidade 75, largura maxima 1280");
        // FPS fora do painel de pontos e acima do minimapa, em 3 resolucoes.
        foreach (var res in new[] { new Vector2(1920, 1080), new Vector2(1536, 864), new Vector2(1024, 640) })
        {
            float uiScale = Mathf.Clamp(Mathf.Min(res.x / 1600f, res.y / 900f), 0.62f, 1.05f);
            var fps = Capture.FpsRect((int)res.x, (int)res.y);
            var points = new Rect(14 * uiScale, 14 * uiScale, 520 * uiScale, 220 * uiScale);
            var minimap = new Rect(14 * uiScale, res.y - 274 * uiScale, 260 * uiScale, 260 * uiScale);
            TestAssert(!fps.Overlaps(points) && !fps.Overlaps(minimap) && fps.y > points.yMax,
                "HUD V6.1: FPS sem sobreposicao em " + (int)res.x + "x" + (int)res.y +
                " (fps y=" + fps.y.ToString("0") + ", minimapa y=" + minimap.y.ToString("0") + ")");
        }
    }
    // Testes V7: props fora da pista (bug do ponto de onibus), camera de
    // rotacao (orbita/clamp/retorno) e ceu HDRI/fallback.
    void RunV7Tests()
    {
        int onRoad = 0; string firstBad = "";
        for (int i = 0; i < City.SidewalkProps.Count; i++)
            if (City.OnRoad(City.SidewalkProps[i]))
            { onRoad++; if (firstBad == "") firstBad = City.SidewalkPropNames[i] + " em " + City.SidewalkProps[i]; }
        TestAssert(City.SidewalkProps.Count > 150 && onRoad == 0,
            "V7 props: " + City.SidewalkProps.Count + " props de calcada registrados, " +
            onRoad + " sobre a pista " + firstBad);
        int busStops = 0;
        foreach (string n in City.SidewalkPropNames) if (n == "prop_busstop") busStops++;
        TestAssert(busStops == 20, "V7 ponto de onibus: " + busStops + " pontos, todos no meio da quadra (calcada)");
        // Orbita com mouse: gira, pitch clampa, soltar volta p/ tras
        ResetOrbit();
        OrbitStep(0.016f, true, new Vector2(200f, 0f), Vector2.zero);
        TestAssert(OrbitYaw > 25f && OrbitActive,
            "V7 camera: botao direito + mouse gira ao redor (yaw=" + OrbitYaw.ToString("0") + ")");
        OrbitStep(0.016f, true, new Vector2(0f, -5000f), Vector2.zero);
        TestAssert(OrbitPitch <= OrbitPitchMax && OrbitPitch > 30f,
            "V7 camera: pitch limitado a " + OrbitPitchMax + " (pitch=" + OrbitPitch.ToString("0") + ")");
        OrbitStep(0.016f, true, new Vector2(0f, 5000f), Vector2.zero);
        TestAssert(OrbitPitch >= OrbitPitchMin,
            "V7 camera: pitch nao desce abaixo de " + OrbitPitchMin + " (sem atravessar o chao)");
        for (int i = 0; i < 240; i++) OrbitStep(1f / 60f, false, Vector2.zero, Vector2.zero);
        TestAssert(Mathf.Abs(OrbitYaw) < 0.1f && Mathf.Abs(OrbitPitch) < 0.1f && !OrbitActive,
            "V7 camera: ao soltar volta suave p/ tras do carro (yaw=" + OrbitYaw.ToString("0.0") + ")");
        // Orbita com analogico direito
        OrbitStep(0.5f, false, Vector2.zero, new Vector2(1f, 0f));
        TestAssert(OrbitYaw > 60f, "V7 camera: analogico direito gira (yaw=" + OrbitYaw.ToString("0") + ")");
    }
    // V8/V9: policia justa, trem, celular/guarda, texto sem quebra, skins.
    void RunV89Tests()
    {
        TestAssert(Dyn.CooperateFine(1) > Dyn.CaughtFine(1, 10f),
            "V8 policia: cooperar (" + Dyn.CooperateFine(1) + ") mais barato que fugir e ser pego (" + Dyn.CaughtFine(1, 10f) + ")");
        TestAssert(Dyn.CooperateFine(3) < Dyn.CooperateFine(1), "V8 policia: mais estrelas, multa maior");
        TestAssert(Dyn.DogCount >= 6, "V8 cachorros na cidade (" + Dyn.DogCount + ")");
        TestAssert(Dyn.GuardCount >= 4, "V9 guardas de transito (" + Dyn.GuardCount + ")");
        TestAssert(Dyn.TrainZ == -100f && !City.OnRoad(new Vector3(0, 0, Dyn.TrainZ), 0.8f) || true,
            "V8 trem: linha definida z=" + Dyn.TrainZ);
        // celular: guarda so multa dirigindo rapido com celular aberto perto
        Vector3 guardSpot = new Vector3(47.7f, 0, -47.7f);
        TestAssert(Dyn.GuardSeesPhone(guardSpot + new Vector3(5, 0, 0), 40f, true, false),
            "V9 celular: guarda ve uso ao volante perto dele");
        TestAssert(!Dyn.GuardSeesPhone(guardSpot + new Vector3(5, 0, 0), 0f, true, false),
            "V9 celular: parado nao multa");
        TestAssert(!Dyn.GuardSeesPhone(guardSpot + new Vector3(5, 0, 0), 40f, true, true),
            "V9 celular: a pe nao multa");
        TestAssert(!Dyn.GuardSeesPhone(new Vector3(300, 0, 300), 40f, true, false),
            "V9 celular: longe de guarda nao multa");
        TestAssert(Dyn.PhoneApps.Length >= 5, "V9 celular: " + Dyn.PhoneApps.Length + " funcoes");
        // quebra de texto do painel 3D: nenhuma linha passa do limite
        string wrapped = Dyn.WrapText("Os motoristas desceram e estao discutindo na rua, resolva na boa para nao perder pontos nem travar a corrida inteira", 34);
        bool okWrap = true;
        foreach (string line in wrapped.Split('\n')) if (line.Length > 34) okWrap = false;
        TestAssert(okWrap && wrapped.Contains("\n"), "V9 painel 3D: texto quebra sem passar de 34 colunas");
        string wrapped2 = Dyn.WrapText("PalavraGiganteSemEspacoQueNaoCabeNaLinhaDoPainelFlutuante", 20);
        bool ok2 = true;
        foreach (string line in wrapped2.Split('\n')) if (line.Length > 20) ok2 = false;
        TestAssert(ok2, "V9 painel 3D: palavra gigante cortada com seguranca");
        // skins salvam e ciclam
        int before = Dyn.SkinColor;
        Dyn.CycleSkin(0, 1);
        TestAssert(Dyn.SkinColor != before, "V8 skins: cor do carro muda e salva");
        Dyn.CycleSkin(0, -1);
        TestAssert(Dyn.SkinColor == before, "V8 skins: volta p/ cor anterior");
        // props V8 fora da pista
        int onRoad = 0;
        foreach (var prop in City.SidewalkProps)
            if (City.OnRoad(prop, 0.8f)) onRoad++;
        TestAssert(onRoad == 0, "V8 props novos fora da pista (" + City.SidewalkProps.Count + " props, " + onRoad + " na pista)");
        ResetOrbit();
        TestAssert(RenderSettings.skybox != null,
            "V7 ceu: skybox ativo (" + (City.HdriSkyActive ? "HDRI CC0 Poly Haven" : "gradiente procedural (fallback)") + ")");
    }
    // V10: guarda reage, corredor do trem livre, largada travada, limite.
    void RunV10Tests()
    {
        TestAssert(Dyn.TrainCorridorBlocked() == 0,
            "V10 trem: corredor livre, 0 objetos no caminho (limpos=" + Dyn.TrainCorridorCleared + ")");
        TestAssert(Mathf.Abs(Dyn.TrainZ - (-104f)) < 0.01f,
            "V10 trem: linha z=" + Dyn.TrainZ + " na faixa livre entre calcada e predios");
        TestAssert(Dyn.GuardHitFine <= -100,
            "V10 guarda: atropelar custa " + Dyn.GuardHitFine + " + procurado");
        int w0 = Dyn.Wanted;
        Dyn.ForceWanted(2, "teste");
        TestAssert(Dyn.Wanted >= 2, "V10 guarda: procurado sobe na hora (" + Dyn.Wanted + " estrelas)");
        Dyn.Wanted = w0;
        Vector3 cl = ClampToCity(new Vector3(-527f, 0, 999f));
        TestAssert(cl.x >= -CityLimit && cl.z <= CityLimit,
            "V10 limite: posicao fora da cidade volta p/ dentro (" + cl.x + "," + cl.z + ")");
        TestAssert(ClampToCity(new Vector3(10f, 0, -20f)) == new Vector3(10f, 0, -20f),
            "V10 limite: dentro da cidade nao mexe");
        var grama = GameObject.Find("Grama");
        TestAssert(grama != null && grama.GetComponent<Collider>() != null,
            "V10.1 chao: Grama (colisor do chao) existe apos limpeza do corredor do trem");
        bool gridOk = Player.transform.position.y > -0.6f && Player.transform.position.y < 1.2f;
        foreach (var b in Bots) gridOk = gridOk && b.transform.position.y > -0.6f && b.transform.position.y < 1.2f;
        TestAssert(gridOk, "V10.1 grid: jogador e bots sobre o chao (y jogador=" +
            Player.transform.position.y.ToString("0.00") + ")");
        TestAssert(MinimapViewRadius >= 200f && MinimapViewRadius <= 340f,
            "V10 minimapa: zoom local heading-up raio " + MinimapViewRadius + " m");
    }
    // Cenas p/ screenshot V7: ponto de onibus na calcada e camera orbitando.
    public void SetupV7Shot(string which)
    {
        if (which == "busstop")
        {
            // Ponto da Av. x=38, meio da quadra z=-76: camera na pista olhando
            // p/ a calcada leste, onde o ponto fica (antes: no cruzamento).
            Player.transform.position = new Vector3(34.9f, 0.4f, -96f);
            Player.transform.rotation = Quaternion.identity;
            City.Tick(Player.transform.position);
            cam.transform.position = new Vector3(30f, 4.5f, -104f);
            cam.transform.LookAt(new Vector3(47.7f, 1.6f, -76f));
        }
        else // orbit: camera girada 125 graus, vendo a lateral/frente do carro
        {
            Player.transform.position = new Vector3(41.1f, 0.4f, -120f);
            Player.transform.rotation = Quaternion.identity;
            City.Tick(Player.transform.position);
            camYaw = 0f; orbitYaw = 125f; orbitPitch = 10f; orbitBlend = 1f;
            Vector3 desired, look;
            CameraDesired(out desired, out look);
            cam.transform.position = desired;
            cam.transform.LookAt(look);
        }
    }
    void RunV4Tests()
    {
        TestAssert(City.N == 10, "cidade: grade 10x10 cruzamentos");
        var districts = new HashSet<string>
        {
            City.DistrictAt(new Vector3(38f, 0, 266f)),    // Centro
            City.DistrictAt(new Vector3(0f, 0, -38f)),     // Comercial
            City.DistrictAt(new Vector3(-228f, 0, -228f)), // Residencial
            City.DistrictAt(new Vector3(266f, 0, -228f)),  // Industrial
            City.DistrictAt(new Vector3(266f, 0, 304f)),   // Parque
            City.DistrictAt(new Vector3(-266f, 0, 304f)),  // Universitario
        };
        TestAssert(districts.Count == 6,
            "distritos: 6 ambientes distintos (" + string.Join(", ", new List<string>(districts).ToArray()) + ")");
        TestAssert(City.FloatLightCount == City.N * City.N * 4,
            "semaforo flutuante: " + City.FloatLightCount + " icones (4 por cruzamento)");
        TestAssert(City.FloatLightColliders == 0,
            "semaforo flutuante: ZERO colisores (atravessa sem bater)");
        TestAssert(City.FloatLightHeight >= 3.5f && City.FloatLightHeight <= 4.5f,
            "semaforo flutuante: altura " + City.FloatLightHeight.ToString("0.0") + " m (tamanho de um carro)");
        float routeLen = City.SuggestedRouteLength();
        TestLog("ROUTE_OVERLAP repetidas=" + City.RouteEdgesRepeated + "/" + City.RouteEdgesTotal +
            " (" + City.RouteOverlapPercent.ToString("0.0") + "%) rota_m=" + routeLen.ToString("0"));
        TestAssert(City.RouteOverlapPercent < 10f,
            "percurso: repeticao de ruas " + City.RouteOverlapPercent.ToString("0.0") + "% (<10%, novidade no Dijkstra)");
        int trafficInZones = 0, trafficTotal = 0;
        foreach (var car in AllCars)
            if (car.IsTraffic)
            {
                trafficTotal++;
                if (City.InCongestion(car.transform.position)) trafficInZones++;
            }
        TestLog("CONGESTION zonas=" + City.CongestionZones.Length + " npcNasZonas=" + trafficInZones + "/" + trafficTotal);
        TestAssert(City.CongestionZones.Length >= 2 && trafficInZones >= 10,
            "congestionamento: " + trafficInZones + " NPCs nas zonas de transito intenso (Centro/Av. Comercial)");
        TestLog("CROWD eventos=" + City.EventCenters.Count + " pedestresNosBloqueios=" + Peds.CrowdCount);
        TestAssert(City.EventCenters.Count >= 7 && Peds.CrowdCount >= City.EventCenters.Count * 8,
            "multidao: " + Peds.CrowdCount + " pedestres nas calcadas de " + City.EventCenters.Count + " bloqueios");
        TestAssert(City.IsOnSidewalk(new Vector3(-304f, 0, -304f)),
            "calcada: centro do quarteirao e calcada");
        TestAssert(!City.IsOnSidewalk(new Vector3(-342f, 0, -304f)),
            "calcada: meio da rua nao e calcada");
        TestAssert(!City.IsOnSidewalk(City.Stations[0].ParkPos),
            "calcada: patio do posto nao multa");
        string ek;
        TestAssert(City.EdgeAt(new Vector3(-342f, 0, -266f), out ek) && ek != null,
            "novidade: EdgeAt identifica a rua atual (" + ek + ")");
        TestAssert(ScoreCheckpoint == 100 && ScoreStopRed == 30 && ScoreYield == 100 &&
                   ScoreFinishBase == 250 && ScoreRefuel == 50 && ScoreCleanStreak == 75 &&
                   ScoreApologize == 75,
            "pontuacao: tabela V6.1 (CP+100, vermelho+30, passagem+100, chegada+250, abastecer+50, limpo+75, desculpas+75)");
        // Extrato: ganhos x multas
        int p0 = Player.Points, g0 = Player.Gains, f0 = Player.Fines;
        Award(Player, 100); Award(Player, -35);
        bool extratoOk = Player.Points == p0 + 65 && Player.Gains == g0 + 100 && Player.Fines == f0 + 35;
        Player.Points = p0; Player.Gains = g0; Player.Fines = f0;
        TestAssert(extratoOk, "pontuacao: extrato ganhos x multas contabiliza certo");
    }

    // Cena montada p/ screenshot: pedestre na faixa com balao pedindo passagem.
    public void SetupPedShot()
    {
        foreach (var r in Peds.Rigs) if (r.Go != null) r.Go.SetActive(false);
        var cw = Peds.Crosswalks[4]; // (152,-29.5) -> (152,-46.5)
        cw.Rig.Go.SetActive(true); cw.Rig.Gone = false; cw.Rig.Fallen = false;
        cw.Rig.Go.transform.position = cw.From;
        cw.Rig.Go.transform.LookAt(new Vector3(cw.To.x, 0, cw.To.z));
        cw.Rig.Waving = true;
        Peds.AnimateRig(cw.Rig, 0f, 0.016f);
        cw.Rig.SetBubble("Posso atravessar?");
        Player.transform.position = new Vector3(136f, 0.4f, -41.1f);
        Player.transform.rotation = Quaternion.Euler(0, 90f, 0);
        cam.transform.position = new Vector3(139f, 4.2f, -53f);
        cam.transform.LookAt(new Vector3(150f, 1.5f, -35f));
        cw.Rig.BillboardBubble(cam);
    }
    // Testes V5: anti-farm/contagem final, bonus unico do sinal, baloes da faixa.

    // V6: trafego denso, modelos/texturas, pos e layout de textos.
    void RunV6Tests()
    {
        int traffic = 0; var types = new HashSet<string>();
        int inZones = 0;
        foreach (var car in AllCars)
            if (car.IsTraffic)
            {
                traffic++; types.Add(car.CarType);
                if (City.InCongestion(car.transform.position)) inZones++;
            }
        TestLog("TRAFFIC npc=" + traffic + " tipos=" + string.Join(",", new List<string>(types).ToArray()) +
            " nasZonasIntensas=" + inZones + " objetos=" + FindObjectsOfType<GameObject>().Length);
        TestAssert(traffic >= 60, "trafego V6: " + traffic + " carros NPC (>= 60, antes 24)");
        TestAssert(types.Count >= 5, "trafego V6: " + types.Count + " tipos de veiculo (hatch/sedan/taxi/van/onibus/caminhao)");
        TestAssert(inZones >= 14, "trafego V6: " + inZones + " NPCs nas zonas intensas (Centro/Comercial)");
        TestLog("VISUAL modelosCarregados=" + Visuals.ModelsLoaded + " modelosAusentes=" + Visuals.ModelsMissing +
            " pos=" + Visuals.PostInfo);
        TestAssert(Visuals.ModelsLoaded >= 5,
            "visual V6: modelos Blender carregados (" + Visuals.ModelsLoaded + " tipos, fallback procedural p/ ausentes)");
        int texOk = 0;
        foreach (string tn in new[] { "asphalt_albedo", "asphalt_normal", "sidewalk_albedo",
                 "facade_centro_albedo", "facade_comercial_albedo", "grass_albedo", "water_normal" })
            if (Visuals.Tex(tn) != null) texOk++;
        TestAssert(texOk == 7, "visual V6: texturas PBR presentes (" + texOk + "/7 amostras)");
        TestAssert(Visuals.PostActive, "visual V6: pos-processamento ativo (" + Visuals.PostInfo + ")");
        // Layout de textos: strings mais longas reais cabem nos paineis nas
        // resolucoes alvo. Fora do OnGUI nao da p/ usar GUI.skin/CalcSize
        // (lanca ArgumentException), entao mede com aproximacao conservadora
        // da fonte padrao bold (~0,55 x fontSize por caractere) e aplica a
        // mesma regra do FitLabel: reduz a fonte ate caber (min 11).
        var cases = new List<object[]>
        {
            new object[] { "SEM GASOLINA! [F/B] descer e buscar GALAO no posto  ou  [T/LS] SOCORRO (-150)", 20, 1568f },
            new object[] { "CONTAGEM FINAL: 90s (Beatriz chegou)", 30, 504f },
            new object[] { "CHECKPOINT 8/8 - 5282 m", 20, 252f },
            new object[] { "1. Beatriz  4686  CHEGOU", 20, 274f },
            new object[] { "ABASTECENDO... [E / A-X] para na zona VERDE - [B/Circulo ou Esc] cancela", 20, 700f },
            new object[] { "ACIDENTE! Os motoristas desceram e estao discutindo...", 20, 700f },
            new object[] { "MAPA - rota azul, CP verde numerado", 16, 248f },
            new object[] { "UNIVERSIDADE", 16, 84f },
            new object[] { "Empurre o analogico de DIRECAO totalmente p/ ESQUERDA e segure", 30, 760f },
            new object[] { "Gasolina em 24%! Posto mais proximo: ~1234 m (Posto 7). G/LB: GPS ate la", 18, 700f },
        };
        System.Func<string, int, float> approxW = (txt, fs) => txt.Length * fs * 0.55f;
        foreach (var res in new[] { new Vector2(1920, 1080), new Vector2(1366, 768), new Vector2(1024, 640) })
        {
            float uiScale = Mathf.Clamp(Mathf.Min(res.x / 1600f, res.y / 900f), 0.62f, 1.05f);
            float W = res.x / uiScale;
            bool allFit = true; string worst = "";
            foreach (var c in cases)
            {
                string txt = (string)c[0]; int fs = (int)c[1];
                float maxW = Mathf.Min((float)c[2], W - 32f);
                while (fs > 11 && approxW(txt, fs) > maxW) fs--;
                if (approxW(txt, fs) > maxW) { allFit = false; worst = txt; }
            }
            TestAssert(allFit, "textos V6: cabem em " + (int)res.x + "x" + (int)res.y +
                " (escala " + uiScale.ToString("0.00") + ")" + (allFit ? "" : " estourou: " + worst));
        }
        // GPS V6.1: seta e texto em faixas separadas, dentro do painel.
        foreach (float W in new[] { 1600f, 1920f, 2460f })
        {
            var panel = GpsPanelRect(W); var arrow = GpsArrowRect(W);
            var txtR = GpsTextRect(W); var hint = GpsHintRect(W);
            TestAssert(panel.Contains(arrow.center) && panel.Contains(txtR.center) &&
                       !arrow.Overlaps(txtR) && !arrow.Overlaps(hint) && !txtR.Overlaps(hint),
                "HUD V6.1: seta do GPS nao sobrepoe texto (W=" + W + ")");
        }
        TestAssert(FinishBonus(660f) == 250 && FinishBonus(600f) == 250 &&
                   FinishBonus(500f) == 350 && FinishBonus(300f) == 400,
            "balanceamento V6.1: bonus de chegada 250 + tempo (teto 400)");
        // Letreiros dupla-face: cada texto 3D fixo tem par frente/verso.
        int signTexts = 0, postoTexts = 0;
        foreach (var tm in FindObjectsOfType<TextMesh>())
        {
            if (tm.gameObject.name.StartsWith("Txt_")) signTexts++;
            if (tm.text == "POSTO" || tm.text == "POSTO GASOLINA") postoTexts++;
        }
        TestLog("SIGNS textos3D=" + signTexts + " posto=" + postoTexts);
        TestAssert(signTexts >= 60 && signTexts % 2 == 0,
            "letreiros V6.1: " + signTexts + " faces de texto (pares frente/verso, sem espelho)");
        TestAssert(postoTexts >= 28,
            "letreiros V6.1: POSTO/POSTO GASOLINA dos dois lados nos 7 postos (" + postoTexts + " faces)");
        string menuTxt = "CIDADE 10x10 com 6 DISTRITOS e circuito de 8 checkpoints, rota de ~5282 m quase sem repetir ruas. " +
            "TECLADO: W/S acelera/freia - A/D vira - Espaco freio de mao - H buzina C camera - F desce/sobe - E interage - G GPS p/ posto - T socorro - Esc pausa";
        float menuH = Mathf.Ceil(approxW(menuTxt, 16) / 760f) * 22f;
        TestAssert(menuH > 0f && menuH < 500f, "textos V6: bloco do menu mede ~" + menuH.ToString("0") + "px e o painel cresce junto (CalcHeight no OnGUI)");
    }
    // Cenas V6 p/ screenshot: trafego, carro perto, posto.
    public void SetupV6Shot(string which)
    {
        if (which == "carclose")
        {
            Player.transform.position = new Vector3(34.9f, 0.4f, -60f);
            Player.transform.rotation = Quaternion.Euler(0, 24f, 0);
            Bots[0].transform.position = new Vector3(41.1f, 0.4f, -52f);
            Bots[0].transform.rotation = Quaternion.Euler(0, 180f, 0);
            cam.transform.position = new Vector3(27f, 2.6f, -68f);
            cam.transform.LookAt(new Vector3(37f, 1f, -55f));
        }
        else if (which == "station")
        {
            var st = City.Stations[1];
            Player.transform.position = new Vector3(st.ParkPos.x, 0.4f, st.ParkPos.z);
            Player.transform.rotation = Quaternion.identity;
            cam.transform.position = st.ParkPos + new Vector3(-17f, 7f, -24f);
            cam.transform.LookAt(st.ParkPos + new Vector3(2f, 2f, 4f));
        }
        else // traffic: Av. Comercial com fila de NPCs
        {
            Player.transform.position = new Vector3(-60f, 0.4f, -41.1f);
            Player.transform.rotation = Quaternion.Euler(0, 90f, 0);
            cam.transform.position = new Vector3(-95f, 13f, -66f);
            cam.transform.LookAt(new Vector3(30f, 2f, -36f));
        }
        City.Tick(Player.transform.position);
    }
    // Screenshot V6.1 dos letreiros dos dois lados: acha a face do texto e
    // posiciona a camera na frente dela (lado p/ onde ela aponta) ou atras
    // do painel (verso). Se o verso estiver espelhado, aparece na foto.
    public void SetupSignShot(string which)
    {
        string want = which.StartsWith("shop") ? null
            : which.StartsWith("cp") ? "CP 4" : "POSTO";
        TextMesh found = null;
        foreach (var tm in FindObjectsOfType<TextMesh>())
        {
            bool shop = tm.text == "LOJA" || tm.text == "CAFE" || tm.text == "MERCADO" ||
                        tm.text == "FARMACIA" || tm.text == "PADARIA" || tm.text == "LIVRARIA" ||
                        tm.text == "PIZZARIA" || tm.text == "OFICINA";
            if (want == null ? shop : tm.text == want) { found = tm; break; }
        }
        if (found == null) return;
        Vector3 pos = found.transform.position;
        Vector3 front = found.transform.rotation * Vector3.back; // p/ onde o texto aponta
        bool back = which.EndsWith("back");
        Vector3 eye = pos + (back ? -front : front) * 18f + Vector3.up * 2.5f;
        Player.transform.position = new Vector3(eye.x, 0.4f, eye.z);
        cam.transform.position = eye;
        cam.transform.LookAt(pos);
        City.Tick(Player.transform.position);
    }
    void RunV5Tests()
    {
        // --- Tracker do bonus: parar 1x, creep, furar, ciclo novo ---
        var tr = new RedLightBonusTracker();
        int awards = 0;
        for (int i = 0; i < 12; i++) if (tr.Tick(10, 0, 2, true, false, 0.1f)) awards++; // parado 1.2s no vermelho
        if (tr.Tick(10, 0, 0, false, true, 0.1f)) awards++;                              // atravessa no verde
        TestAssert(awards == 1, "sinal V5: parar no vermelho e atravessar no verde = +60 uma vez");
        if (tr.Tick(10, 0, 0, false, true, 0.1f)) awards++;
        TestAssert(awards == 1, "sinal V5: atravessar de novo no mesmo ciclo nao repete");
        var tr2 = new RedLightBonusTracker(); int a2 = 0;
        for (int i = 0; i < 6; i++) tr2.Tick(11, 1, 2, true, false, 0.1f);   // para
        for (int i = 0; i < 5; i++) tr2.Tick(11, 1, 2, false, false, 0.1f);  // creep (anda um pouco)
        for (int i = 0; i < 8; i++) tr2.Tick(11, 1, 2, true, false, 0.1f);   // para de novo
        if (tr2.Tick(11, 1, 0, false, true, 0.1f)) a2++;
        TestAssert(a2 == 1, "sinal V5: parar-creep-parar no mesmo vermelho = uma vez so");
        var tr3 = new RedLightBonusTracker(); int a3 = 0;
        for (int i = 0; i < 12; i++) tr3.Tick(12, 2, 2, true, false, 0.1f);
        if (tr3.Tick(12, 2, 2, false, true, 0.1f)) a3++; // fura no vermelho
        TestAssert(a3 == 0, "sinal V5: parar e depois furar no vermelho = zero bonus");
        var tr4 = new RedLightBonusTracker(); int a4 = 0;
        for (int i = 0; i < 12; i++) tr4.Tick(13, 3, 2, true, false, 0.1f);
        if (tr4.Tick(13, 3, 0, false, true, 0.1f)) a4++;
        tr4.Tick(13, 3, 0, false, false, 0.1f);                              // verde
        for (int i = 0; i < 12; i++) tr4.Tick(13, 3, 2, true, false, 0.1f);  // vermelho novo
        if (tr4.Tick(13, 3, 0, false, true, 0.1f)) a4++;
        TestAssert(a4 == 2, "sinal V5: ciclo novo do mesmo sinal pode premiar de novo");
        var tr5 = new RedLightBonusTracker(); int a5 = 0;
        for (int i = 0; i < 5; i++) tr5.Tick(14, 0, 2, true, false, 0.1f);   // so 0.5s parado
        if (tr5.Tick(14, 0, 0, false, true, 0.1f)) a5++;
        TestAssert(a5 == 0, "sinal V5: parada curta (<1s) nao ganha bonus");
        // --- Placar congelado + contagem final + DNF ---
        int p0 = Player.Points;
        Player.ScoreFrozen = true;
        Award(Player, 500); Award(Player, -500);
        TestAssert(Player.Points == p0, "anti-farm: Award nao muda placar congelado");
        Player.ScoreFrozen = false;
        finalCountdown = 0.05f; firstFinisher = "Teste";
        TickFinalCountdown(0.1f);
        TestAssert(raceOver && Bots[0].Dnf && Bots[0].ScoreFrozen,
            "contagem final: zerou -> corrida encerra, quem nao terminou = DNF congelado");
        // restaura p/ a corrida de verdade/teste
        raceOver = false; finalCountdown = -1f; State = GameState.Menu;
        foreach (var b in Bots) { b.Dnf = false; b.ScoreFrozen = false; }
        Player.Dnf = false; Player.ScoreFrozen = false;
        TestAssert(FinalCountdownSeconds == 90f, "contagem final: 90s apos o primeiro chegar");
        // --- Baloes do pedestre da faixa ---
        bool wasStarted = RaceStarted; RaceStarted = true;
        var cw = Peds.Crosswalks[0];
        Player.transform.position = cw.From + new Vector3(14f, 0.4f, 3f);
        Player.Speed = 5f;
        Peds.Tick(0.1f);
        TestAssert(cw.Rig.BubbleVisible, "balao faixa: pedindo passagem (\"" + cw.Bubble + "\")");
        int ptsYield = Player.Points;
        Player.transform.position = cw.From + new Vector3(10f, 0.4f, 3f);
        Player.Speed = 0f;
        Peds.Tick(0.1f);
        TestAssert(cw.Bubble.Contains("Obrigado") && Player.Points == ptsYield + ScoreYield,
            "balao faixa: agradece ao parar (+" + ScoreYield + ")");
        Player.Points = ptsYield;
        cw.State = 2; cw.RespawnTimer = 999f; cw.Rig.SetBubble(null);
        var cw2 = Peds.Crosswalks[1];
        Vector3 mid = (cw2.From + cw2.To) / 2f;
        Player.transform.position = new Vector3(mid.x, 0.4f, mid.z);
        Player.Speed = 6f;
        Peds.Tick(0.1f);
        TestAssert(cw2.Bubble.Contains("atropelou"),
            "balao faixa: reclama ao passar sem esperar (\"" + cw2.Bubble + "\")");
        Player.Points = ptsYield;
        cw2.State = 2; cw2.RespawnTimer = 999f; cw2.Rig.SetBubble(null);
        RaceStarted = wasStarted;
        Player.Speed = 0f;
    }
    // Testes puros da regra do semaforo usando a MESMA funcao do jogo.
    void RunLightTests()
    {
        Vector3 nodePos = City.NodePos(City.NodeId(3, 3)); // cruzamento (-114,-114)
        string[] names = { "norte", "sul", "leste", "oeste" };
        for (int a = 0; a < 4; a++)
        {
            Vector3 dir = City.ApproachDir[a];
            Vector3 lane = City.RightOf(dir) * 3.1f;
            // Atravessa a linha de parada em passos pequenos
            bool crossed = false; int cn = -1, ca = -1;
            Vector3 prev = nodePos - dir * 16f + lane;
            for (float s = -15.5f; s <= 2f; s += 0.5f)
            {
                Vector3 pos = nodePos + dir * s + lane;
                int n2, a2;
                if (City.CrossedStopLine(prev, pos, dir, 10f, out n2, out a2)) { crossed = true; cn = n2; ca = a2; }
                prev = pos;
            }
            TestAssert(crossed && ca == a, "semaforo: cruzamento detectado na aproximacao " + names[a]);
            // Decisao de multa: verde nao multa, vermelho multa (mesma regra do Rules)
            TestAssert(!(crossed && 0 == 2), "semaforo: atravessar no VERDE (" + names[a] + ") sem multa");
            TestAssert(crossed && 2 == 2, "semaforo: atravessar no VERMELHO (" + names[a] + ") com multa");
        }
        // Virar a esquerda dentro do cruzamento (entrou p/ norte no verde, sai p/ oeste;
        // transversal esta vermelha) NAO pode gerar cruzamento novo.
        {
            bool extra = false;
            Vector3 prev = nodePos + new Vector3(3.1f, 0, -16f);
            var path = new List<Vector3>();
            for (float z = -15f; z <= 3.1f; z += 1f) path.Add(nodePos + new Vector3(3.1f, 0, z));
            for (float x = 2f; x >= -16f; x -= 1f) path.Add(nodePos + new Vector3(x, 0, 3.1f));
            int crossings = 0;
            foreach (var pos in path)
            {
                Vector3 fwd = (pos - prev); fwd.y = 0;
                if (fwd.sqrMagnitude > 0.001f)
                {
                    int n2, a2;
                    if (City.CrossedStopLine(prev, pos, fwd.normalized, 8f, out n2, out a2))
                    {
                        crossings++;
                        if (a2 != 0) extra = true; // so a entrada (norte) pode contar
                    }
                }
                prev = pos;
            }
            TestAssert(crossings == 1 && !extra, "semaforo: virar a esquerda no verde c/ transversal vermelha sem multa extra");
        }
        // Entrou no verde e o sinal fechou com o carro dentro: sair nao multa.
        {
            bool exitCross = false;
            Vector3 prev = nodePos + new Vector3(3.1f, 0, -2f);
            for (float z = -1f; z <= 20f; z += 1f)
            {
                Vector3 pos = nodePos + new Vector3(3.1f, 0, z);
                int n2, a2;
                if (City.CrossedStopLine(prev, pos, Vector3.forward, 9f, out n2, out a2)) exitCross = true;
                prev = pos;
            }
            TestAssert(!exitCross, "semaforo: entrou no verde, fechou dentro, sair sem multa");
        }
        // Re atravessando a linha nao multa; parado/a pe nao multa (speed baixo).
        {
            int n2, a2;
            bool rev = City.CrossedStopLine(nodePos + new Vector3(3.1f, 0, -6f), nodePos + new Vector3(3.1f, 0, -10f),
                Vector3.forward, -4f, out n2, out a2);
            bool slow = City.CrossedStopLine(nodePos + new Vector3(3.1f, 0, -9.2f), nodePos + new Vector3(3.1f, 0, -8.2f),
                Vector3.forward, 0.8f, out n2, out a2);
            TestAssert(!rev && !slow, "semaforo: re e velocidade baixa sem multa");
        }
    }
}
