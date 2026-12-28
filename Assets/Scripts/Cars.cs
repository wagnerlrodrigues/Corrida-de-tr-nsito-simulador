using UnityEngine;
using System.Collections.Generic;

// Carros: jogador (arcade), 3 bots rivais, trafego NPC e ambulancia.
// TODOS os corredores (jogador + bots) consomem gasolina na mesma regra e
// abastecem de verdade: desvia p/ o posto, estaciona, motorista desce,
// anda ate a bomba, abastece, volta ao carro e retoma o circuito.
public enum FuelPhase { None, ToStation, Parking, DriverOut, Refueling, DriverBack, Exiting }

public class Car : MonoBehaviour
{
    public const float PlayerMaxSpeed = 20.5f;      // 74 km/h
    public const float FuelPerMeter = 0.034f;       // tanque 100 = ~2.941 m (~55% da rota V4 c/ desvios)
    public string DriverName = "Voce";
    public Color DriverColor = Color.blue;
    public bool IsPlayer, IsBot, IsTraffic, IsAmbulance;
    public int Points = 1000;
    public int Gains, Fines; // extrato: total ganho x total de multas
    public float Speed;
    public float Fuel = 100f;
    public bool Finished; public float FinishTime;
    public bool Frozen;
    public float SteerVisual;
    public List<Vector3> Route = new List<Vector3>();
    public int WpIndex;
    public int CheckpointIndex;                     // proximo checkpoint (8 = chegada)
    public float CruiseSpeed = 12f;
    public float Compliance = 0.85f;
    public Vector3 AmbTarget; public bool AmbArrived; public bool AmbDeparting;
    Renderer ambLightR, ambLightB;
    // Abastecimento
    public FuelPhase Phase = FuelPhase.None;
    public Station FuelStation;
    public PersonRig DriverRig;
    public int RefuelCyclesCompleted;
    public float FuelBeforeRefuel;
    float phaseTimer; Vector3 parkFrom; float parkYawFrom; float fuelCheckTimer;
    float stuckTimer; float laneFlipTimer;
    Rigidbody rb;
    List<Transform> wheels = new List<Transform>();
    List<Transform> frontPivots = new List<Transform>();
    Vector3 prevPos;
    float crashCooldown;
    System.Random rnd;
    HashSet<int> lightObeyDecided = new HashSet<int>();
    HashSet<int> lightObeyYes = new HashSet<int>();
    HashSet<int> lightStopScored = new HashSet<int>();
    int lastNodeScored = -1;

    public float Kmh { get { return Mathf.Abs(Speed) * 3.6f; } }
    public Vector3 Forward { get { return transform.forward; } }
    public bool IsRacer { get { return IsPlayer || IsBot; } }

    public void Init(bool player, bool bot, bool traffic, string name, Color color, bool ambulance = false)
    {
        IsPlayer = player; IsBot = bot; IsTraffic = traffic; IsAmbulance = ambulance;
        DriverName = name; DriverColor = color;
        rnd = new System.Random(name.GetHashCode() & 0x7fffffff);
        var visual = BuildCarVisual(transform, color, player || ambulance);
        foreach (var t in visual.GetComponentsInChildren<Transform>())
        {
            if (t.name.StartsWith("Roda")) wheels.Add(t);
            if (t.name.StartsWith("PivoD")) frontPivots.Add(t);
        }
        rb = gameObject.AddComponent<Rigidbody>();
        rb.mass = 900f; rb.drag = 0.1f; rb.angularDrag = 4f;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var col = gameObject.AddComponent<BoxCollider>();
        col.size = new Vector3(1.9f, 1.1f, 4.3f); col.center = new Vector3(0, 0.65f, 0);
        prevPos = transform.position;
        if (ambulance)
        {
            U.Box(transform, "Cruz1", new Vector3(0, 1.45f, -0.2f), new Vector3(0.9f, 0.12f, 0.3f), new Color(0.9f, 0.1f, 0.1f), false, 0.3f);
            U.Box(transform, "Cruz2", new Vector3(0, 1.45f, -0.2f), new Vector3(0.3f, 0.12f, 0.9f), new Color(0.9f, 0.1f, 0.1f), false, 0.3f);
            var slR = U.Box(transform, "SireneVermelha", new Vector3(-0.32f, 1.62f, 0.7f), new Vector3(0.55f, 0.22f, 0.4f), new Color(1f, 0.15f, 0.12f), false);
            slR.GetComponent<Renderer>().sharedMaterial = U.UniqueMat(new Color(1f, 0.15f, 0.12f));
            ambLightR = slR.GetComponent<Renderer>();
            var slB = U.Box(transform, "SireneAzul", new Vector3(0.32f, 1.62f, 0.7f), new Vector3(0.55f, 0.22f, 0.4f), new Color(0.2f, 0.4f, 1f), false);
            slB.GetComponent<Renderer>().sharedMaterial = U.UniqueMat(new Color(0.2f, 0.4f, 1f));
            ambLightB = slB.GetComponent<Renderer>();
            U.Text(transform, "AMBULANCIA", new Vector3(0.98f, 0.95f, -0.2f), 0.05f, new Color(0.85f, 0.1f, 0.1f), Quaternion.Euler(0, 90, 0));
        }
    }

