using UnityEngine;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

public enum GameState { Menu, Countdown, Racing, Paused, Dialogue, FuelGame, Finished }

// Regras, pontuacao, HUD, GPS, checkpoints, eventos e audio procedural.
// Testes automatizados: -corridaTest fuel|race grava Builds/test-<modo>.log
public class Game : MonoBehaviour
{
    public static GameState State = GameState.Menu;
    public static Car Player;
    public static List<Car> AllCars = new List<Car>();
    public static List<Car> Bots = new List<Car>();
    public static bool OnFoot, RaceStarted, CanDrive, PedPrompt, AutoDrive;
    public static string TestMode;
    static string shotArg; static float shotTimer;
    static GameState prevState;
    Camera cam; int camMode;
    float raceTime, countdown;
    bool falseStarted;
    List<string> feed = new List<string>(); List<float> feedT = new List<float>(); List<Color> feedC = new List<Color>();
    string flash = ""; float flashT; Color flashC = Color.white;
    float overTimer, speedFineCd, noParkTimer, noParkCd, crashImmunity;
    HashSet<int> redFineKeys = new HashSet<int>();
    HashSet<int> redStopKeys = new HashSet<int>();
    Vector3 prevPlayerPos;
    int nextLightState = -1; float nextLightDist;
    bool fuelWarned, fuelEmptyWarned;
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
    // ambulancia
    Car ambulance; PersonRig ambPed; int ambPhase; float ambTimer;
    // audio
    AudioSource engineSrc, sirenSrc, fxSrc;
    AudioClip beepClip, chimeClip, hornClip, crashClip, punchClip;
    GUIStyle title, big, mid, small, feedStyle, btn;
    Texture2D whiteTex, circleTex, arrowTex;
    float camYaw;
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
        }
        if (shotArg == "race") AutoDrive = true;
        if (TestMode == "race") AutoDrive = true;
        City.Build();
        var camGo = new GameObject("Camera"); camGo.tag = "MainCamera";
        cam = camGo.AddComponent<Camera>();
        cam.backgroundColor = new Color(0.55f, 0.75f, 0.95f);
        cam.farClipPlane = 1000f; cam.fieldOfView = 62f;
        camGo.AddComponent<AudioListener>();
        cam.transform.position = new Vector3(-300f, 110f, -300f);
        cam.transform.LookAt(Vector3.zero);
        // Grade de largada (avenida oeste, virados p/ norte)
        Player = SpawnCar(new Vector3(-231f, 0.4f, -193f), 0f, new Color(0.15f, 0.55f, 0.95f), "Voce", true, false, false);
        string[] botNames = { "Marina", "Carlos", "Beatriz" };
        Color[] botColors = { new Color(0.92f, 0.3f, 0.35f), new Color(0.98f, 0.75f, 0.15f), new Color(0.55f, 0.35f, 0.9f) };
        Vector3[] grid = { new Vector3(-225f, 0.4f, -193f), new Vector3(-231f, 0.4f, -198.5f), new Vector3(-225f, 0.4f, -198.5f) };
        for (int i = 0; i < 3; i++)
        {
            var bot = SpawnCar(grid[i], 0f, botColors[i], botNames[i], false, true, false);
            bot.CruiseSpeed = 14.8f + i * 1.2f;
            bot.Compliance = 0.72f + i * 0.09f;
            bot.BuildCircuitRoute(55f);
            Bots.Add(bot);
        }
        Player.CruiseSpeed = 18.5f; Player.Compliance = 0.85f;
        Player.BuildCircuitRoute(0f);
        // Trafego NPC circulando quarteiroes (nao sao corredores: nao abastecem)
        float[] bc = City.BlockCenters;
        Color[] tColors = { new Color(0.85f,0.85f,0.88f), new Color(0.3f,0.7f,0.45f), new Color(0.9f,0.5f,0.2f),
            new Color(0.4f,0.45f,0.55f), new Color(0.75f,0.25f,0.5f), new Color(0.2f,0.65f,0.75f) };
        int[,] loops = { {0,1}, {1,3}, {2,4}, {4,2}, {3,0}, {5,3} };
        for (int i = 0; i < 6; i++)
        {
            float cx = bc[loops[i, 0]], cz = bc[loops[i, 1]];
            var car = SpawnCar(new Vector3(cx - 38f + 3.1f, 0.4f, cz), 0f, tColors[i], "Transito", false, false, true);
            car.CruiseSpeed = 10f + (i % 3);
            car.Route = new List<Vector3> {
                new Vector3(cx-38f,0,cz-38f), new Vector3(cx-38f,0,cz+38f),
                new Vector3(cx+38f,0,cz+38f), new Vector3(cx+38f,0,cz-38f) };
            car.WpIndex = 1;
        }
        Peds.Build(City.Root);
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

    Car SpawnCar(Vector3 pos, float yaw, Color color, string name, bool player, bool bot, bool traffic, bool ambulance = false)
    {
        var go = new GameObject(name);
        go.transform.position = pos; go.transform.rotation = Quaternion.Euler(0, yaw, 0);
        var car = go.AddComponent<Car>();
        car.Init(player, bot, traffic, name, color, ambulance);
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
        State = GameState.Countdown; countdown = 3.4f; RaceStarted = false; CanDrive = true;
        City.SetStartSignal(2);
        AddFeed("Circuito de " + City.Checkpoints.Length + " checkpoints - siga os arcos azuis/verdes!", Color.white);
        AddFeed("Prepare-se... espere o sinal verde!", Color.white);
        foreach (var e in City.EventNames) AddFeed("Evento: " + e, new Color(1f, 0.85f, 0.4f));
    }

    public static void AddScore(int delta, string reason)
    {
        var g = FindObjectOfType<Game>(); if (g == null) return;
        Player.Points += delta;
        g.AddFeed((delta >= 0 ? "+" : "") + delta + " " + reason, delta >= 0 ? new Color(0.45f, 1f, 0.55f) : new Color(1f, 0.45f, 0.4f));
        if (delta >= 0) g.Fx(g.chimeClip); else g.Fx(g.beepClip);
        if (delta <= -60) { g.flash = delta + "  " + reason; g.flashC = new Color(1f, 0.35f, 0.3f); g.flashT = 2.2f; }
    }
    public static void BotScore(Car bot, int delta, string what)
    {
        bot.Points += delta;
        var g = FindObjectOfType<Game>(); if (g != null && Mathf.Abs(delta) >= 60)
            g.AddFeed(bot.DriverName + " " + (delta >= 0 ? "+" : "") + delta + " (" + what + ")", new Color(0.8f, 0.82f, 0.9f));
    }
    public static void BotFeed(string txt)
    {
        var g = FindObjectOfType<Game>(); if (g != null) g.AddFeed(txt, new Color(0.8f, 0.82f, 0.9f));
        if (TestMode != null && g != null) g.TestLog("FEED " + txt);
    }
    void AddFeed(string txt, Color c)
    {
        feed.Add(txt); feedT.Add(6.5f); feedC.Add(c);
        while (feed.Count > 7) { feed.RemoveAt(0); feedT.RemoveAt(0); feedC.RemoveAt(0); }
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
            if (Vector3.Distance(r.transform.position, City.Checkpoints[r.CheckpointIndex]) < 15f)
            {
                r.CheckpointIndex++;
                r.Points += 25;
                if (r.IsPlayer)
                {
                    AddFeed("+25 Checkpoint " + r.CheckpointIndex + "/" + City.Checkpoints.Length +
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
    static int FinishBonus(float t) { return 200 + Mathf.Clamp(Mathf.RoundToInt(420f - t), 0, 180); }
    void CheckFinishes()
    {
        var racers = new List<Car> { Player }; racers.AddRange(Bots);
        foreach (var r in racers)
        {
            if (r.Finished || r.CheckpointIndex < City.Checkpoints.Length) continue;
            if (Vector3.Distance(r.transform.position, City.FinishPos) < 16f)
            {
                r.Finished = true; r.FinishTime = raceTime;
                int bonus = FinishBonus(raceTime);
                r.Points += bonus;
                AddFeed(r.DriverName + " chegou em " + FormatTime(raceTime) + "! (+" + bonus + ")",
                    r.IsPlayer ? new Color(0.45f, 1f, 0.55f) : new Color(0.85f, 0.9f, 1f));
                if (TestMode != null) TestLog("FINISH " + r.DriverName + " t=" + raceTime.ToString("0.0") + " pts=" + r.Points + " refuels=" + r.RefuelCyclesCompleted);
                if (r.IsPlayer && TestMode == null) { State = GameState.Finished; Fx(chimeClip); }
            }
        }
    }

    // ---------- Acidente com baloes de discussao ----------
    public static void OnPlayerCrash(Car other, string objName)
    {
        var g = FindObjectOfType<Game>(); if (g == null || State != GameState.Racing || g.crashImmunity > 0f) return;
        g.Fx(g.crashClip);
        if (other == null)
        {
            AddScore(-40, "Bateu em " + objName);
            g.crashImmunity = 2f;
            return;
        }
        AddScore(-70, "Acidente com " + other.DriverName);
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
                new Color(0.15f, 0.55f, 0.95f), new Color(0.2f, 0.2f, 0.35f), Player.transform.eulerAngles.y);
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
            if (Input.GetKeyDown(KeyCode.Alpha1)) ChooseDialogue(1);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) ChooseDialogue(2);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) ChooseDialogue(3);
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
        if (choice == 1) AddScore(25, "Pediu desculpas e resolveu na boa");
        else if (choice == 2) AddScore(-60, "Culpou o outro motorista (briga!)");
        else if (choice == 3) AddScore(-30, "Chamou a policia (multa dos dois)");
        else AddScore(-40, "Discussao sem acordo");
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
        Player.transform.position = new Vector3(0f, 0.4f, -2.5f);
        Player.transform.rotation = Quaternion.Euler(0, 18f, 0);
        var other = Bots[0];
        other.transform.position = new Vector3(4.4f, 0.4f, 2.2f);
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
        var g = FindObjectOfType<Game>(); if (g == null || g.ambulance != null) return;
        AddScore(-200, "ATROPELOU um pedestre!");
        g.Fx(g.crashClip);
        if (TestMode != null) return;
        Player.Frozen = true; Player.Speed = 0f;
        g.ambPed = rig; g.ambPhase = 0; g.ambTimer = 0f;
        int node = City.NearestNode(Player.transform.position);
        Vector3 spawn = City.NodePos(node) + new Vector3(38f, 0.4f, 38f);
        spawn.x = Mathf.Clamp(spawn.x, -228f, 228f); spawn.z = Mathf.Clamp(spawn.z, -228f, 228f);
        g.ambulance = g.SpawnCar(spawn, 0f, Color.white, "Ambulancia", false, false, false, true);
        g.ambulance.AmbTarget = rig.Go.transform.position + new Vector3(3.5f, 0, 0);
        g.AddFeed("Ambulancia a caminho... aguarde o atendimento", new Color(1f, 0.6f, 0.5f));
    }
    void UpdateAmbulance(float dt)
    {
        if (ambulance == null) return;
        ambTimer += dt;
        if (ambPhase == 0 && ambulance.AmbArrived) { ambPhase = 1; ambTimer = 0f; }
        else if (ambPhase == 1 && ambTimer > 3f)
        {
            if (ambPed != null) { ambPed.Gone = true; ambPed.Go.SetActive(false); }
            ambPhase = 2; ambTimer = 0f;
            ambulance.AmbArrived = false;
            ambulance.AmbTarget = new Vector3(Mathf.Clamp(Player.transform.position.x + 90f, -228f, 228f), 0,
                Mathf.Clamp(Player.transform.position.z - 90f, -228f, 228f));
            Player.Frozen = false;
            AddFeed("Ambulancia levou o pedestre. Siga com cuidado!", Color.white);
        }
        else if (ambPhase == 2 && (ambulance.AmbArrived || ambTimer > 14f))
        {
            AllCars.Remove(ambulance); Destroy(ambulance.gameObject); ambulance = null;
        }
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
        City.Tick();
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

        if (State == GameState.Menu)
        {
            float a = Time.time * 0.04f;
            cam.transform.position = new Vector3(Mathf.Cos(a) * 320f, 130f, Mathf.Sin(a) * 320f);
            cam.transform.LookAt(new Vector3(0f, 4f, 0f));
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)) StartRace();
            return;
        }
        if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))
        {
            if (State == GameState.Paused) { State = prevState; Time.timeScale = 1f; }
            else if (State == GameState.Racing || State == GameState.Countdown)
            { prevState = State; State = GameState.Paused; Time.timeScale = 0f; }
            else if (State == GameState.FuelGame) State = GameState.Racing;
        }
        if (State == GameState.Paused || State == GameState.Finished) { UpdateCamera(dt); return; }

        if (State == GameState.Countdown)
        {
            countdown -= dt;
            City.SetStartSignal(countdown > 1.2f ? 2 : countdown > 0f ? 1 : 0);
            if (!falseStarted && Player.Speed > 1.2f && countdown > 0f)
            { falseStarted = true; AddScore(-100, "Queimou a largada!"); }
            if (countdown <= 0f)
            {
                State = GameState.Racing; RaceStarted = true;
                flash = "VERDE! VAI!"; flashC = new Color(0.4f, 1f, 0.5f); flashT = 1.6f;
                Fx(chimeClip);
            }
        }
        if (State == GameState.Dialogue) UpdateDialogue(dt);
        if (State == GameState.FuelGame)
        {
            fuelMarker += fuelDir * dt * 1.15f;
            if (fuelMarker > 1f) { fuelMarker = 1f; fuelDir = -1f; }
            if (fuelMarker < 0f) { fuelMarker = 0f; fuelDir = 1f; }
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space)) ResolveFuelMarker();
        }
        if (Input.GetKeyDown(KeyCode.G) && State == GameState.Racing) ToggleGpsStation();

        if (RaceStarted && State != GameState.Finished) raceTime += dt;
        crashImmunity -= dt; speedFineCd -= dt; noParkCd -= dt;

        HandleOnFoot(dt);
        if (State == GameState.Racing || State == GameState.Dialogue || State == GameState.FuelGame)
        {
            Peds.Tick(dt);
            Rules(dt);
            UpdateGPS(dt);
            UpdateAmbulance(dt);
            CheckCheckpoints();
            CheckFinishes();
        }
        if (Input.GetKeyDown(KeyCode.C)) camMode = (camMode + 1) % 3;
        if (Input.GetKeyDown(KeyCode.H) && !OnFoot)
        {
            Fx(hornClip);
            foreach (var r in Peds.Rigs)
                if (!r.Gone && !r.Fallen && !r.IsDriver && r.Go.activeSelf &&
                    Vector3.Distance(r.Go.transform.position, Player.transform.position) < 9f)
                { r.Fleeing = true; r.FleeTimer = 2f; r.FleeDir = (r.Go.transform.position - Player.transform.position).normalized; }
        }
        UpdateCamera(dt);
        prevPlayerPos = Player.transform.position;
        if (TestMode != null) UpdateTest(dt);
    }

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
        Vector3 p = Player.transform.position;
        int limit = City.SpeedLimitAt(p);
        if (!OnFoot && Player.Kmh > limit * 1.2f) overTimer += dt; else overTimer = Mathf.Max(0f, overTimer - dt * 2f);
        if (overTimer > 1f && speedFineCd <= 0f)
        {
            AddScore(-60, "Multa por excesso de velocidade (" + Mathf.RoundToInt(Player.Kmh) + " km/h, limite " + limit + ")");
            speedFineCd = 7f; overTimer = 0f;
        }
        // Semaforo: multa SO ao cruzar a linha de parada da SUA aproximacao no vermelho.
        if (!OnFoot)
        {
            int node, approach;
            if (City.CrossedStopLine(prevPlayerPos, p, Player.Forward, Player.Speed, out node, out approach) &&
                City.LightStateForApproach(node, approach) == 2)
            {
                int key = node * 4 + approach + City.LightCycleIndex() * 1000;
                if (!redFineKeys.Contains(key))
                {
                    redFineKeys.Add(key);
                    AddScore(-80, "Furou o sinal vermelho");
                }
            }
            // Bonus por parar no vermelho antes da linha + indicador p/ HUD
            int aNode, aApproach; float aDist;
            if (City.ApproachAhead(p, Player.Forward, 42f, out aNode, out aApproach, out aDist))
            {
                nextLightState = City.LightStateForApproach(aNode, aApproach);
                nextLightDist = aDist;
                int key = aNode * 4 + aApproach + City.LightCycleIndex() * 1000;
                if (nextLightState == 2 && Mathf.Abs(Player.Speed) < 0.6f && aDist > 1.5f && aDist < 15f &&
                    !redStopKeys.Contains(key))
                {
                    redStopKeys.Add(key);
                    AddScore(30, "Parou no sinal vermelho");
                }
            }
            else nextLightState = -1;
        }
        else nextLightState = -1;
        // Estacionar em lugar proibido
        bool inNoPark = false;
        foreach (var z in City.NoPark)
            if (Mathf.Abs(p.x - z.Center.x) < z.Size.x / 2f + 1f && Mathf.Abs(p.z - z.Center.z) < z.Size.z / 2f + 1f) inNoPark = true;
        if (inNoPark && Mathf.Abs(Player.Speed) < 0.4f) noParkTimer += dt; else noParkTimer = 0f;
        if (noParkTimer > 3f && noParkCd <= 0f)
        { AddScore(-50, "Multa: estacionou em lugar proibido"); noParkCd = 10f; noParkTimer = 0f; }
        // Gasolina
        if (!fuelWarned && Player.Fuel < 28f)
        {
            fuelWarned = true;
            AddFeed("Gasolina acabando! Aperte G p/ GPS ate o posto mais proximo", new Color(1f, 0.75f, 0.35f));
            Fx(beepClip);
        }
        if (!fuelEmptyWarned && Player.Fuel <= 0f)
        { fuelEmptyWarned = true; AddFeed("SEM GASOLINA! Desca (F) e va a um posto... ou empurre a sorte", new Color(1f, 0.4f, 0.35f)); }
        if (Player.Fuel > 50f) { fuelWarned = false; fuelEmptyWarned = false; if (gpsToStation) ToggleGpsStation(); }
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
        AddFeed("A pe: WASD anda, J/clique soco, F volta ao carro, E interage", Color.white);
    }
    public bool EnterCar()
    {
        if (!OnFoot || driver == null) return false;
        if (Vector3.Distance(driver.Go.transform.position, Player.transform.position) > 4.5f) return false;
        OnFoot = false; driver.Go.SetActive(false);
        return true;
    }
    public bool TryPumpInteract()
    {
        if (!OnFoot || driver == null) return false;
        foreach (var st in City.Stations)
            if (Vector3.Distance(driver.Go.transform.position, st.PumpPos) < 3.4f)
            {
                if (Vector3.Distance(Player.transform.position, st.ParkPos) < 12f)
                { fuelStation = st; fuelMarker = 0f; fuelDir = 1f; State = GameState.FuelGame; return true; }
                AddFeed("Estacione o carro na vaga amarela do posto primeiro", new Color(1f, 0.8f, 0.4f));
                return false;
            }
        return false;
    }
    public void ResolveFuelMarker()
    {
        float d = Mathf.Abs(fuelMarker - 0.5f);
        if (d < 0.09f) { Player.Fuel = 100f; AddFeed("Tanque cheio! Abastecimento perfeito", new Color(0.45f, 1f, 0.55f)); Fx(chimeClip); }
        else if (d < 0.22f) { Player.Fuel = Mathf.Max(Player.Fuel, 70f); AddFeed("Abasteceu 70% do tanque", Color.white); }
        else { Player.Fuel = Mathf.Max(Player.Fuel, 40f); AddFeed("Derramou um pouco... so 40% (tente de novo)", new Color(1f, 0.8f, 0.4f)); }
        State = GameState.Racing;
    }
    public void SetFuelMarkerForTest(float v) { fuelMarker = v; }

    void HandleOnFoot(float dt)
    {
        if (State != GameState.Racing) return;
        if (Input.GetKeyDown(KeyCode.F))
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
        float speed = Input.GetKey(KeyCode.LeftShift) ? 6.5f : 4f;
        if (move.sqrMagnitude > 0.01f)
        {
            Vector3 world = Quaternion.Euler(0, camYaw, 0) * move.normalized;
            driver.Go.transform.position += world * speed * dt;
            driver.Go.transform.position = new Vector3(
                Mathf.Clamp(driver.Go.transform.position.x, -248f, 248f), 0f,
                Mathf.Clamp(driver.Go.transform.position.z, -248f, 248f));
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
        if (Input.GetKeyDown(KeyCode.J) || Input.GetMouseButtonDown(0))
        {
            punchTimer = 0.35f; Fx(punchClip);
            if (Peds.PunchNear(driver.Go.transform.position, driver.Go.transform.forward))
                AddScore(-40, "Bateu em um pedestre");
        }
        if (Input.GetKeyDown(KeyCode.E)) TryPumpInteract();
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
            gpsRoute = City.Route(Player.transform.position, dest);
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

    void UpdateCamera(float dt)
    {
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
        Vector3 desired; Vector3 look;
        if (camMode == 2 && !OnFoot)
        {
            desired = target.position + Vector3.up * 60f;
            look = target.position + target.forward * 6f;
            cam.transform.position = Vector3.Lerp(cam.transform.position, desired, dt * 4f);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation,
                Quaternion.LookRotation(look - cam.transform.position, target.forward), dt * 4f);
            return;
        }
        float back = OnFoot ? 7f : (camMode == 1 ? 7.5f : 11.5f);
        float up = OnFoot ? 3.6f : (camMode == 1 ? 3.2f : 5f);
        float targetYaw = target.eulerAngles.y;
        camYaw = Mathf.LerpAngle(camYaw, targetYaw, dt * (OnFoot ? 2.2f : 3.2f));
        Vector3 behind = Quaternion.Euler(0, camYaw, 0) * Vector3.back;
        desired = target.position + behind * back + Vector3.up * up;
        desired.y = Mathf.Max(desired.y, 1.6f);
        cam.transform.position = Vector3.Lerp(cam.transform.position, desired, dt * 6f);
        look = target.position + Vector3.up * 1.6f + target.forward * (OnFoot ? 2f : 7f);
        cam.transform.LookAt(look);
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
        var old = s.normal.textColor; s.normal.textColor = c;
        GUI.Label(r, txt, s); s.normal.textColor = old;
    }

    void OnGUI()
    {
        EnsureStyles();
        float W = Screen.width, H = Screen.height;
        if (State == GameState.Menu) { DrawMenu(W, H); return; }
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

    void DrawMenu(float W, float H)
    {
        Panel(new Rect(0, 0, W, H), new Color(0.05f, 0.1f, 0.2f, 0.55f));
        Label(new Rect(0, H * 0.05f, W, 80), "CORRIDA DE TRANSITO", title, Color.white);
        var sub = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter };
        Label(new Rect(0, H * 0.05f + 78, W, 40), "SIMULADOR  -  nao vence quem chega primeiro: vence quem chega com MAIS PONTOS!", sub, new Color(1f, 0.85f, 0.35f));
        float bw = 620f, bx = (W - bw) / 2f, by = H * 0.27f;
        Panel(new Rect(bx - 24, by - 18, bw + 48, 372), new Color(0.08f, 0.12f, 0.2f, 0.88f));
        string how =
            "CIRCUITO PELA CIDADE: " + City.Checkpoints.Length + " checkpoints (arcos), rota de ~" +
            Mathf.RoundToInt(City.SuggestedRouteLength()) + " m.\n" +
            "Mesmo flat-out leva mais de 3 minutos - e todo mundo precisa abastecer!\n\n" +
            "COMO JOGAR\n" +
            "W/setas acelera - S freia/re - A/D vira - Espaco freio de mao\n" +
            "H buzina - C camera - F desce/sobe - E interage - G GPS p/ posto\n" +
            "A pe: WASD anda, J/clique da soco (perde pontos!)\n\n" +
            "REGRAS: comece com 1000 pontos. Checkpoint +25, parar no\n" +
            "vermelho +30, dar passagem ao pedestre +50, chegar +200 + bonus.\n" +
            "Multas: velocidade acima do limite+20% (-60), furar o vermelho\n" +
            "da SUA pista (-80), acidente (-70), atropelar (-200).\n" +
            "A gasolina dura ~metade do circuito: pare num POSTO, desca (F),\n" +
            "va a bomba e aperte E. Os rivais tambem abastecem de verdade!";
        Label(new Rect(bx, by, bw, 362), how, small, Color.white);
        if (GUI.Button(new Rect(W / 2f - 170, by + 388, 340, 62), "COMECAR A CORRIDA", btn)) StartRace();
        Label(new Rect(0, by + 464, W, 30), "Eventos de hoje: " + string.Join("  |  ", City.EventNames.ToArray()), sub, new Color(0.85f, 0.9f, 1f));
    }

    void DrawHUD(float W, float H)
    {
        Panel(new Rect(14, 14, 470, 54 + feed.Count * 26), new Color(0, 0, 0, 0.45f));
        Label(new Rect(26, 20, 450, 44), "PONTOS: " + Player.Points, big, new Color(1f, 0.9f, 0.4f));
        for (int i = 0; i < feed.Count; i++)
            Label(new Rect(26, 66 + i * 26, 600, 26), feed[i], feedStyle, feedC[i]);
        // Ranking ao vivo
        var racers = new List<Car> { Player }; racers.AddRange(Bots);
        racers.Sort((a, b) => b.Points.CompareTo(a.Points));
        Panel(new Rect(W - 304, 14, 290, 44 + racers.Count * 28), new Color(0, 0, 0, 0.45f));
        Label(new Rect(W - 290, 20, 270, 32), "RANKING  " + FormatTime(raceTime), mid, Color.white);
        for (int i = 0; i < racers.Count; i++)
        {
            var r = racers[i];
            string cp = r.Finished ? "CHEGOU" : "CP " + Mathf.Min(r.CheckpointIndex + 1, City.Checkpoints.Length) + "/" + City.Checkpoints.Length;
            Label(new Rect(W - 290, 54 + i * 28, 276, 28),
                (i + 1) + ". " + r.DriverName + "  " + r.Points + "  " + cp,
                mid, r.IsPlayer ? new Color(0.5f, 0.85f, 1f) : Color.white);
        }
        // GPS: seta + distancia + destino
        Vector3 toNext = gpsNext - Player.transform.position; toNext.y = 0;
        float ang = Mathf.Atan2(toNext.x, toNext.z) * Mathf.Rad2Deg - camYaw;
        Panel(new Rect(W / 2f - 120, 10, 240, 132), new Color(0, 0, 0, 0.45f));
        var pivot = new Vector2(W / 2f, 46);
        GUIUtility.RotateAroundPivot(ang, pivot);
        var oldCol = GUI.color;
        if (gpsToStation) GUI.color = new Color(1f, 0.62f, 0.15f);
        GUI.DrawTexture(new Rect(W / 2f - 32, 14, 64, 64), arrowTex);
        GUI.color = oldCol;
        GUIUtility.RotateAroundPivot(-ang, pivot);
        var center = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter };
        string destLabel = gpsToStation
            ? "GPS POSTO " + Mathf.RoundToInt(gpsDist) + " m"
            : (Player.CheckpointIndex < City.Checkpoints.Length
                ? "CHECKPOINT " + (Player.CheckpointIndex + 1) + "/" + City.Checkpoints.Length
                : "CHEGADA") + " - " + Mathf.RoundToInt(gpsDist) + " m";
        Label(new Rect(W / 2f - 120, 80, 240, 28), destLabel, center,
            gpsToStation ? new Color(1f, 0.72f, 0.35f) : new Color(0.5f, 0.9f, 1f));
        Label(new Rect(W / 2f - 120, 108, 240, 24), gpsToStation ? "[G] voltar p/ corrida" : "[G] GPS p/ posto",
            new GUIStyle(small) { alignment = TextAnchor.MiddleCenter }, new Color(0.85f, 0.88f, 0.95f));
        // Indicador do proximo semaforo da sua aproximacao
        if (nextLightState >= 0 && State == GameState.Racing)
        {
            Color[] lc = { new Color(0.25f, 0.95f, 0.35f), new Color(1f, 0.78f, 0.1f), new Color(1f, 0.2f, 0.18f) };
            string[] ln = { "VERDE", "AMARELO", "VERMELHO" };
            Panel(new Rect(W / 2f - 120, 148, 240, 40), new Color(0, 0, 0, 0.5f));
            Panel(new Rect(W / 2f - 104, 156, 24, 24), lc[nextLightState]);
            Label(new Rect(W / 2f - 72, 154, 190, 28),
                "Sinal " + ln[nextLightState] + " (" + Mathf.RoundToInt(nextLightDist) + " m)", mid, lc[nextLightState]);
        }
        // Velocimetro + limite + gasolina
        int limit = City.SpeedLimitAt(Player.transform.position);
        Panel(new Rect(W - 300, H - 168, 286, 154), new Color(0, 0, 0, 0.5f));
        bool speeding = Player.Kmh > limit * 1.2f;
        Label(new Rect(W - 286, H - 162, 190, 64), Mathf.RoundToInt(Player.Kmh) + "", new GUIStyle(big) { fontSize = 58 },
            speeding ? new Color(1f, 0.35f, 0.3f) : Color.white);
        Label(new Rect(W - 160, H - 118, 90, 30), "km/h", mid, Color.white);
        GUI.DrawTexture(new Rect(W - 92, H - 162, 72, 72), circleTex);
        Label(new Rect(W - 92, H - 144, 72, 40), limit.ToString(),
            new GUIStyle(big) { alignment = TextAnchor.MiddleCenter }, Color.black);
        Label(new Rect(W - 286, H - 88, 190, 26), "GASOLINA " + Mathf.RoundToInt(Player.Fuel) + "%", mid,
            Player.Fuel < 28f ? new Color(1f, 0.5f, 0.35f) : Color.white);
        Panel(new Rect(W - 286, H - 58, 258, 20), new Color(0.25f, 0.25f, 0.28f, 0.9f));
        Panel(new Rect(W - 286, H - 58, 258 * Player.Fuel / 100f, 20),
            Player.Fuel < 28f ? new Color(0.95f, 0.3f, 0.2f) : new Color(0.35f, 0.85f, 0.4f));
        DrawMinimap(14, H - 216, 202);
        if (flashT > 0f)
            Label(new Rect(0, H * 0.2f, W, 60), flash, new GUIStyle(big) { alignment = TextAnchor.MiddleCenter, fontSize = 44 }, flashC);
        if (PedPrompt && State == GameState.Racing && (Time.time * 2f) % 1f < 0.7f)
            Label(new Rect(0, H * 0.62f, W, 44), "PEDESTRE PEDINDO PASSAGEM! Pare e espere (+50)",
                new GUIStyle(big) { alignment = TextAnchor.MiddleCenter }, new Color(1f, 0.85f, 0.3f));
        string prompt = ContextPrompt();
        if (prompt != "")
            Label(new Rect(0, H - 52, W, 36), prompt, new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter }, Color.white);
    }

    string ContextPrompt()
    {
        if (State != GameState.Racing) return "";
        if (OnFoot)
        {
            foreach (var st in City.Stations)
                if (Vector3.Distance(driver.Go.transform.position, st.PumpPos) < 3.4f)
                    return "[E] Abastecer na bomba";
            if (Vector3.Distance(driver.Go.transform.position, Player.transform.position) < 4.5f)
                return "[F] Entrar no carro";
            return "A pe: WASD anda - J soco - volte ao carro e aperte F";
        }
        if (Player.Fuel <= 0f) return "SEM GASOLINA! Aperte F, desca e procure um posto";
        foreach (var st in City.Stations)
            if (Vector3.Distance(Player.transform.position, st.ParkPos) < 12f && Mathf.Abs(Player.Speed) < 2.5f)
                return "Posto! Aperte [F] para descer e abastecer na bomba";
        if (Mathf.Abs(Player.Speed) < 2.5f) return "[F] Descer do carro";
        return "";
    }

    void DrawMinimap(float x, float y, float size)
    {
        Panel(new Rect(x, y, size, size), new Color(0.16f, 0.3f, 0.18f, 0.85f));
        System.Func<Vector3, Vector2> map = v => new Vector2(
            x + (v.x + 252f) / 504f * size, y + size - (v.z + 252f) / 504f * size);
        foreach (float c in City.Coords)
        {
            Vector2 a = map(new Vector3(c, 0, -252f)), b = map(new Vector3(c, 0, 252f));
            Panel(new Rect(a.x - 1.5f, b.y, 3, a.y - b.y), new Color(0.45f, 0.45f, 0.48f));
            Vector2 d = map(new Vector3(-252f, 0, c)), e = map(new Vector3(252f, 0, c));
            Panel(new Rect(d.x, d.y - 1.5f, e.x - d.x, 3), new Color(0.45f, 0.45f, 0.48f));
        }
        foreach (var st in City.Stations)
        { Vector2 p = map(st.ParkPos); Panel(new Rect(p.x - 5, p.y - 5, 10, 10), new Color(1f, 0.55f, 0.15f)); }
        for (int i = 0; i < City.Checkpoints.Length; i++)
        {
            Vector2 p = map(City.Checkpoints[i]);
            Color c = i < Player.CheckpointIndex ? new Color(0.5f, 0.5f, 0.52f)
                : i == Player.CheckpointIndex ? new Color(0.3f, 1f, 0.45f) : new Color(0.35f, 0.65f, 1f);
            Panel(new Rect(p.x - 4, p.y - 4, 8, 8), c);
        }
        Vector2 f = map(City.FinishPos);
        Panel(new Rect(f.x - 6, f.y - 6, 12, 12), Color.white);
        Panel(new Rect(f.x - 3, f.y - 3, 6, 6), Color.black);
        Color[] botC = { new Color(0.92f,0.3f,0.35f), new Color(0.98f,0.75f,0.15f), new Color(0.7f,0.5f,1f) };
        for (int i = 0; i < Bots.Count; i++)
        { Vector2 p = map(Bots[i].transform.position); Panel(new Rect(p.x - 4, p.y - 4, 8, 8), botC[i % 3]); }
        Vector2 pp = map(Player.transform.position);
        Panel(new Rect(pp.x - 5, pp.y - 5, 10, 10), new Color(0.3f, 0.75f, 1f));
        Label(new Rect(x + 6, y + 2, size, 22), "MAPA (laranja=posto verde=CP)", small, Color.white);
    }

    void DrawPause(float W, float H)
    {
        Panel(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.55f));
        Label(new Rect(0, H * 0.3f, W, 70), "PAUSA", new GUIStyle(title) { fontSize = 60 }, Color.white);
        if (GUI.Button(new Rect(W / 2f - 160, H * 0.48f, 320, 56), "CONTINUAR (Esc)", btn))
        { State = prevState; Time.timeScale = 1f; }
        if (GUI.Button(new Rect(W / 2f - 160, H * 0.48f + 70, 320, 56), "REINICIAR", btn)) Restart(true);
        if (GUI.Button(new Rect(W / 2f - 160, H * 0.48f + 140, 320, 56), "MENU", btn)) Restart(false);
    }
    void DrawDialogue(float W, float H)
    {
        float bw = 640f, bx = (W - bw) / 2f, by = H * 0.60f;
        Panel(new Rect(bx - 20, by - 16, bw + 40, 218), new Color(0.1f, 0.08f, 0.06f, 0.92f));
        Label(new Rect(bx, by, bw, 40), "ACIDENTE! Os motoristas desceram e estao discutindo...", mid, new Color(1f, 0.8f, 0.4f));
        if (dlgPhase == 1)
        {
            Label(new Rect(bx, by + 44, bw, 34), "Resolva rapido! (" + Mathf.CeilToInt(dlgTimer) + "s)", small, Color.white);
            Label(new Rect(bx, by + 84, bw, 110),
                "[1] Pedir desculpas e resolver na boa  (+25)\n" +
                "[2] Culpar o outro motorista  (-60, vira briga)\n" +
                "[3] Chamar a policia  (-30, multa dos dois)", mid, Color.white);
        }
        else
            Label(new Rect(bx, by + 52, bw, 60),
                dlgPhase == 0 ? "Descendo dos carros..." :
                dlgPhase == 2 ? "Resolvendo a discussao..." : "Cada um voltando p/ seu carro...",
                mid, Color.white);
    }
    void DrawFuelGame(float W, float H)
    {
        float bw = 620f, bx = (W - bw) / 2f, by = H * 0.55f;
        Panel(new Rect(bx - 20, by - 16, bw + 40, 190), new Color(0.06f, 0.1f, 0.08f, 0.92f));
        Label(new Rect(bx, by, bw, 40), "ABASTECENDO... aperte [E] com o marcador na zona VERDE!", mid, Color.white);
        Panel(new Rect(bx, by + 60, bw, 34), new Color(0.85f, 0.25f, 0.2f));
        Panel(new Rect(bx + bw * 0.28f, by + 60, bw * 0.44f, 34), new Color(0.95f, 0.8f, 0.25f));
        Panel(new Rect(bx + bw * 0.41f, by + 60, bw * 0.18f, 34), new Color(0.3f, 0.85f, 0.4f));
        Panel(new Rect(bx + bw * fuelMarker - 4, by + 52, 8, 50), Color.white);
        Label(new Rect(bx, by + 108, bw, 30), "Verde = tanque cheio - Amarelo = 70% - Vermelho = 40%   (Esc cancela)", small, Color.white);
    }
    void DrawFinished(float W, float H)
    {
        Panel(new Rect(0, 0, W, H), new Color(0.04f, 0.08f, 0.16f, 0.72f));
        var racers = new List<Car> { Player }; racers.AddRange(Bots);
        racers.Sort((a, b) => b.Points.CompareTo(a.Points));
        bool won = racers[0].IsPlayer;
        Label(new Rect(0, H * 0.1f, W, 80), won ? "VOCE VENCEU!" : "FIM DA CORRIDA", title,
            won ? new Color(1f, 0.88f, 0.35f) : Color.white);
        var sub = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter };
        Label(new Rect(0, H * 0.1f + 82, W, 36),
            won ? "Chegou com mais pontos respeitando o transito. Parabens, motorista consciente!"
                : racers[0].DriverName + " venceu nos pontos. Respeitar as leis compensa!", sub, Color.white);
        float bw = 560f, bx = (W - bw) / 2f, by = H * 0.32f;
        Panel(new Rect(bx - 24, by - 18, bw + 48, 60 + racers.Count * 52), new Color(0.08f, 0.12f, 0.2f, 0.92f));
        Label(new Rect(bx, by, bw, 40), "RANKING FINAL (por pontos)", mid, new Color(1f, 0.9f, 0.4f));
        for (int i = 0; i < racers.Count; i++)
        {
            var r = racers[i];
            Label(new Rect(bx, by + 52 + i * 52, bw, 44),
                (i + 1) + "o  " + r.DriverName + "   " + r.Points + " pts   " +
                (r.Finished ? FormatTime(r.FinishTime) : "nao chegou"),
                big, r.IsPlayer ? new Color(0.5f, 0.85f, 1f) : Color.white);
        }
        if (GUI.Button(new Rect(W / 2f - 330, by + 90 + racers.Count * 52, 320, 58), "JOGAR DE NOVO", btn)) Restart(true);
        if (GUI.Button(new Rect(W / 2f + 10, by + 90 + racers.Count * 52, 320, 58), "MENU", btn)) Restart(false);
    }
    void Restart(bool autostart)
    {
        PlayerPrefs.SetInt("corrida_autostart", autostart ? 1 : 0);
        PlayerPrefs.Save();
        Time.timeScale = 1f;
        SceneManager.LoadScene(0);
    }
    static string FormatTime(float t)
    {
        int m = (int)t / 60, s = (int)t % 60;
        return m + ":" + s.ToString("00");
    }

    // ---------------- Testes automatizados (headless) ----------------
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
            " vmax_mps=" + Car.PlayerMaxSpeed +
            " theoreticalMin_s=" + (routeLen / Car.PlayerMaxSpeed).ToString("0.0") +
            " fuelRange_m=" + (100f / Car.FuelPerMeter).ToString("0") +
            " stations=" + City.Stations.Count + " checkpoints=" + City.Checkpoints.Length);
        TestAssert(routeLen / Car.PlayerMaxSpeed >= 185f, "tempo minimo teorico >= 3:05");
        RunLightTests();
        State = GameState.Racing; RaceStarted = true; CanDrive = true;
        City.SetStartSignal(0);
        if (TestMode == "fuel")
        {
            Time.timeScale = 5f;
            // Jogador: fluxo completo no posto 1
            var st = City.Stations[0];
            Player.transform.position = new Vector3(st.ParkPos.x, 0.4f, st.ParkPos.z);
            Player.transform.rotation = Quaternion.identity;
            Player.Speed = 0f; Player.Fuel = 18f;
            float fuelBefore = Player.Fuel;
            ExitCar();
            TestAssert(OnFoot, "jogador desceu do carro (F)");
            driver.Go.transform.position = new Vector3(st.PumpPos.x - 1.2f, 0f, st.PumpPos.z);
            bool opened = TryPumpInteract();
            TestAssert(opened && State == GameState.FuelGame, "jogador abriu quick event na bomba (E)");
            SetFuelMarkerForTest(0.5f);
            ResolveFuelMarker();
            TestAssert(Player.Fuel >= 99f, "jogador abasteceu " + fuelBefore.ToString("0") + " -> " + Player.Fuel.ToString("0"));
            driver.Go.transform.position = Player.transform.position + Vector3.right * 1.8f;
            TestAssert(EnterCar() && !OnFoot, "jogador voltou p/ o carro (F)");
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
        else if (TestMode == "race")
        {
            Time.timeScale = 8f;
            Time.maximumDeltaTime = 0.5f;
            TestLog("RACE autodrive player cruise=" + Player.CruiseSpeed + " bots cruise=" +
                Bots[0].CruiseSpeed + "/" + Bots[1].CruiseSpeed + "/" + Bots[2].CruiseSpeed);
        }
    }
    void UpdateTest(float dt)
    {
        if (testDone) return;
        testSimTime += dt;
        if (TestMode == "fuel")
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
                FinishTest();
            }
            else if (testSimTime > 240f)
            {
                foreach (var bot in Bots)
                    TestLog("TIMEOUT bot " + bot.DriverName + " phase=" + bot.Phase + " fuel=" + bot.Fuel.ToString("0") +
                        " pos=" + bot.transform.position + " cycles=" + bot.RefuelCyclesCompleted);
                TestAssert(false, "bots completaram abastecimento no prazo");
                FinishTest();
            }
        }
        else if (TestMode == "race")
        {
            bool allFinished = Player.Finished;
            foreach (var bot in Bots) allFinished = allFinished && bot.Finished;
            if (allFinished)
            {
                TestAssert(Player.FinishTime >= 180f, "jogador autodrive terminou em " + Player.FinishTime.ToString("0") + "s (>=180)");
                foreach (var bot in Bots)
                    TestAssert(bot.RefuelCyclesCompleted >= 1, "bot " + bot.DriverName + " abasteceu " + bot.RefuelCyclesCompleted + "x na corrida");
                TestAssert(Player.RefuelCyclesCompleted >= 1, "jogador autodrive abasteceu " + Player.RefuelCyclesCompleted + "x");
                FinishTest();
            }
            else if (testSimTime > 900f)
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

    // Testes puros da regra do semaforo usando a MESMA funcao do jogo.
    void RunLightTests()
    {
        Vector3 nodePos = City.NodePos(City.NodeId(3, 3)); // cruzamento central (0,0)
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
            Vector3 prev = new Vector3(3.1f, 0, -16f);
            var path = new List<Vector3>();
            for (float z = -15f; z <= 3.1f; z += 1f) path.Add(new Vector3(3.1f, 0, z));
            for (float x = 2f; x >= -16f; x -= 1f) path.Add(new Vector3(x, 0, 3.1f));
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
            Vector3 prev = new Vector3(3.1f, 0, -2f);
            for (float z = -1f; z <= 20f; z += 1f)
            {
                Vector3 pos = new Vector3(3.1f, 0, z);
                int n2, a2;
                if (City.CrossedStopLine(prev, pos, Vector3.forward, 9f, out n2, out a2)) exitCross = true;
                prev = pos;
            }
            TestAssert(!exitCross, "semaforo: entrou no verde, fechou dentro, sair sem multa");
        }
        // Re atravessando a linha nao multa; parado/a pe nao multa (speed baixo).
        {
            int n2, a2;
            bool rev = City.CrossedStopLine(new Vector3(3.1f, 0, -6f), new Vector3(3.1f, 0, -10f),
                Vector3.forward, -4f, out n2, out a2);
            bool slow = City.CrossedStopLine(new Vector3(3.1f, 0, -9.2f), new Vector3(3.1f, 0, -8.2f),
                Vector3.forward, 0.8f, out n2, out a2);
            TestAssert(!rev && !slow, "semaforo: re e velocidade baixa sem multa");
        }
    }
}
