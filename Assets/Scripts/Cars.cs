using UnityEngine;
using System.Collections.Generic;

// Carros: jogador (arcade), 3 bots rivais, trafego NPC e ambulancia.
public class Car : MonoBehaviour
{
    public string DriverName = "Voce";
    public bool IsPlayer, IsBot, IsTraffic, IsAmbulance;
    public int Points = 1000;
    public float Speed;              // m/s (com sinal)
    public float Fuel = 100f;        // so o jogador consome de verdade
    public bool Finished; public float FinishTime;
    public bool Frozen;              // evento (discussao/ambulancia)
    public float SteerVisual;
    public List<Vector3> Route = new List<Vector3>();
    public int WpIndex;
    public float CruiseSpeed = 12f;  // bots/trafego
    public float Compliance = 0.85f; // chance de respeitar sinal
    public bool Refueled; public float RefuelTimer;
    public Vector3 AmbTarget; public bool AmbArrived;
    Rigidbody rb;
    List<Transform> wheels = new List<Transform>();
    List<Transform> frontPivots = new List<Transform>();
    int lastNodeScored = -1;
    float crashCooldown;
    System.Random rnd;

    public float Kmh { get { return Mathf.Abs(Speed) * 3.6f; } }
    public Vector3 Forward { get { return transform.forward; } }