    public static GameObject BuildCarVisual(Transform parent, Color color, bool sporty)
    {
        var g = new GameObject("CarroVisual"); g.transform.SetParent(parent, false);
        var dark = new Color(0.12f, 0.13f, 0.16f);
        U.Box(g.transform, "Corpo", new Vector3(0, 0.55f, 0), new Vector3(1.85f, 0.62f, 4.25f), color, false);
        U.Box(g.transform, "Capo", new Vector3(0, 0.78f, 1.55f), new Vector3(1.7f, 0.3f, 1.1f), color, false);
        U.Box(g.transform, "Cabine", new Vector3(0, 1.12f, -0.25f), new Vector3(1.6f, 0.62f, 2.0f), new Color(0.16f, 0.24f, 0.34f), false, 0.15f);
        U.Box(g.transform, "Teto", new Vector3(0, 1.46f, -0.3f), new Vector3(1.5f, 0.12f, 1.7f), color, false);
        U.Box(g.transform, "Faixa", new Vector3(0, 0.88f, 0.4f), new Vector3(0.5f, 0.06f, 3.4f), Color.white, false);
        U.Box(g.transform, "ParaChoqueD", new Vector3(0, 0.38f, 2.18f), new Vector3(1.9f, 0.35f, 0.18f), dark, false);
        U.Box(g.transform, "ParaChoqueT", new Vector3(0, 0.38f, -2.18f), new Vector3(1.9f, 0.35f, 0.18f), dark, false);
        foreach (float sx in new[] { -0.62f, 0.62f })
        {
            U.Sph(g.transform, "Farol", new Vector3(sx, 0.72f, 2.14f), 0.17f, new Color(1f, 0.95f, 0.7f), 1.4f);
            U.Box(g.transform, "Lanterna", new Vector3(sx, 0.72f, -2.15f), new Vector3(0.42f, 0.18f, 0.08f), new Color(0.9f, 0.12f, 0.12f), false, 0.9f);
            U.Box(g.transform, "Espelho", new Vector3(sx * 1.62f, 1.12f, 0.62f), new Vector3(0.28f, 0.2f, 0.1f), color, false);
        }
        if (sporty)
        {
            U.Box(g.transform, "Aerofolio", new Vector3(0, 1.18f, -2.05f), new Vector3(1.8f, 0.1f, 0.45f), dark, false);
            foreach (float sx in new[] { -0.7f, 0.7f })
                U.Box(g.transform, "SuporteAero", new Vector3(sx, 0.95f, -2.05f), new Vector3(0.1f, 0.45f, 0.1f), dark, false);
        }
        foreach (float sx in new[] { -0.92f, 0.92f }) foreach (float sz in new[] { 1.42f, -1.42f })
        {
            var pivot = new GameObject(sz > 0 ? "PivoD" : "PivoT").transform;
            pivot.SetParent(g.transform, false); pivot.localPosition = new Vector3(sx, 0.37f, sz);
            var wheel = U.Cyl(pivot, "Roda", Vector3.zero, 0.37f, 0.3f, new Color(0.08f, 0.08f, 0.09f), false);
            wheel.transform.rotation = Quaternion.Euler(0, 0, 90f);
            var hub = U.Cyl(pivot, "Calota", new Vector3(sx > 0 ? 0.16f : -0.16f, 0, 0), 0.18f, 0.05f, new Color(0.85f, 0.86f, 0.9f), false);
            hub.transform.rotation = Quaternion.Euler(0, 0, 90f);
        }
        return g;
    }

