using UnityEngine;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

public enum GameState { Menu, Countdown, Racing, Paused, Dialogue, FuelGame, Finished }

// Regras, pontuacao, HUD, GPS, eventos de gameplay e audio procedural.
public class Game : MonoBehaviour
{
    public static GameState State = GameState.Menu;
    public static Car Player;
    public static List<Car> AllCars = new List<Car>();
    public static List<Car> Bots = new List<Car>();
    public static bool OnFoot, RaceStarted, CanDrive, PedPrompt, AutoDrive;
    static string shotArg; static float shotTimer;
    static GameState prevState;
    Camera cam; int camMode;
    float raceTime, countdown, falseStartDone;
    bool falseStarted;
    List<string> feed = new List<string>(); List<float> feedT = new List<float>(); List<Color> feedC = new List<Color>();
    string flash = ""; float flashT; Color flashC = Color.white;
    float overTimer, speedFineCd, noParkTimer, noParkCd, crashImmunity;
    int lastRedKey = -1, lastStopKey = -1;
    bool fuelWarned, fuelEmptyWarned;
    List<Vector3> gpsRoute = new List<Vector3>(); float gpsTimer, gpsDist; Vector3 gpsNext;
    LineRenderer gpsLine;
    PersonRig driver; float punchTimer;
    // dialogo de acidente
    Car crashOther; PersonRig dlgA, dlgB; float dlgTimer;
    // abastecimento
    float fuelMarker, fuelDir = 1f; Station fuelStation;
    // ambulancia
    Car ambulance; PersonRig ambPed; int ambPhase; float ambTimer;
    // audio
    AudioSource engineSrc, sirenSrc, fxSrc;
    AudioClip beepClip, chimeClip, hornClip, crashClip, punchClip;
    GUIStyle title, big, mid, small, feedStyle, btn;
    Texture2D whiteTex, circleTex, arrowTex;
    float camYaw;