    public void Init(bool player, bool bot, bool traffic, string name, Color color, bool ambulance = false)
    {
        IsPlayer = player; IsBot = bot; IsTraffic = traffic; IsAmbulance = ambulance; DriverName = name;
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
        if (ambulance)
        {
            U.Box(transform, "Cruz1", new Vector3(0, 1.45f, -0.2f), new Vector3(0.9f, 0.12f, 0.3f), new Color(0.9f, 0.1f, 0.1f), false, 0.3f);
            U.Box(transform, "Cruz2", new Vector3(0, 1.45f, -0.2f), new Vector3(0.3f, 0.12f, 0.9f), new Color(0.9f, 0.1f, 0.1f), false, 0.3f);
            U.Box(transform, "Sirene", new Vector3(0, 1.62f, 0.7f), new Vector3(1.1f, 0.22f, 0.4f), new Color(0.2f, 0.4f, 1f), false, 1.2f);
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
        // Rodas com pivo de direcao na frente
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

    void FixedUpdate()
    {
        if (rb == null) return;
        crashCooldown -= Time.fixedDeltaTime;
        float dt = Time.fixedDeltaTime;
        if (Frozen || Game.State == GameState.Menu || Game.State == GameState.Paused || Game.State == GameState.Finished || (Game.State == GameState.Countdown && !IsPlayer))
        {
            Speed = Mathf.MoveTowards(Speed, 0f, 18f * dt);
        }
        else if (IsPlayer && Game.AutoDrive && Game.RaceStarted) DriveAI(dt);
        else if (IsPlayer) DrivePlayer(dt);
        else if (IsAmbulance) DriveAmbulance(dt);
        else DriveAI(dt);

        // Fisica arcade: velocidade na direcao do carro + gravidade do rigidbody
        Vector3 v = transform.forward * Speed;
        rb.velocity = new Vector3(v.x, rb.velocity.y, v.z);
        rb.angularVelocity = Vector3.zero;
        if (transform.position.y < -2f) { transform.position = new Vector3(transform.position.x, 1f, transform.position.z); Speed = 0f; }
        // Rodas giram e viram
        foreach (var w in wheels) w.Rotate(Vector3.right, Speed * dt * 140f, Space.Self);
        foreach (var p in frontPivots) p.localRotation = Quaternion.Euler(0, SteerVisual * 28f, 0);
    }

    void DrivePlayer(float dt)
    {
        bool canDrive = Game.CanDrive && !Game.OnFoot;
        float throttle = 0f, steer = 0f;
        if (canDrive)
        {
            throttle = Input.GetAxisRaw("Vertical");
            steer = Input.GetAxisRaw("Horizontal");
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) throttle = 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) throttle = -1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) steer = -1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) steer = 1f;
            float padX = Input.GetAxis("Horizontal");
            if (Mathf.Abs(padX) > 0.15f && steer == 0f) steer = padX;
        }
        SteerVisual = Mathf.Lerp(SteerVisual, steer, dt * 8f);
        bool handbrake = canDrive && Input.GetKey(KeyCode.Space);
        if (Fuel <= 0f && throttle > 0f) throttle = 0f; // sem gasolina nao anda
        float maxF = 27f, maxR = -8f; // ~97 km/h
        if (throttle > 0f) Speed += (Speed < 0f ? 22f : 11f) * throttle * dt;
        else if (throttle < 0f) Speed += (Speed > 0.5f ? -20f : -7f) * dt;
        else Speed = Mathf.MoveTowards(Speed, 0f, 2.2f * dt);
        if (handbrake) Speed = Mathf.MoveTowards(Speed, 0f, 16f * dt);
        Speed = Mathf.Clamp(Speed, maxR, maxF);
        // Direcao proporcional a velocidade (mais estavel em alta)
        float turn = steer * Mathf.Clamp(Mathf.Abs(Speed) / 9f, 0f, 1f) * (handbrake ? 95f : 62f);
        if (Mathf.Abs(Speed) > 0.2f)
            transform.rotation = Quaternion.Euler(0, transform.eulerAngles.y + turn * dt * Mathf.Sign(Speed), 0);
        // Consumo: tanque dura ~55% da rota sugerida (~352 m) -> ~0.52/m em movimento
        if (Mathf.Abs(Speed) > 0.5f) Fuel = Mathf.Max(0f, Fuel - Mathf.Abs(Speed) * dt * 0.52f);
    }

    void DriveAI(float dt)
    {
        if (Finished) { Speed = Mathf.MoveTowards(Speed, 0f, 10f * dt); return; }
        if (Route.Count == 0) return;
        // Bot para uma vez p/ abastecer (justo com o jogador)
        if (IsBot && !Refueled && WpIndex >= Route.Count / 2)
        {
            RefuelTimer += dt; Speed = Mathf.MoveTowards(Speed, 0f, 12f * dt);
            if (RefuelTimer > 6f) { Refueled = true; Game.BotFeed(DriverName + " abasteceu no posto"); }
            return;
        }
        if (WpIndex >= Route.Count)
        {
            if (IsTraffic) WpIndex = 0;
            else { Speed = Mathf.MoveTowards(Speed, 0f, 10f * dt); return; }
        }
        Vector3 wp = Route[WpIndex];
        Vector3 to = wp - transform.position; to.y = 0f;
        float dist = to.magnitude;
        if (dist < 5.5f)
        {
            if (IsBot) ScoreAtNode(wp);
            WpIndex++;
            if (WpIndex >= Route.Count && IsTraffic) WpIndex = 0;
            return;
        }
        // Faixa da direita
        Vector3 dir = to.normalized;
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        Vector3 target = wp + right * 3.1f;
        Vector3 toT = target - transform.position; toT.y = 0f;
        float desiredYaw = Mathf.Atan2(toT.x, toT.z) * Mathf.Rad2Deg;
        float yaw = transform.eulerAngles.y;
        float diff = Mathf.DeltaAngle(yaw, desiredYaw);
        float newYaw = yaw + Mathf.Clamp(diff, -55f * dt, 55f * dt);
        transform.rotation = Quaternion.Euler(0, newYaw, 0);
        SteerVisual = Mathf.Clamp(diff / 40f, -1f, 1f);

        float targetSpeed = CruiseSpeed;
        if (Mathf.Abs(diff) > 35f) targetSpeed = 5.5f;         // curva
        else if (Mathf.Abs(diff) > 15f) targetSpeed = 8.5f;
        // Semaforo: para no vermelho (bots as vezes furam e perdem pontos)
        int node = City.NearestNode(wp);
        bool ns = Mathf.Abs(dir.z) > Mathf.Abs(dir.x);
        if (dist < 13f && dist > 6f && City.LightState(node, ns) == 2 && IsBot && Compliance > 0.3f)
            targetSpeed = 0f;
        if (dist < 11f && dist > 6f && City.LightState(node, ns) == 2 && IsTraffic)
            targetSpeed = 0f;
        // Nao bater no carro da frente
        foreach (var other in Game.AllCars)
        {
            if (other == this) continue;
            Vector3 d = other.transform.position - transform.position;
            if (d.magnitude < 8f && Vector3.Dot(transform.forward, d.normalized) > 0.75f)
                targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0f, other.Speed - 1f));
        }
        float accel = targetSpeed > Speed ? 6.5f : 14f;
        Speed = Mathf.MoveTowards(Speed, targetSpeed, accel * dt);
    }

    void ScoreAtNode(Vector3 wp)
    {
        int node = City.NearestNode(wp);
        if (node == lastNodeScored) return;
        lastNodeScored = node;
        double roll = rnd.NextDouble();
        if (roll < 0.45) Game.BotScore(this, 30, "parou no sinal vermelho");
        else if (roll < 0.55) Game.BotScore(this, -80, "furou o sinal vermelho");
        else if (roll < 0.65) Game.BotScore(this, -60, "excesso de velocidade");
        else if (roll < 0.78) Game.BotScore(this, 50, "deu passagem ao pedestre");
    }

    void DriveAmbulance(float dt)
    {
        Vector3 to = AmbTarget - transform.position; to.y = 0f;
        if (to.magnitude < 4f) { AmbArrived = true; Speed = Mathf.MoveTowards(Speed, 0f, 16f * dt); return; }
        float desiredYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float yaw = transform.eulerAngles.y;
        transform.rotation = Quaternion.Euler(0, yaw + Mathf.Clamp(Mathf.DeltaAngle(yaw, desiredYaw), -70f * dt, 70f * dt), 0);
        Speed = Mathf.MoveTowards(Speed, 15f, 9f * dt);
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