    // Rota do circuito a partir da posicao atual, passando pelos checkpoints
    // restantes, com bonus de novidade (evita repetir ruas entre trechos) e
    // fuga de congestionamento. Bots usam jitter p/ variar entre si.
    public void BuildCircuitRoute(float jitter = 0f)
    {
        Route = new List<Vector3>();
        Vector3 from = transform.position;
        var used = new HashSet<string>();
        for (int i = CheckpointIndex; i < City.Checkpoints.Length; i++)
        {
            var leg = City.Route(from, City.Checkpoints[i], jitter, rnd, used);
            City.AddPathEdges(leg, used);
            Route.AddRange(leg);
            from = City.Checkpoints[i];
        }
        var last = City.Route(from, City.FinishPos, jitter, rnd, used);
        Route.AddRange(last);
        PruneBehindWaypoints();
        WpIndex = 0;
    }
    void PruneBehindWaypoints()
    {
        while (Route.Count > 1 &&
               Vector3.Dot(Route[0] - transform.position, Forward) < -2f &&
               Vector3.Dot(Route[1] - transform.position, Forward) > 0f)
            Route.RemoveAt(0);
    }
    public float RemainingDistance()
    {
        Vector3 target = CheckpointIndex < City.Checkpoints.Length
            ? City.Checkpoints[CheckpointIndex] : City.FinishPos;
        return City.Manhattan(transform.position, target) + City.RemainingFromCheckpoint(CheckpointIndex);
    }

    void FixedUpdate()
    {
        if (rb == null) return;
        crashCooldown -= Time.fixedDeltaTime;
        float dt = Time.fixedDeltaTime;
        bool raceRunning = Game.State == GameState.Racing || Game.State == GameState.Dialogue || Game.State == GameState.FuelGame;
        if (Frozen || Game.State == GameState.Menu || Game.State == GameState.Paused ||
            (Game.State == GameState.Finished && Game.TestMode == null) ||
            (Game.State == GameState.Countdown && !IsPlayer))
        {
            Speed = Mathf.MoveTowards(Speed, 0f, 18f * dt);
        }
        else if (IsPlayer && Game.AutoDrive && Game.RaceStarted) DriveAI(dt);
        else if (IsPlayer) DrivePlayer(dt);
        else if (IsAmbulance) DriveAmbulance(dt);
        else if (raceRunning || Game.State == GameState.Countdown) DriveAI(dt);
        else Speed = Mathf.MoveTowards(Speed, 0f, 18f * dt);

        Vector3 v = transform.forward * Speed;
        rb.velocity = new Vector3(v.x, rb.velocity.y, v.z);
        rb.angularVelocity = Vector3.zero;
        if (transform.position.y < -2f) { transform.position = new Vector3(transform.position.x, 1f, transform.position.z); Speed = 0f; }
        foreach (var w in wheels) w.Rotate(Vector3.right, Speed * dt * 140f, Space.Self);
        foreach (var p in frontPivots) p.localRotation = Quaternion.Euler(0, SteerVisual * 28f, 0);

        // Bot que fura o vermelho da PROPRIA aproximacao perde pontos (regra real, nao sorteio)
        if (IsBot && Game.RaceStarted && Phase == FuelPhase.None)
        {
            int node, approach;
            if (City.CrossedStopLine(prevPos, transform.position, Forward, Speed, out node, out approach) &&
                City.LightStateForApproach(node, approach) == 2)
                Game.BotScore(this, -50, "furou o sinal vermelho");
        }
        prevPos = transform.position;
    }