    void Awake()
    {
        State = GameState.Menu; OnFoot = false; RaceStarted = false; CanDrive = false; PedPrompt = false;
        AllCars.Clear(); Bots.Clear();
        AutoDrive = PlayerPrefs.GetInt("corrida_autodrive", 0) == 1;
        shotArg = null; shotTimer = 0f;
        var cmdArgs = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < cmdArgs.Length - 1; i++)
            if (cmdArgs[i] == "-corridaShot") shotArg = cmdArgs[i + 1];
        if (shotArg == "race") AutoDrive = true;
        City.Build();
        // Camera
        var camGo = new GameObject("Camera"); camGo.tag = "MainCamera";
        cam = camGo.AddComponent<Camera>();
        cam.backgroundColor = new Color(0.55f, 0.75f, 0.95f);
        cam.farClipPlane = 600f; cam.fieldOfView = 62f;
        camGo.AddComponent<AudioListener>();
        cam.transform.position = new Vector3(-120f, 45f, -120f);
        cam.transform.LookAt(Vector3.zero);
        // Jogador + bots na grade de largada
        Player = SpawnCar(new Vector3(-90.6f, 0.4f, -67f), 0f, new Color(0.15f, 0.55f, 0.95f), "Voce", true, false, false);
        string[] botNames = { "Marina", "Carlos", "Beatriz" };
        Color[] botColors = { new Color(0.92f, 0.3f, 0.35f), new Color(0.98f, 0.75f, 0.15f), new Color(0.55f, 0.35f, 0.9f) };
        Vector3[] grid = { new Vector3(-85.4f, 0.4f, -67f), new Vector3(-90.6f, 0.4f, -72.5f), new Vector3(-85.4f, 0.4f, -72.5f) };
        for (int i = 0; i < 3; i++)
        {
            var bot = SpawnCar(grid[i], 0f, botColors[i], botNames[i], false, true, false);
            bot.CruiseSpeed = 11.5f + i * 1.1f;
            bot.Compliance = 0.75f + i * 0.12f;
            var rnd = new System.Random(100 + i * 37);
            bot.Route = new List<Vector3> { new Vector3(-88f, 0, -44f) };
            bot.Route.AddRange(City.Route(new Vector3(-88f, 0, -44f), City.FinishPos, 60f, rnd));
            Bots.Add(bot);
        }
        Player.Route = new List<Vector3> { new Vector3(-88f, 0, -44f) };
        Player.Route.AddRange(City.Route(new Vector3(-88f, 0, -44f), City.FinishPos));
        // Trafego NPC circulando quarteiroes
        float[] bc = { -66f, -22f, 22f, 66f };
        Color[] tColors = { new Color(0.85f,0.85f,0.88f), new Color(0.3f,0.7f,0.45f), new Color(0.9f,0.5f,0.2f),
            new Color(0.4f,0.45f,0.55f), new Color(0.75f,0.25f,0.5f), new Color(0.2f,0.65f,0.75f) };
        int[,] loops = { {0,1}, {1,2}, {2,0}, {3,2}, {1,0}, {2,3} };
        for (int i = 0; i < 6; i++)
        {
            float cx = bc[loops[i, 0]], cz = bc[loops[i, 1]];
            var car = SpawnCar(new Vector3(cx - 22f + 3.1f, 0.4f, cz), 0f, tColors[i], "Transito", false, false, true);
            car.CruiseSpeed = 8f + (i % 3);
            car.Route = new List<Vector3> {
                new Vector3(cx-22f,0,cz-22f), new Vector3(cx-22f,0,cz+22f),
                new Vector3(cx+22f,0,cz+22f), new Vector3(cx+22f,0,cz-22f) };
            car.WpIndex = 1;
        }
        Peds.Build(City.Root);
        // Linha do GPS no chao
        var lineGo = new GameObject("GPSLinha");
        gpsLine = lineGo.AddComponent<LineRenderer>();
        gpsLine.material = U.Mat(new Color(0.2f, 0.85f, 1f), 0.7f);
        gpsLine.widthMultiplier = 0.55f; gpsLine.positionCount = 0;
        BuildAudio();
        City.SetStartSignal(2);
        if (PlayerPrefs.GetInt("corrida_autostart", 0) == 1 || shotArg == "race") StartRace();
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
        AddFeed("Prepare-se... espere o sinal verde!", Color.white);
        foreach (var e in City.EventNames) AddFeed("Evento: " + e, new Color(1f, 0.85f, 0.4f));
    }

    public static void AddScore(int delta, string reason)
    {
        var g = FindObjectOfType<Game>(); if (g == null) return;
        Player.Points += delta;
        g.AddFeed((delta >= 0 ? "+" : "") + delta + " " + reason, delta >= 0 ? new Color(0.45f, 1f, 0.55f) : new Color(1f, 0.45f, 0.4f));
        if (delta >= 0) g.Fx(g.chimeClip); else g.Fx(g.beepClip);
        if (delta <= -60) { g.flash = (delta) + "  " + reason; g.flashC = new Color(1f, 0.35f, 0.3f); g.flashT = 2.2f; }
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
    }
    void AddFeed(string txt, Color c)
    {
        feed.Add(txt); feedT.Add(6f); feedC.Add(c);
        while (feed.Count > 7) { feed.RemoveAt(0); feedT.RemoveAt(0); feedC.RemoveAt(0); }
    }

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
        g.crashImmunity = 6f;
        g.crashOther = other;
        Player.Frozen = true; other.Frozen = true;
        Vector3 mid = (Player.transform.position + other.transform.position) / 2f;
        g.dlgA = Peds.BuildPerson(City.Root, Player.transform.position + Player.transform.right * 1.6f,
            new Color(0.15f, 0.55f, 0.95f), new Color(0.2f, 0.2f, 0.35f), 0);
        g.dlgB = Peds.BuildPerson(City.Root, other.transform.position - other.transform.right * 1.6f,
            new Color(0.9f, 0.4f, 0.2f), new Color(0.3f, 0.3f, 0.3f), 0);
        g.dlgA.Go.transform.LookAt(new Vector3(mid.x, 0, mid.z));
        g.dlgB.Go.transform.LookAt(new Vector3(mid.x, 0, mid.z));
        g.dlgA.Waving = true; g.dlgB.Waving = true;
        g.dlgTimer = 9f;
        State = GameState.Dialogue;
    }
    void ResolveDialogue(int choice)
    {
        if (choice == 1) AddScore(25, "Pediu desculpas e resolveu na boa");
        else if (choice == 2) AddScore(-60, "Culpou o outro motorista (briga!)");
        else if (choice == 3) AddScore(-30, "Chamou a policia (multa dos dois)");
        else AddScore(-40, "Discussao sem acordo");
        if (dlgA != null) { dlgA.Gone = true; dlgA.Go.SetActive(false); }
        if (dlgB != null) { dlgB.Gone = true; dlgB.Go.SetActive(false); }
        Player.Frozen = false;
        if (crashOther != null) crashOther.Frozen = false;
        crashOther = null;
        State = GameState.Racing;
    }

    public static void OnRunOver(PersonRig rig)
    {
        var g = FindObjectOfType<Game>(); if (g == null || g.ambulance != null) return;
        AddScore(-200, "ATROPELOU um pedestre!");
        g.Fx(g.crashClip);
        Player.Frozen = true; Player.Speed = 0f;
        g.ambPed = rig; g.ambPhase = 0; g.ambTimer = 0f;
        int node = City.NearestNode(Player.transform.position);
        Vector3 spawn = City.NodePos(node) + new Vector3(30f, 0.4f, 30f);
        spawn.x = Mathf.Clamp(spawn.x, -88f, 88f); spawn.z = Mathf.Clamp(spawn.z, -88f, 88f);
        g.ambulance = g.SpawnCar(spawn, 0f, Color.white, "Ambulancia", false, false, false, true);
        g.ambulance.AmbTarget = rig.Go.transform.position + new Vector3(3.5f, 0, 0);
        g.AddFeed("Ambulancia a caminho... aguarde o atendimento", new Color(1f, 0.6f, 0.5f));
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (shotArg != null)
        {
            shotTimer += dt;
            float wait = shotArg == "race" ? 13f : 3f;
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
        // Audio do motor
        if (engineSrc != null)
        {
            bool driving = (State == GameState.Racing || State == GameState.Countdown) && !OnFoot;
            engineSrc.volume = Mathf.Lerp(engineSrc.volume, driving ? 0.16f + Player.Kmh / 500f : 0f, dt * 4f);
            engineSrc.pitch = 0.75f + Player.Kmh / 55f;
        }
        if (sirenSrc != null) sirenSrc.volume = ambulance != null ? 0.22f : 0f;

        if (State == GameState.Menu)
        {
            float a = Time.time * 0.05f;
            cam.transform.position = new Vector3(Mathf.Cos(a) * 135f, 52f, Mathf.Sin(a) * 135f);
            cam.transform.LookAt(new Vector3(0f,4f,0f));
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
        if (State == GameState.Dialogue)
        {
            dlgTimer -= dt;
            if (Input.GetKeyDown(KeyCode.Alpha1)) ResolveDialogue(1);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) ResolveDialogue(2);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) ResolveDialogue(3);
            else if (dlgTimer <= 0f) ResolveDialogue(0);
        }
        if (State == GameState.FuelGame)
        {
            fuelMarker += fuelDir * dt * 1.15f;
            if (fuelMarker > 1f) { fuelMarker = 1f; fuelDir = -1f; }
            if (fuelMarker < 0f) { fuelMarker = 0f; fuelDir = 1f; }
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space))
            {
                float d = Mathf.Abs(fuelMarker - 0.5f);
                if (d < 0.09f) { Player.Fuel = 100f; AddFeed("Tanque cheio! Abastecimento perfeito", new Color(0.45f, 1f, 0.55f)); Fx(chimeClip); }
                else if (d < 0.22f) { Player.Fuel = Mathf.Max(Player.Fuel, 70f); AddFeed("Abasteceu 70% do tanque", Color.white); }
                else { Player.Fuel = Mathf.Max(Player.Fuel, 40f); AddFeed("Derramou um pouco... so 40% (tente de novo)", new Color(1f, 0.8f, 0.4f)); }
                State = GameState.Racing;
            }
        }

        if (RaceStarted && State != GameState.Finished) raceTime += dt;
        crashImmunity -= dt; speedFineCd -= dt; noParkCd -= dt;

        HandleOnFoot(dt);
        if (State == GameState.Racing || State == GameState.Dialogue || State == GameState.FuelGame)
        {
            Peds.Tick(dt);
            Rules(dt);
            UpdateGPS(dt);
            UpdateAmbulance(dt);
            CheckFinishes();
        }
        if (Input.GetKeyDown(KeyCode.C)) camMode = (camMode + 1) % 3;
        if (Input.GetKeyDown(KeyCode.H) && !OnFoot)
        {
            Fx(hornClip);
            foreach (var r in Peds.Rigs)
                if (!r.Gone && !r.Fallen && Vector3.Distance(r.Go.transform.position, Player.transform.position) < 9f)
                { r.Fleeing = true; r.FleeTimer = 2f; r.FleeDir = (r.Go.transform.position - Player.transform.position).normalized; }
        }
        UpdateCamera(dt);
    }

    void Rules(float dt)
    {
        if (!RaceStarted) return;
        Vector3 p = Player.transform.position;
        int limit = City.SpeedLimitAt(p);
        // Excesso de velocidade: limite + 20% por ~1s = multa
        if (!OnFoot && Player.Kmh > limit * 1.2f) overTimer += dt; else overTimer = Mathf.Max(0f, overTimer - dt * 2f);
        if (overTimer > 1f && speedFineCd <= 0f)
        {
            AddScore(-60, "Multa por excesso de velocidade (" + Mathf.RoundToInt(Player.Kmh) + " km/h, limite " + limit + ")");
            speedFineCd = 7f; overTimer = 0f;
        }
        // Semaforo
        int node = City.NearestNode(p);
        Vector3 nodePos = City.NodePos(node);
        float distNode = Vector3.Distance(new Vector3(p.x, 0, p.z), nodePos);
        bool ns = Mathf.Abs(Player.Forward.z) > Mathf.Abs(Player.Forward.x);
        int light = City.LightState(node, ns);
        int key = node * 100000 + (int)(Time.time / 16f) * 2 + (ns ? 1 : 0);
        if (!OnFoot && distNode < 6.5f && light == 2 && Player.Speed > 3.5f && lastRedKey != key)
        { lastRedKey = key; AddScore(-80, "Furou o sinal vermelho"); }
        Vector3 toNode = (nodePos - p); toNode.y = 0;
        if (!OnFoot && distNode > 8f && distNode < 17f && light == 2 && Mathf.Abs(Player.Speed) < 0.6f &&
            toNode.magnitude > 0.1f && Vector3.Dot(Player.Forward, toNode.normalized) > 0.55f && lastStopKey != key)
        { lastStopKey = key; AddScore(30, "Parou no sinal vermelho"); }
        // Estacionar em lugar proibido
        bool inNoPark = false;
        foreach (var z in City.NoPark)
            if (Mathf.Abs(p.x - z.Center.x) < z.Size.x / 2f + 1f && Mathf.Abs(p.z - z.Center.z) < z.Size.z / 2f + 1f) inNoPark = true;
        if (inNoPark && Mathf.Abs(Player.Speed) < 0.4f) noParkTimer += dt; else noParkTimer = 0f;
        if (noParkTimer > 3f && noParkCd <= 0f)
        { AddScore(-50, "Multa: estacionou em lugar proibido"); noParkCd = 10f; noParkTimer = 0f; }
        // Gasolina
        if (!fuelWarned && Player.Fuel < 28f) { fuelWarned = true; AddFeed("Gasolina acabando! Procure um POSTO (marcado no minimapa)", new Color(1f, 0.75f, 0.35f)); Fx(beepClip); }
        if (!fuelEmptyWarned && Player.Fuel <= 0f) { fuelEmptyWarned = true; AddFeed("SEM GASOLINA! Desca (F) e va a um posto... ou empurre a sorte", new Color(1f, 0.4f, 0.35f)); }
        if (Player.Fuel > 50f) { fuelWarned = false; fuelEmptyWarned = false; }
    }

    void CheckFinishes()
    {
        foreach (var bot in Bots)
            if (!bot.Finished && Vector3.Distance(bot.transform.position, City.FinishPos) < 7.5f)
            {
                bot.Finished = true; bot.FinishTime = raceTime;
                int bonus = 200 + Mathf.Max(0, 120 - (int)raceTime);
                bot.Points += bonus;
                AddFeed(bot.DriverName + " chegou! (+" + bonus + ")", new Color(0.85f, 0.9f, 1f));
            }
        if (!Player.Finished && Vector3.Distance(Player.transform.position, City.FinishPos) < 7.5f)
        {
            Player.Finished = true; Player.FinishTime = raceTime;
            int bonus = 200 + Mathf.Max(0, 120 - (int)raceTime);
            Player.Points += bonus;
            AddFeed("Voce chegou! (+" + bonus + ")", new Color(0.45f, 1f, 0.55f));
            State = GameState.Finished;
            Fx(chimeClip);
        }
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
            ambulance.AmbTarget = new Vector3(Mathf.Clamp(Player.transform.position.x + 70f, -88f, 88f), 0,
                Mathf.Clamp(Player.transform.position.z - 70f, -88f, 88f));
            Player.Frozen = false;
            AddFeed("Ambulancia levou o pedestre. Siga com cuidado!", Color.white);
        }
        else if (ambPhase == 2 && (ambulance.AmbArrived || ambTimer > 12f))
        {
            AllCars.Remove(ambulance); Destroy(ambulance.gameObject); ambulance = null;
        }
    }

    void HandleOnFoot(float dt)
    {
        if (State != GameState.Racing) return;
        if (Input.GetKeyDown(KeyCode.F))
        {
            if (!OnFoot && Mathf.Abs(Player.Speed) < 2.5f)
            {
                OnFoot = true;
                Vector3 side = Player.transform.position + Player.transform.right * 1.8f;
                if (driver == null)
                    driver = Peds.BuildPerson(City.Root, side, new Color(0.15f, 0.55f, 0.95f), new Color(0.2f, 0.2f, 0.35f), Player.transform.eulerAngles.y);
                driver.Go.SetActive(true); driver.Gone = false; driver.Fallen = false;
                driver.Go.transform.position = new Vector3(side.x, 0f, side.z);
                driver.Go.transform.rotation = Player.transform.rotation;
                AddFeed("A pe: WASD anda, J/clique soco, F volta ao carro, E interage", Color.white);
            }
            else if (OnFoot && Vector3.Distance(driver.Go.transform.position, Player.transform.position) < 4f)
            {
                OnFoot = false; driver.Go.SetActive(false);
            }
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
                Mathf.Clamp(driver.Go.transform.position.x, -108f, 108f), 0f,
                Mathf.Clamp(driver.Go.transform.position.z, -108f, 108f));
            driver.Go.transform.rotation = Quaternion.Slerp(driver.Go.transform.rotation,
                Quaternion.Euler(0, Mathf.Atan2(world.x, world.z) * Mathf.Rad2Deg, 0), dt * 10f);
        }
        // Animacao simples do personagem do jogador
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
        // Interagir com a bomba
        if (Input.GetKeyDown(KeyCode.E))
        {
            foreach (var st in City.Stations)
                if (Vector3.Distance(driver.Go.transform.position, st.PumpPos) < 3.2f)
                {
                    if (Vector3.Distance(Player.transform.position, st.ParkPos) < 11f)
                    { fuelStation = st; fuelMarker = 0f; fuelDir = 1f; State = GameState.FuelGame; }
                    else AddFeed("Estacione o carro na vaga amarela do posto primeiro", new Color(1f, 0.8f, 0.4f));
                }
        }
    }

    void UpdateGPS(float dt)
    {
        gpsTimer -= dt;
        if (gpsTimer <= 0f)
        {
            gpsTimer = 0.6f;
            gpsRoute = City.Route(Player.transform.position, City.FinishPos);
            // Remove no atras do jogador
            while (gpsRoute.Count > 2)
            {
                Vector3 to = gpsRoute[0] - Player.transform.position; to.y = 0;
                if (to.magnitude < 7f || Vector3.Dot(Player.Forward, to.normalized) < -0.25f) gpsRoute.RemoveAt(0);
                else break;
            }
            gpsDist = City.RouteLength(gpsRoute, Player.transform.position);
            gpsNext = gpsRoute.Count > 0 ? gpsRoute[0] : City.FinishPos;
            var pts = new List<Vector3> { Player.transform.position + Vector3.up * 0.18f };
            foreach (var v in gpsRoute) pts.Add(v + Vector3.up * 0.18f);
            gpsLine.positionCount = pts.Count;
            gpsLine.SetPositions(pts.ToArray());
        }
    }

    void UpdateCamera(float dt)
    {
        Transform target = OnFoot && driver != null ? driver.Go.transform : Player.transform;
        Vector3 desired; Vector3 look;
        if (camMode == 2 && !OnFoot)
        {
            desired = target.position + Vector3.up * 55f;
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
        Label(new Rect(0, H * 0.06f, W, 80), "CORRIDA DE TRANSITO", title, Color.white);
        var sub = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter };
        Label(new Rect(0, H * 0.06f + 78, W, 40), "SIMULADOR  -  nao vence quem chega primeiro: vence quem chega com MAIS PONTOS!", sub, new Color(1f, 0.85f, 0.35f));
        float bw = 560f, bx = (W - bw) / 2f, by = H * 0.30f;
        Panel(new Rect(bx - 24, by - 18, bw + 48, 330), new Color(0.08f, 0.12f, 0.2f, 0.88f));
        string how =
            "COMO JOGAR\n" +
            "W/setas acelera - S freia/re - A/D vira - Espaco freio de mao\n" +
            "H buzina - C camera - F desce/sobe do carro - E interage\n" +
            "A pe: WASD anda, J/clique da soco (perde pontos!)\n\n" +
            "REGRAS: comece com 1000 pontos. Pare no vermelho (+30),\n" +
            "de passagem ao pedestre (+50) e chegue (+200 + bonus).\n" +
            "Multas: velocidade acima do limite+20% (-60), furar\n" +
            "vermelho (-80), acidente (-70), atropelar (-200).\n" +
            "A gasolina dura ~metade do caminho: pare num POSTO,\n" +
            "desca (F), va a bomba e aperte E. Siga a linha azul do GPS!";
        Label(new Rect(bx, by, bw, 320), how, small, Color.white);
        if (GUI.Button(new Rect(W / 2f - 170, by + 345, 340, 62), "COMECAR A CORRIDA", btn)) StartRace();
        Label(new Rect(0, by + 420, W, 30), "Eventos de hoje: " + string.Join("  |  ", City.EventNames.ToArray()), sub, new Color(0.85f, 0.9f, 1f));
    }

    void DrawHUD(float W, float H)
    {
        // Pontos + feed (canto superior esquerdo)
        Panel(new Rect(14, 14, 430, 54 + feed.Count * 26), new Color(0, 0, 0, 0.45f));
        Label(new Rect(26, 20, 410, 44), "PONTOS: " + Player.Points, big, new Color(1f, 0.9f, 0.4f));
        for (int i = 0; i < feed.Count; i++)
            Label(new Rect(26, 66 + i * 26, 560, 26), feed[i], feedStyle, feedC[i]);
        // Ranking ao vivo (superior direito)
        var racers = new List<Car> { Player }; racers.AddRange(Bots);
        racers.Sort((a, b) => b.Points.CompareTo(a.Points));
        Panel(new Rect(W - 284, 14, 270, 44 + racers.Count * 28), new Color(0, 0, 0, 0.45f));
        Label(new Rect(W - 270, 20, 250, 32), "RANKING  " + FormatTime(raceTime), mid, Color.white);
        for (int i = 0; i < racers.Count; i++)
        {
            var r = racers[i];
            Label(new Rect(W - 270, 54 + i * 28, 256, 28),
                (i + 1) + ". " + r.DriverName + "  " + r.Points + (r.Finished ? "  CHEGOU" : ""),
                mid, r.IsPlayer ? new Color(0.5f, 0.85f, 1f) : Color.white);
        }
        // GPS: seta + distancia (topo centro)
        Vector3 toNext = gpsNext - Player.transform.position; toNext.y = 0;
        float ang = Mathf.Atan2(toNext.x, toNext.z) * Mathf.Rad2Deg - camYaw;
        var arrowRect = new Rect(W / 2f - 34, 16, 68, 68);
        Panel(new Rect(W / 2f - 95, 10, 190, 104), new Color(0, 0, 0, 0.45f));
        var pivot = new Vector2(W / 2f, 50);
        GUIUtility.RotateAroundPivot(ang, pivot);
        GUI.DrawTexture(arrowRect, arrowTex);
        GUIUtility.RotateAroundPivot(-ang, pivot);
        var center = new GUIStyle(mid) { alignment = TextAnchor.MiddleCenter };
        Label(new Rect(W / 2f - 95, 84, 190, 28), "GPS " + Mathf.RoundToInt(gpsDist) + " m", center, new Color(0.5f, 0.9f, 1f));
        // Velocimetro + limite + gasolina (inferior direito)
        int limit = City.SpeedLimitAt(Player.transform.position);
        Panel(new Rect(W - 300, H - 168, 286, 154), new Color(0, 0, 0, 0.5f));
        bool speeding = Player.Kmh > limit * 1.2f;
        Label(new Rect(W - 286, H - 162, 190, 64), Mathf.RoundToInt(Player.Kmh) + "", new GUIStyle(big) { fontSize = 58 },
            speeding ? new Color(1f, 0.35f, 0.3f) : Color.white);
        Label(new Rect(W - 160, H - 118, 90, 30), "km/h", mid, Color.white);
        GUI.DrawTexture(new Rect(W - 92, H - 162, 72, 72), circleTex);
        Label(new Rect(W - 92, H - 144, 72, 40), limit.ToString(),
            new GUIStyle(big) { alignment = TextAnchor.MiddleCenter }, Color.black);
        Label(new Rect(W - 286, H - 88, 120, 26), "GASOLINA", mid, Player.Fuel < 28f ? new Color(1f, 0.5f, 0.35f) : Color.white);
        Panel(new Rect(W - 286, H - 58, 258, 20), new Color(0.25f, 0.25f, 0.28f, 0.9f));
        Panel(new Rect(W - 286, H - 58, 258 * Player.Fuel / 100f, 20),
            Player.Fuel < 28f ? new Color(0.95f, 0.3f, 0.2f) : new Color(0.35f, 0.85f, 0.4f));
        // Minimapa (inferior esquerdo)
        DrawMinimap(14, H - 196, 182);
        // Avisos centrais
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
                if (Vector3.Distance(driver.Go.transform.position, st.PumpPos) < 3.2f)
                    return "[E] Abastecer na bomba";
            if (Vector3.Distance(driver.Go.transform.position, Player.transform.position) < 4f)
                return "[F] Entrar no carro";
            return "A pe: WASD anda - J soco - volte ao carro e aperte F";
        }
        if (Player.Fuel <= 0f) return "SEM GASOLINA! Aperte F, desca e procure um posto";
        foreach (var st in City.Stations)
            if (Vector3.Distance(Player.transform.position, st.ParkPos) < 11f && Mathf.Abs(Player.Speed) < 2.5f)
                return "Posto! Aperte [F] para descer e abastecer na bomba";
        if (Mathf.Abs(Player.Speed) < 2.5f) return "[F] Descer do carro";
        return "";
    }

    void DrawMinimap(float x, float y, float size)
    {
        Panel(new Rect(x, y, size, size), new Color(0.16f, 0.3f, 0.18f, 0.85f));
        System.Func<Vector3, Vector2> map = v => new Vector2(
            x + (v.x + 110f) / 220f * size, y + size - (v.z + 110f) / 220f * size);
        foreach (float c in City.Coords)
        {
            Vector2 a = map(new Vector3(c, 0, -110f)), b = map(new Vector3(c, 0, 110f));
            Panel(new Rect(a.x - 2, b.y, 4, a.y - b.y), new Color(0.45f, 0.45f, 0.48f));
            Vector2 d = map(new Vector3(-110f, 0, c)), e = map(new Vector3(110f, 0, c));
            Panel(new Rect(d.x, d.y - 2, e.x - d.x, 4), new Color(0.45f, 0.45f, 0.48f));
        }
        foreach (var st in City.Stations)
        { Vector2 p = map(st.ParkPos); Panel(new Rect(p.x - 5, p.y - 5, 10, 10), new Color(1f, 0.55f, 0.15f)); }
        Vector2 f = map(City.FinishPos);
        Panel(new Rect(f.x - 6, f.y - 6, 12, 12), Color.white);
        Panel(new Rect(f.x - 3, f.y - 3, 6, 6), Color.black);
        Color[] botC = { new Color(0.92f,0.3f,0.35f), new Color(0.98f,0.75f,0.15f), new Color(0.7f,0.5f,1f) };
        for (int i = 0; i < Bots.Count; i++)
        { Vector2 p = map(Bots[i].transform.position); Panel(new Rect(p.x - 4, p.y - 4, 8, 8), botC[i % 3]); }
        Vector2 pp = map(Player.transform.position);
        Panel(new Rect(pp.x - 5, pp.y - 5, 10, 10), new Color(0.3f, 0.75f, 1f));
        Label(new Rect(x + 6, y + 2, size, 22), "MAPA  (laranja=posto)", small, Color.white);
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
        float bw = 640f, bx = (W - bw) / 2f, by = H * 0.52f;
        Panel(new Rect(bx - 20, by - 16, bw + 40, 250), new Color(0.1f, 0.08f, 0.06f, 0.92f));
        Label(new Rect(bx, by, bw, 40), "ACIDENTE! Os motoristas desceram e estao discutindo...", mid, new Color(1f, 0.8f, 0.4f));
        Label(new Rect(bx, by + 48, bw, 34), "\"Olha o que voce fez com meu carro!\"  (" + Mathf.CeilToInt(dlgTimer) + "s)", small, Color.white);
        Label(new Rect(bx, by + 92, bw, 110),
            "[1] Pedir desculpas e resolver na boa  (+25)\n" +
            "[2] Culpar o outro motorista  (-60, vira briga)\n" +
            "[3] Chamar a policia  (-30, multa dos dois)", mid, Color.white);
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
        float bw = 520f, bx = (W - bw) / 2f, by = H * 0.32f;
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
}