    void DrivePlayer(float dt)
    {
        bool canDrive = Game.CanDrive && !Game.OnFoot;
        float throttle = 0f, steer = 0f;
        if (canDrive)
        {
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) throttle = 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) throttle = -1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) steer = -1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) steer = 1f;
            // Controle: analogico esquerdo vira, RT acelera, LT freia/re (analogico)
            float padSteer = Pad.Steer;
            if (Mathf.Abs(padSteer) > 0.02f) steer = padSteer;
            float padGas, padBrake;
            Pad.Pedals(out padGas, out padBrake);
            if (padGas > 0.02f) throttle = Mathf.Max(throttle, padGas);
            if (padBrake > 0.02f) throttle = -padBrake;
        }
        SteerVisual = Mathf.Lerp(SteerVisual, steer, dt * 8f);
        bool handbrake = canDrive && (Input.GetKey(KeyCode.Space) || Pad.HandbrakeHeld);
        if (Fuel <= 0f && throttle > 0f) throttle = 0f;
        if (throttle > 0f) Speed += (Speed < 0f ? 20f : 10.5f) * throttle * dt;
        else if (throttle < 0f) Speed += (Speed > 0.5f ? 19f : 7f) * throttle * dt;
        else Speed = Mathf.MoveTowards(Speed, 0f, 2.2f * dt);
        if (handbrake) Speed = Mathf.MoveTowards(Speed, 0f, 16f * dt);
        Speed = Mathf.Clamp(Speed, -8f, PlayerMaxSpeed);
        float turn = steer * Mathf.Clamp(Mathf.Abs(Speed) / 9f, 0f, 1f) * (handbrake ? 92f : 60f);
        if (Mathf.Abs(Speed) > 0.2f)
            transform.rotation = Quaternion.Euler(0, transform.eulerAngles.y + turn * dt * Mathf.Sign(Speed), 0);
        ConsumeFuel(dt);
    }
    void ConsumeFuel(float dt)
    {
        if (Mathf.Abs(Speed) > 0.5f)
            Fuel = Mathf.Max(0f, Fuel - Mathf.Abs(Speed) * dt * FuelPerMeter);
    }

    // ---------- Abastecimento (bots e jogador em autodrive) ----------
    public Station NearestStation(out float distApprox)
    {
        Station best = null; distApprox = 1e9f;
        foreach (var st in City.Stations)
        {
            float d = City.Manhattan(transform.position, st.EntrancePos) + 34f;
            // Evita fila: posto ja alvo de outro corredor fica "longe"
            foreach (var other in Game.AllCars)
                if (other != this && other.IsRacer && other.Phase != FuelPhase.None && other.FuelStation == st)
                    d += 320f;
            if (d < distApprox) { distApprox = d; best = st; }
        }
        return best;
    }
    void MaybeStartRefuel(float dt)
    {
        if (!IsRacer || Finished || Phase != FuelPhase.None || !Game.RaceStarted) return;
        if (IsPlayer && !Game.AutoDrive) return; // jogador manual abastece por conta propria
        fuelCheckTimer -= dt;
        if (fuelCheckTimer > 0f) return;
        fuelCheckTimer = 1f;
        // Se da p/ terminar com o que tem, nao para.
        if (RemainingDistance() * FuelPerMeter < Fuel - 5f) return;
        float distStation;
        Station st = NearestStation(out distStation);
        float rangeLeft = Fuel / FuelPerMeter;
        if (Fuel < 16f || rangeLeft < distStation + 230f) StartRefuel(st);
    }
    public void StartRefuel(Station st)
    {
        if (st == null || Phase != FuelPhase.None) return;
        FuelStation = st;
        FuelBeforeRefuel = Fuel;
        Phase = FuelPhase.ToStation;
        Route = City.Route(transform.position, st.EntrancePos);
        Route.Add(st.EntrancePos);
        Route.Add(st.ParkPos);
        PruneBehindWaypoints();
        WpIndex = 0;
        Game.BotFeed(DriverName + " indo abastecer (" + st.Name + ", tanque " + Mathf.RoundToInt(Fuel) + "%)");
    }
    PersonRig EnsureDriverRig()
    {
        if (DriverRig == null)
        {
            DriverRig = Peds.BuildPerson(City.Root, transform.position + transform.right * 1.8f,
                DriverColor, new Color(0.2f, 0.2f, 0.35f), transform.eulerAngles.y);
            DriverRig.IsDriver = true;
        }
        return DriverRig;
    }
    // Anda com o motorista ate o alvo; true quando chegou.
    bool WalkDriverTo(Vector3 target, float dt)
    {
        var rig = EnsureDriverRig();
        Vector3 to = target - rig.Go.transform.position; to.y = 0;
        if (to.magnitude < 0.45f) { Peds.AnimateRig(rig, 0f, dt); return true; }
        rig.Go.transform.position += to.normalized * 2.6f * dt;
        rig.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0);
        Peds.AnimateRig(rig, 1.3f, dt);
        return false;
    }
    void DriveFuelPhase(float dt)
    {
        var st = FuelStation;
        switch (Phase)
        {
            case FuelPhase.ToStation:
                ConsumeFuel(dt);
                FollowRoute(dt, true);
                // Watchdog: travado em fila/sem gasolina perto da vaga -> manobra direto
                if (Mathf.Abs(Speed) < 0.6f) phaseTimer += dt; else phaseTimer = 0f;
                if (WpIndex >= Route.Count ||
                    Vector3.Distance(transform.position, st.ParkPos) < 7f ||
                    (phaseTimer > 7f && Vector3.Distance(transform.position, st.ParkPos) < 48f))
                {
                    Phase = FuelPhase.Parking; phaseTimer = 0f;
                    parkFrom = transform.position; parkYawFrom = transform.eulerAngles.y;
                }
                break;
            case FuelPhase.Parking:
                // Manobra final de estacionamento na vaga (alinhado p/ norte, bomba ao lado)
                Speed = 0f; phaseTimer += dt;
                float k = Mathf.Clamp01(phaseTimer / 0.7f);
                transform.position = Vector3.Lerp(parkFrom, new Vector3(st.ParkPos.x, transform.position.y, st.ParkPos.z), k);
                transform.rotation = Quaternion.Euler(0, Mathf.LerpAngle(parkYawFrom, 0f, k), 0);
                if (k >= 1f)
                {
                    Phase = FuelPhase.DriverOut;
                    var rig = EnsureDriverRig();
                    rig.Go.SetActive(true); rig.Gone = false; rig.Fallen = false;
                    rig.Go.transform.position = transform.position + Vector3.right * 1.8f;
                    rig.Go.transform.position = new Vector3(rig.Go.transform.position.x, 0f, rig.Go.transform.position.z);
                    Game.BotFeed(DriverName + " desceu p/ abastecer");
                }
                break;
            case FuelPhase.DriverOut:
                Speed = 0f;
                if (WalkDriverTo(new Vector3(st.PumpPos.x - 0.9f, 0f, st.PumpPos.z), dt))
                { Phase = FuelPhase.Refueling; phaseTimer = 0f; }
                break;
            case FuelPhase.Refueling:
                Speed = 0f; phaseTimer += dt;
                var rig2 = EnsureDriverRig();
                rig2.Go.transform.rotation = Quaternion.Euler(0, 90f, 0); // virado p/ bomba
                rig2.ArmR.localRotation = Quaternion.Euler(-70f + Mathf.Sin(Time.time * 3f) * 8f, 0, -10f);
                Fuel = Mathf.Min(100f, Fuel + dt * (100f / 3.5f));
                if (phaseTimer >= 3.5f) { Fuel = 100f; Phase = FuelPhase.DriverBack; }
                break;
            case FuelPhase.DriverBack:
                Speed = 0f;
                if (WalkDriverTo(transform.position + Vector3.right * 1.8f, dt))
                {
                    EnsureDriverRig().Go.SetActive(false);
                    Phase = FuelPhase.Exiting; phaseTimer = 0f;
                }
                break;
            case FuelPhase.Exiting:
                // Sai de re ate a rua ao sul do posto e retoma o circuito
                transform.rotation = Quaternion.Euler(0, 0, 0);
                Speed = -4.5f;
                ConsumeFuel(dt);
                phaseTimer += dt;
                if (phaseTimer > 14f) // watchdog: bloqueado na saida
                    transform.position = new Vector3(st.EntrancePos.x, transform.position.y, st.EntrancePos.z + 3f);
                if (transform.position.z < st.EntrancePos.z + 5f)
                {
                    Speed = 0f; Phase = FuelPhase.None;
                    RefuelCyclesCompleted++;
                    Game.Award(this, Game.ScoreRefuel); // recompensa por abastecer
                    BuildCircuitRoute(IsBot ? 38f : 0f);
                    Game.BotFeed(DriverName + " abasteceu (tanque cheio) e voltou p/ corrida");
                }
                break;
        }
    }

    void DriveAI(float dt)
    {
        if (Finished) { Speed = Mathf.MoveTowards(Speed, 0f, 10f * dt); return; }
        MaybeStartRefuel(dt);
        if (Phase != FuelPhase.None) { DriveFuelPhase(dt); return; }
        if (Route.Count == 0) { Speed = Mathf.MoveTowards(Speed, 0f, 10f * dt); return; }
        ConsumeFuel(dt);
        FollowRoute(dt, false);
    }

    void FollowRoute(float dt, bool toStation)
    {
        if (WpIndex >= Route.Count)
        {
            if (IsTraffic) WpIndex = 0;
            else { Speed = Mathf.MoveTowards(Speed, 0f, 10f * dt); return; }
        }
        Vector3 wp = Route[WpIndex];
        Vector3 to = wp - transform.position; to.y = 0f;
        float dist = to.magnitude;
        bool lastWp = WpIndex >= Route.Count - 1;
        float arriveR = (toStation && lastWp) ? 1.8f : 5.5f;
        if (dist < arriveR)
        {
            if (IsBot && !toStation) ScoreAtNode(wp);
            WpIndex++;
            if (WpIndex >= Route.Count && IsTraffic) WpIndex = 0;
            return;
        }
        Vector3 dir = to.normalized;
        // Faixa da direita (exceto na vaga do posto); anti-travamento usa a outra faixa p/ passar
        if (laneFlipTimer > 0f) laneFlipTimer -= dt;
        float laneOff = laneFlipTimer > 0f ? -3.1f : 3.1f;
        Vector3 target = (toStation && lastWp) ? wp : wp + City.RightOf(dir) * laneOff;
        // Chicane de obra: slalom devagar entre os cones (bots e autodrive)
        bool inChicane = false;
        foreach (var cz in City.Chicanes)
        {
            Vector3 rel = transform.position - cz.Center; rel.y = 0;
            float along = Vector3.Dot(rel, cz.Dir);
            float lat = Vector3.Dot(rel, City.RightOf(cz.Dir));
            if (Mathf.Abs(along) < cz.Length / 2f + 10f && Mathf.Abs(lat) < City.RoadW / 2f + 3f &&
                Vector3.Dot(transform.forward, cz.Dir) > 0.4f)
            {
                inChicane = true;
                float ahead = along + 13f;
                float off = Mathf.Sin((ahead + 18f) / 18f * Mathf.PI) * 3.1f;
                target = cz.Center + cz.Dir * ahead + City.RightOf(cz.Dir) * off;
                break;
            }
        }
        Vector3 toT = target - transform.position; toT.y = 0f;
        float desiredYaw = Mathf.Atan2(toT.x, toT.z) * Mathf.Rad2Deg;
        float yaw = transform.eulerAngles.y;
        float diff = Mathf.DeltaAngle(yaw, desiredYaw);
        transform.rotation = Quaternion.Euler(0, yaw + Mathf.Clamp(diff, -72f * dt, 72f * dt), 0);
        SteerVisual = Mathf.Clamp(diff / 40f, -1f, 1f);

        float targetSpeed = CruiseSpeed;
        if (inChicane) targetSpeed = Mathf.Min(targetSpeed, 6.5f);
        // Transito intenso: NPC anda bem devagar e forma fila; corredor tambem sente.
        if (City.InCongestion(transform.position))
            targetSpeed = Mathf.Min(targetSpeed, IsTraffic ? 6.2f : 12.5f);
        if (IsRacer) // IA respeita o limite da via (+15%, dentro da margem de 20%)
            targetSpeed = Mathf.Min(targetSpeed, City.SpeedLimitAt(transform.position) * 1.18f / 3.6f);
        if (Mathf.Abs(diff) > 35f) targetSpeed = 7f;
        else if (Mathf.Abs(diff) > 15f) targetSpeed = 11f;
        if (toStation && lastWp && dist < 14f) targetSpeed = Mathf.Min(targetSpeed, 4.5f);
        if (IsRacer && Fuel <= 0f) targetSpeed = Phase == FuelPhase.ToStation ? 3.5f : 0f; // empurra ate o posto

        bool stoppingAtRed = false;
        // Semaforo da PROPRIA aproximacao: para antes da linha no vermelho.
        int node = City.NearestNode(wp);
        Vector3 nodePos = City.NodePos(node);
        float distNode = Vector3.Distance(new Vector3(transform.position.x, 0, transform.position.z), nodePos);
        bool wpIsNode = Vector3.Distance(wp, nodePos) < 1f;
        if (wpIsNode && distNode > City.StopLineDist + 0.6f && distNode < 19f)
        {
            int approach = Mathf.Abs(dir.z) > Mathf.Abs(dir.x) ? (dir.z > 0 ? 0 : 1) : (dir.x > 0 ? 2 : 3);
            int light = City.LightStateForApproach(node, approach);
            if (light == 2 || (light == 1 && distNode > City.StopLineDist + 6f))
            {
                bool obey = true;
                if (IsBot)
                {
                    int key = node * 4 + approach + City.LightCycleIndex() * 1000;
                    if (!lightObeyDecided.Contains(key))
                    {
                        lightObeyDecided.Add(key);
                        if (rnd.NextDouble() < Compliance) lightObeyYes.Add(key);
                    }
                    obey = lightObeyYes.Contains(key);
                    if (obey && light == 2 && Mathf.Abs(Speed) < 0.6f && distNode < 17f &&
                        !lightStopScored.Contains(key))
                    {
                        lightStopScored.Add(key);
                        Game.BotScore(this, Game.ScoreStopRed, "parou no sinal vermelho");
                    }
                }
                if (obey)
                {
                    stoppingAtRed = true;
                    targetSpeed = Mathf.Min(targetSpeed,
                        Mathf.Clamp((distNode - (City.StopLineDist + 2.2f)) * 1.5f, 0f, CruiseSpeed));
                }
            }
        }
        // Nao bater no carro da frente (so quem vai no MESMO sentido; sentido
        // contrario na outra faixa nao pode travar os dois - deadlock)
        foreach (var other in Game.AllCars)
        {
            if (other == this || other.IsAmbulance) continue;
            if (Vector3.Dot(transform.forward, other.Forward) < 0.5f) continue;
            Vector3 d = other.transform.position - transform.position;
            if (d.magnitude < 8.5f && Vector3.Dot(transform.forward, d.normalized) > 0.72f)
                targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0f, Mathf.Abs(other.Speed) - 1f));
        }
        // Anti-travamento: parado em fila/cone (sem ser sinal vermelho) ->
        // muda de faixa, desloca p/ o lado livre e retoma (nunca fica preso).
        if (!stoppingAtRed && Mathf.Abs(Speed) < 0.8f && Game.RaceStarted &&
            (targetSpeed < 0.8f || targetSpeed > 2f))
        {
            stuckTimer += dt;
            if (stuckTimer > 3.5f)
            {
                stuckTimer = 0f; laneFlipTimer = 9f;
                Vector3 side = City.RightOf(transform.forward) * (laneFlipTimer > 0f ? -2.6f : 2.6f);
                transform.position += side;
                Speed = 4.5f;
            }
        }
        else stuckTimer = 0f;
        float accel = targetSpeed > Speed ? 8f : 15f;
        Speed = Mathf.MoveTowards(Speed, targetSpeed, accel * dt);
    }

    void ScoreAtNode(Vector3 wp)
    {
        int node = City.NearestNode(wp);
        if (node == lastNodeScored) return;
        lastNodeScored = node;
        double roll = rnd.NextDouble();
        if (roll < 0.06) Game.BotScore(this, -35, "excesso de velocidade");
        else if (roll < 0.11) Game.BotScore(this, Game.ScoreYield, "deu passagem ao pedestre");
        else if (roll < 0.15) Game.BotScore(this, Game.ScoreCleanStreak, "trecho limpo, direcao exemplar");
    }

    // Ambulancia segue a ROTA PELAS RUAS (waypoints do grafo) ate o alvo final;
    // nunca corta pelo quarteirao. AmbArrived quando para no alvo.
    void DriveAmbulance(float dt)
    {
        // Luzes de emergencia piscando alternadas
        bool blink = (Time.time * 2.6f) % 1f < 0.5f;
        if (ambLightR != null)
        {
            ambLightR.sharedMaterial.color = blink ? new Color(1f, 0.15f, 0.12f) : new Color(0.35f, 0.08f, 0.06f);
            ambLightR.sharedMaterial.SetColor("_EmissionColor", blink ? new Color(1f, 0.15f, 0.12f) * 1.8f : Color.black);
        }
        if (ambLightB != null)
        {
            ambLightB.sharedMaterial.color = blink ? new Color(0.08f, 0.14f, 0.4f) : new Color(0.2f, 0.4f, 1f);
            ambLightB.sharedMaterial.SetColor("_EmissionColor", blink ? Color.black : new Color(0.2f, 0.4f, 1f) * 1.8f);
        }
        if (AmbArrived) { Speed = Mathf.MoveTowards(Speed, 0f, 16f * dt); return; }
        Vector3 target = AmbTarget;
        bool finalLeg = true;
        if (Route != null && WpIndex < Route.Count)
        {
            target = Route[WpIndex];
            finalLeg = false;
            Vector3 toWp = target - transform.position; toWp.y = 0;
            if (toWp.magnitude < 6f) { WpIndex++; return; }
            // faixa da direita no caminho pelas ruas
            Vector3 d = toWp.normalized;
            target = target + City.RightOf(d) * 3.1f;
        }
        Vector3 to = target - transform.position; to.y = 0f;
        float dist = to.magnitude;
        if (finalLeg && dist < 3.2f)
        {
            AmbArrived = true;
            Speed = Mathf.MoveTowards(Speed, 0f, 16f * dt);
            return;
        }
        float desiredYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float yaw = transform.eulerAngles.y;
        transform.rotation = Quaternion.Euler(0, yaw + Mathf.Clamp(Mathf.DeltaAngle(yaw, desiredYaw), -78f * dt, 78f * dt), 0);
        SteerVisual = Mathf.Clamp(Mathf.DeltaAngle(yaw, desiredYaw) / 40f, -1f, 1f);
        float cruise = AmbDeparting ? 14f : 16.5f;
        if (Mathf.Abs(Mathf.DeltaAngle(yaw, desiredYaw)) > 35f) cruise = 7.5f;
        if (finalLeg) cruise = Mathf.Min(cruise, Mathf.Clamp(dist * 1.4f, 2.5f, cruise));
        // Nao empurra carro parado na frente (exceto o do jogador, que espera)
        foreach (var other in Game.AllCars)
        {
            if (other == this || other.IsPlayer) continue;
            Vector3 dd = other.transform.position - transform.position;
            if (dd.magnitude < 8f && Vector3.Dot(transform.forward, dd.normalized) > 0.72f &&
                Vector3.Dot(transform.forward, other.Forward) > 0.3f)
                cruise = Mathf.Min(cruise, Mathf.Max(0f, Mathf.Abs(other.Speed) - 1f));
        }
        Speed = Mathf.MoveTowards(Speed, cruise, (cruise > Speed ? 9f : 15f) * dt);
    }

    void OnCollisionEnter(Collision col)
    {
        if (!IsPlayer || crashCooldown > 0f) return;
        var otherCar = col.gameObject.GetComponent<Car>();
        float impact = Mathf.Abs(Speed);
        if (otherCar != null && otherCar.IsAmbulance) return;
        if (impact > 6f)
        {
            crashCooldown = 2.5f;
            Speed *= 0.3f;
            Game.OnPlayerCrash(otherCar, col.gameObject.name);
        }
        else if (impact > 2.5f) Speed *= 0.45f;
    }
}
