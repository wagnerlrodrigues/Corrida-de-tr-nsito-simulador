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
    public bool IsPlayer, IsBot, IsTraffic, IsAmbulance, IsRescue;
    public string CarType = "sedan"; // hatch/sedan/van/bus/truck/taxi (modelo Blender)
    public bool HandbrakeOn;
    public bool ScoreFrozen; // placar congelado ao cruzar a chegada (anti-farm)
    public bool Dnf;         // nao terminou dentro da contagem final
    public bool HazardOn;    // pisca-alerta (acidente / sem gasolina / socorro)
    public bool BrakeLightOn;
    public RedLightBonusTracker RedBonus = new RedLightBonusTracker();
    public int RedWaitTicks, RedStopTicks, RedCrossings; // diagnostico V6.1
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
    // Perfil de pilotagem da IA (V6.1, rebalanceamento humano): bots nao
    // aceleram/freiam/viram como robo perfeito. Trafego mantem os valores
    // antigos; cada bot e o autodrive de teste recebem o seu perfil.
    public float AccelRate = 8f;       // m/s2 acelerando
    public float BrakeRate = 15f;      // m/s2 freando
    public float LegalFactor = 1.18f;  // fracao do limite da via que usa
    public float CornerSharp = 7f;     // velocidade em curva fechada
    public float CornerGentle = 11f;   // velocidade em curva leve
    public float CongestionCap = 16f;  // teto em zona de transito intenso
    public float TurnRate = 72f;       // graus/s de giro da IA
    public float RouteJitter = 38f;
    public float RouteCongestionPenalty = 18f;    // variacao de rota (erro humano ocasional)
    // Eventos sinteticos por cruzamento (so bots): V6.1 bem mais raros.
    public float EventFineChance = 0.06f;
    public float EventYieldChance = 0.02f;
    public float EventCleanChance = 0.015f;
    public Vector3 AmbTarget; public bool AmbArrived; public bool AmbDeparting;
    Renderer ambLightR, ambLightB;
    Renderer[] brakeLights; Renderer[] turnLights; // [esq, dir]
    static Material brakeOffMat, brakeOnMat, turnOffMat, turnOnMat;
    Transform driverSilhouette;
    Transform suspRoot;      // suspensao visual (rolagem/mergulho amortecidos)
    GameObject visualRoot;
    float prevSpeed, suspRoll, suspPitch, cullTimer;
    ParticleSystem exhaust;
    // Abastecimento
    public FuelPhase Phase = FuelPhase.None;
    public Station FuelStation;
    public PersonRig DriverRig;
    public int RefuelCyclesCompleted;
    public float FuelBeforeRefuel;
    float phaseTimer; Vector3 parkFrom; float parkYawFrom; float fuelCheckTimer;
    float stuckTimer; float laneFlipTimer; int stuckFlips; float wpProgressTimer; int lastWpSeen = -1;
    Rigidbody rb;
    List<Transform> wheels = new List<Transform>();
    List<Transform> frontPivots = new List<Transform>();
    Vector3 prevPos;
    float crashCooldown;
    float sidewalkTimer, sidewalkCd;
    System.Random rnd;
    HashSet<int> lightObeyDecided = new HashSet<int>();
    HashSet<int> lightObeyYes = new HashSet<int>();
    HashSet<int> lightStopScored = new HashSet<int>();
    int lastNodeScored = -1;

    public float Kmh { get { return Mathf.Abs(Speed) * 3.6f; } }
    public Vector3 Forward { get { return transform.forward; } }
    public bool IsRacer { get { return IsPlayer || IsBot; } }

    public void Init(bool player, bool bot, bool traffic, string name, Color color, bool ambulance = false, bool rescue = false, string carType = null)
    {
        IsPlayer = player; IsBot = bot; IsTraffic = traffic; IsAmbulance = ambulance; IsRescue = rescue;
        DriverName = name; DriverColor = color;
        int seed = 17; foreach (char ch in name) seed = seed * 31 + ch;
        rnd = new System.Random(seed & 0x7fffffff); // estavel entre execucoes
        CarType = carType ?? (ambulance ? "van" : rescue ? "truck" : player ? "sedan" :
            bot ? new[] { "hatch", "sedan", "van" }[Mathf.Abs(name.GetHashCode()) % 3] : "sedan");
        var visual = BuildCarVisual(transform, color, player || ambulance, CarType);
        visualRoot = visual;
        suspRoot = visual.transform.Find("Suspensao");
        var brakes = new List<Renderer>(); var turns = new List<Renderer>();
        foreach (var t in visual.GetComponentsInChildren<Transform>())
        {
            if (t.name.StartsWith("Roda") || t.name.StartsWith("Wheel_")) wheels.Add(t);
            if (t.name.StartsWith("PivoD")) frontPivots.Add(t);
            if (t.name.StartsWith("Lanterna") || t.name.StartsWith("Taillight")) brakes.Add(t.GetComponent<Renderer>());
            if (t.name.StartsWith("Seta") || t.name.StartsWith("Turn")) turns.Add(t.GetComponent<Renderer>());
            if (t.name == "MotoristaSilhueta" || t.name == "Driver") driverSilhouette = t;
        }
        brakeLights = brakes.ToArray(); turnLights = turns.ToArray();
        rb = gameObject.AddComponent<Rigidbody>();
        rb.mass = 900f; rb.drag = 0.1f; rb.angularDrag = 4f;
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var col = gameObject.AddComponent<BoxCollider>();
        if (CarType == "bus") { col.size = new Vector3(2.5f, 2.6f, 10f); col.center = new Vector3(0, 1.5f, 0); }
        else if (CarType == "truck") { col.size = new Vector3(2.3f, 2.4f, 6.5f); col.center = new Vector3(0, 1.4f, 0); }
        else if (CarType == "van") { col.size = new Vector3(1.95f, 1.7f, 4.9f); col.center = new Vector3(0, 0.95f, 0); }
        else { col.size = new Vector3(1.9f, 1.1f, 4.3f); col.center = new Vector3(0, 0.65f, 0); }
        if (IsRacer || IsAmbulance || IsRescue) BuildExhaust();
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
            // Lateral direita (+X) le-se com rot -90; esquerda (-X) com +90.
            U.TextDouble(transform, "AMBULANCIA", new Vector3(0.98f, 0.95f, -0.2f), 0.05f, new Color(0.85f, 0.1f, 0.1f), Quaternion.Euler(0, -90, 0), 0.03f);
            U.TextDouble(transform, "AMBULANCIA", new Vector3(-0.98f, 0.95f, -0.2f), 0.05f, new Color(0.85f, 0.1f, 0.1f), Quaternion.Euler(0, 90, 0), 0.03f);
        }
        if (rescue)
        {
            // Picape de socorro: cacamba, giroflex ambar e letreiro SOCORRO.
            U.Box(transform, "Cacamba", new Vector3(0, 0.95f, -1.55f), new Vector3(1.7f, 0.55f, 1.5f), new Color(0.16f, 0.17f, 0.2f), false);
            U.Box(transform, "Giraflex", new Vector3(0, 1.68f, 0.15f), new Vector3(1.15f, 0.2f, 0.42f), new Color(1f, 0.62f, 0.1f), false, 1.2f);
            U.TextDouble(transform, "SOCORRO", new Vector3(0.98f, 0.95f, -0.2f), 0.06f, Color.white, Quaternion.Euler(0, -90, 0), 0.03f);
            U.TextDouble(transform, "SOCORRO", new Vector3(-0.98f, 0.95f, -0.2f), 0.06f, Color.white, Quaternion.Euler(0, 90, 0), 0.03f);
            HazardOn = true;
        }
    }
    public static Material BrakeOffMaterial() { EnsureLightMats(); return brakeOffMat; }
    public static Material TurnOffMaterial() { EnsureLightMats(); return turnOffMat; }
    static void EnsureLightMats()
    {
        if (brakeOnMat != null) return;
        brakeOffMat = U.UniqueMat(new Color(0.45f, 0.08f, 0.08f));
        brakeOnMat = U.UniqueMat(new Color(1f, 0.12f, 0.1f));
        brakeOnMat.SetColor("_EmissionColor", new Color(1f, 0.12f, 0.1f) * 2.5f);
        turnOffMat = U.UniqueMat(new Color(0.5f, 0.32f, 0.06f));
        turnOnMat = U.UniqueMat(new Color(1f, 0.62f, 0.1f));
        turnOnMat.SetColor("_EmissionColor", new Color(1f, 0.62f, 0.1f) * 2.2f);
    }
    // Luzes reativas trocando sharedMaterial (sem clonar material, sem Light real):
    // freio acende forte; seta pisca p/ o lado da curva; pisca-alerta nos dois.
    void UpdateCarLights()
    {
        EnsureLightMats();
        if (brakeLights != null)
            foreach (var r in brakeLights) if (r != null) r.sharedMaterial = BrakeLightOn ? brakeOnMat : brakeOffMat;
        bool blink = (Time.time * 1.5f) % 1f < 0.55f;
        if (turnLights != null)
            for (int i = 0; i < turnLights.Length; i++)
            {
                if (turnLights[i] == null) continue;
                bool left = turnLights[i].transform.position.x < transform.position.x;
                // lado local: usa o sinal do x local via InverseTransformPoint
                left = transform.InverseTransformPoint(turnLights[i].transform.position).x < 0f;
                bool on = blink && (HazardOn || (left && SteerVisual < -0.35f) || (!left && SteerVisual > 0.35f));
                turnLights[i].sharedMaterial = on ? turnOnMat : turnOffMat;
            }
        // Motorista (silhueta) so aparece em carro perto do jogador.
        if (driverSilhouette != null && Game.Player != null && !IsPlayer)
        {
            bool near = Vector3.Distance(transform.position, Game.Player.transform.position) < 55f;
            if (driverSilhouette.gameObject.activeSelf != near)
                driverSilhouette.gameObject.SetActive(near);
        }
    }

    // Visual V5 (Gemini+Claude+Codex): volumes sobrepostos com chassi baixo,
    // capo inclinado, cabine recuada, vidro escuro brilhante, lataria com
    // smoothness, rodas salientes com aro, blob shadow, motorista-silhueta e
    // variantes hatch/sedan/van por proporcao (ambulancia/socorro = van).
    public static GameObject BuildCarVisual(Transform parent, Color color, bool sporty, string carType = "sedan")
    {
        // V6: modelo 3D do Blender (Resources/Models/car_<tipo>) com suspensao
        // visual; se o FBX faltar, cai p/ o visual procedural abaixo.
        var modelRoot = new GameObject("CarroVisual"); modelRoot.transform.SetParent(parent, false);
        var susp = new GameObject("Suspensao"); susp.transform.SetParent(modelRoot.transform, false);
        var model = Visuals.SpawnModel("car_" + carType, susp.transform, color);
        if (model != null)
        {
            // Rodas dianteiras ganham pivo de direcao no centro da roda.
            foreach (string wn in new[] { "Wheel_FL", "Wheel_FR" })
            {
                Transform wheel = null;
                foreach (var t in model.GetComponentsInChildren<Transform>(true))
                    if (t.name == wn) wheel = t;
                if (wheel != null)
                {
                    var pivot = new GameObject("PivoD_" + wn).transform;
                    pivot.SetParent(model.transform, false);
                    pivot.localPosition = model.transform.InverseTransformPoint(wheel.position);
                    pivot.localRotation = Quaternion.identity;
                    wheel.SetParent(pivot, true);
                }
            }
            // Sombra de contato suave sob o modelo
            float len = carType == "bus" ? 10.4f : carType == "truck" ? 6.9f : carType == "van" ? 5.3f : 4.7f;
            float wid = carType == "bus" || carType == "truck" ? 2.9f : 2.3f;
            var blob = U.Cyl(modelRoot.transform, "BlobShadow", new Vector3(0, 0.04f, 0), 1f, 0.02f,
                new Color(0.05f, 0.06f, 0.07f), false);
            blob.transform.localScale = new Vector3(wid, 0.01f, len);
            var blobMat = U.UniqueMat(new Color(0.04f, 0.05f, 0.06f, 0.42f));
            blobMat.SetFloat("_Mode", 3f);
            blobMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            blobMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            blobMat.SetInt("_ZWrite", 0);
            blobMat.DisableKeyword("_ALPHATEST_ON"); blobMat.EnableKeyword("_ALPHABLEND_ON");
            blobMat.renderQueue = 3000;
            blob.GetComponent<Renderer>().sharedMaterial = blobMat;
            blob.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return modelRoot;
        }
        Object.DestroyImmediate(modelRoot);
        var g = new GameObject("CarroVisual"); g.transform.SetParent(parent, false);
        var suspFb = new GameObject("Suspensao"); suspFb.transform.SetParent(g.transform, false);
        var dark = new Color(0.1f, 0.11f, 0.14f);
        int variant = sporty ? 1 : Mathf.Abs(parent.name.GetHashCode()) % 3; // 0 hatch 1 sedan 2 van
        float cabinZ = variant == 0 ? -0.45f : variant == 2 ? 0.25f : -0.3f;
        float cabinH = variant == 2 ? 0.95f : 0.58f;
        float cabinLen = variant == 0 ? 1.9f : variant == 2 ? 2.5f : 2.05f;
        // Blob shadow (chao falso sob o carro, sem custo de sombra real)
        var blobFb = U.Cyl(suspFb.transform, "BlobShadow", new Vector3(0, 0.045f, 0), 1.55f, 0.02f,
            new Color(0.05f, 0.06f, 0.07f), false);
        blobFb.transform.localScale = new Vector3(2.5f, 0.01f, 4.9f);
        var blobMatFb = U.UniqueMat(new Color(0.04f, 0.05f, 0.06f, 0.45f));
        blobMatFb.SetFloat("_Mode", 3f);
        blobMatFb.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        blobMatFb.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        blobMatFb.SetInt("_ZWrite", 0);
        blobMatFb.DisableKeyword("_ALPHATEST_ON"); blobMatFb.EnableKeyword("_ALPHABLEND_ON");
        blobMatFb.renderQueue = 3000;
        blobFb.GetComponent<Renderer>().sharedMaterial = blobMatFb;
        blobFb.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // Chassi baixo/largo + saias laterais
        var body = U.Box(suspFb.transform, "Corpo", new Vector3(0, 0.52f, 0), new Vector3(1.86f, 0.58f, 4.3f), color, false);
        body.GetComponent<Renderer>().sharedMaterial = U.PaintMat(color);
        U.Box(suspFb.transform, "SaiaE", new Vector3(-0.94f, 0.34f, 0), new Vector3(0.08f, 0.3f, 3.4f), dark, false);
        U.Box(suspFb.transform, "SaiaD", new Vector3(0.94f, 0.34f, 0), new Vector3(0.08f, 0.3f, 3.4f), dark, false);
        // Capo inclinado (volume girado) e frente arredondada por para-choque
        var hood = U.Box(suspFb.transform, "Capo", new Vector3(0, 0.74f, 1.62f), new Vector3(1.68f, 0.22f, 1.25f), color, false);
        hood.transform.rotation = Quaternion.Euler(7f, 0, 0);
        hood.GetComponent<Renderer>().sharedMaterial = U.PaintMat(color);
        U.Box(suspFb.transform, "Grade", new Vector3(0, 0.52f, 2.16f), new Vector3(1.15f, 0.3f, 0.1f), dark, false);
        // Cabine recuada com vidro escuro brilhante + pilares + teto menor
        var cabin = U.Box(suspFb.transform, "Cabine", new Vector3(0, 0.82f + cabinH / 2f, cabinZ),
            new Vector3(1.58f, cabinH, cabinLen), new Color(0.1f, 0.16f, 0.24f), false);
        cabin.GetComponent<Renderer>().sharedMaterial = U.GlassMat();
        float roofY = 0.86f + cabinH;
        var roof = U.Box(suspFb.transform, "Teto", new Vector3(0, roofY, cabinZ - 0.08f),
            new Vector3(1.44f, 0.1f, cabinLen * 0.82f), color, false);
        roof.GetComponent<Renderer>().sharedMaterial = U.PaintMat(color);
        foreach (float sx in new[] { -0.8f, 0.8f })
        {
            U.Box(suspFb.transform, "PilarA", new Vector3(sx, 0.82f + cabinH / 2f, cabinZ + cabinLen / 2f - 0.06f),
                new Vector3(0.09f, cabinH, 0.09f), color, false);
            U.Box(suspFb.transform, "PilarC", new Vector3(sx, 0.82f + cabinH / 2f, cabinZ - cabinLen / 2f + 0.06f),
                new Vector3(0.09f, cabinH, 0.09f), color, false);
            U.Box(suspFb.transform, "Macaneta", new Vector3(sx * 1.18f, 0.72f, cabinZ - 0.35f),
                new Vector3(0.05f, 0.06f, 0.34f), dark, false);
        }
        // Motorista-silhueta dentro da cabine (so renderiza perto - ver UpdateCarLights)
        var drv = new GameObject("MotoristaSilhueta"); drv.transform.SetParent(suspFb.transform, false);
        drv.transform.localPosition = new Vector3(-0.38f, 0.78f, cabinZ + 0.25f);
        U.Box(drv.transform, "TroncoMotorista", new Vector3(0, 0.28f, 0), new Vector3(0.42f, 0.55f, 0.26f),
            new Color(0.25f, 0.3f, 0.5f), false);
        U.Sph(drv.transform, "CabecaMotorista", new Vector3(0, 0.72f, 0), 0.2f, new Color(0.92f, 0.72f, 0.56f));
        // Faixa esportiva so no jogador/ambulancia
        if (sporty)
        {
            U.Box(suspFb.transform, "Faixa", new Vector3(0, 0.83f, 0.55f), new Vector3(0.46f, 0.05f, 3.1f), Color.white, false);
            U.Box(suspFb.transform, "Aerofolio", new Vector3(0, 1.08f, -2.02f), new Vector3(1.8f, 0.09f, 0.42f), dark, false);
            foreach (float sx in new[] { -0.7f, 0.7f })
                U.Box(suspFb.transform, "SuporteAero", new Vector3(sx, 0.9f, -2.02f), new Vector3(0.09f, 0.32f, 0.09f), dark, false);
        }
        U.Box(suspFb.transform, "ParaChoqueD", new Vector3(0, 0.34f, 2.18f), new Vector3(1.9f, 0.34f, 0.2f), dark, false);
        U.Box(suspFb.transform, "ParaChoqueT", new Vector3(0, 0.34f, -2.18f), new Vector3(1.9f, 0.34f, 0.2f), dark, false);
        U.Box(suspFb.transform, "Placa", new Vector3(0, 0.42f, -2.3f), new Vector3(0.62f, 0.2f, 0.04f), Color.white, false);
        foreach (float sx in new[] { -0.62f, 0.62f })
        {
            // Farois com brilho + setas ambar nos cantos (frente e tras)
            U.Sph(suspFb.transform, "Farol", new Vector3(sx, 0.68f, 2.14f), 0.16f, new Color(1f, 0.96f, 0.78f), 1.5f);
            U.Box(suspFb.transform, "SetaF", new Vector3(sx * 1.42f, 0.62f, 2.12f), new Vector3(0.2f, 0.16f, 0.08f),
                new Color(1f, 0.62f, 0.1f), false);
            U.Box(suspFb.transform, "Lanterna", new Vector3(sx, 0.66f, -2.16f), new Vector3(0.44f, 0.18f, 0.08f),
                new Color(0.85f, 0.1f, 0.1f), false);
            U.Box(suspFb.transform, "SetaT", new Vector3(sx * 1.42f, 0.66f, -2.16f), new Vector3(0.2f, 0.16f, 0.08f),
                new Color(1f, 0.62f, 0.1f), false);
            U.Box(suspFb.transform, "Espelho", new Vector3(sx * 1.66f, 1.02f, cabinZ + cabinLen / 2f - 0.25f),
                new Vector3(0.26f, 0.18f, 0.1f), color, false);
        }
        // Rodas salientes com pneu grosso e aro
        foreach (float sx in new[] { -0.94f, 0.94f }) foreach (float sz in new[] { 1.42f, -1.42f })
        {
            var pivot = new GameObject(sz > 0 ? "PivoD" : "PivoT").transform;
            pivot.SetParent(suspFb.transform, false); pivot.localPosition = new Vector3(sx, 0.38f, sz);
            var wheel = U.Cyl(pivot, "Roda", Vector3.zero, 0.38f, 0.34f, new Color(0.06f, 0.06f, 0.07f), false);
            wheel.transform.rotation = Quaternion.Euler(0, 0, 90f);
            var hub = U.Cyl(pivot, "Calota", new Vector3(sx > 0 ? 0.18f : -0.18f, 0, 0), 0.2f, 0.05f,
                new Color(0.85f, 0.86f, 0.9f), false);
            hub.transform.rotation = Quaternion.Euler(0, 0, 90f);
            var arch = U.Box(suspFb.transform, "ParaLama", new Vector3(sx, 0.78f, sz),
                new Vector3(0.16f, 0.18f, 1.05f), dark, false);
            arch.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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
            var leg = City.Route(from, City.Checkpoints[i], jitter, rnd, used, RouteCongestionPenalty);
            City.AddPathEdges(leg, used);
            Route.AddRange(leg);
            from = City.Checkpoints[i];
        }
        var last = City.Route(from, City.FinishPos, jitter, rnd, used, RouteCongestionPenalty);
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
            Game.State == GameState.Countdown) // V10: todos travados ate o verde (playtest: 74 km/h no countdown)
        {
            Speed = Mathf.MoveTowards(Speed, 0f, 18f * dt);
        }
        else if (IsPlayer && Game.AutoDrive && Game.RaceStarted) DriveAI(dt);
        else if (IsPlayer) DrivePlayer(dt);
        else if (IsAmbulance || IsRescue) DriveAmbulance(dt);
        else if (raceRunning || Game.State == GameState.Countdown) DriveAI(dt);
        else Speed = Mathf.MoveTowards(Speed, 0f, 18f * dt);

        Vector3 v = transform.forward * Speed;
        rb.velocity = new Vector3(v.x, rb.velocity.y, v.z);
        rb.angularVelocity = Vector3.zero;
        if (transform.position.y < -0.8f) { transform.position = new Vector3(transform.position.x, 0.4f, transform.position.z); rb.velocity = new Vector3(rb.velocity.x, 0f, rb.velocity.z); } // V10.1 rede de seguranca: nunca afundar pelo chao
        UpdateVisualFluid(dt);
        if (visualRoot == null || visualRoot.activeSelf)
        {
            UpdateCarLights();
            foreach (var w in wheels) w.Rotate(transform.right, Speed * dt * 140f, Space.World);
            foreach (var p in frontPivots) p.localRotation = Quaternion.Euler(0, SteerVisual * 28f, 0);
        }

        // Autodrive (simulacao): bonus de vermelho pelo mesmo caminho dos
        // bots (o Rules do jogador manual continua valendo p/ o Wagner).
        if (IsPlayer && Game.AutoDrive && Game.RaceStarted && Phase == FuelPhase.None)
        {
            int node, approach;
            if (City.CrossedStopLine(prevPos, transform.position, Forward, Speed, out node, out approach))
            {
                RedCrossings++;
                int ls = City.LightStateForApproach(node, approach);
                if (Game.TestMode != null)
                    Game.TestLogLine("RED_CROSS node=" + node + " approach=" + approach +
                        " light=" + ls + " state=" + RedBonus.StateOf(node, approach));
                if (RedBonus.Tick(node, approach, ls, false, true, dt))
                    Game.AddScore(Game.ScoreStopRed, "Parou no vermelho e atravessou no verde");
            }
        }
        // Bot que fura o vermelho da PROPRIA aproximacao perde pontos (regra real, nao sorteio)
        if (IsBot && Game.RaceStarted && Phase == FuelPhase.None)
        {
            int node, approach;
            if (City.CrossedStopLine(prevPos, transform.position, Forward, Speed, out node, out approach))
            {
                int ls = City.LightStateForApproach(node, approach);
                if (ls == 2) Game.BotScore(this, -50, "furou o sinal vermelho");
                if (RedBonus.Tick(node, approach, ls, false, true, dt))
                    Game.BotScore(this, Game.ScoreStopRed, "parou no sinal vermelho e atravessou no verde");
            }
        }
        // Bot tambem paga calcada (mesma regra do jogador, V6.1).
        if (sidewalkCd > 0f) sidewalkCd -= dt;
        if (IsBot && Game.RaceStarted && Phase == FuelPhase.None &&
            Mathf.Abs(Speed) > 3.5f && City.IsOnSidewalk(transform.position))
        {
            sidewalkTimer += dt;
            if (sidewalkTimer > 1.2f && sidewalkCd <= 0f)
            {
                Game.BotScore(this, -30, "dirigindo na calcada");
                sidewalkCd = 8f; sidewalkTimer = 0f;
            }
        }
        else sidewalkTimer = Mathf.Max(0f, sidewalkTimer - dt * 2f);
        prevPos = transform.position;
    }

    // ---------- V6: suspensao visual, escapamento, marcas, culling ----------
    void BuildExhaust()
    {
        var go = new GameObject("Escapamento");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0.55f, 0.28f, -2.25f);
        exhaust = go.AddComponent<ParticleSystem>();
        var main = exhaust.main;
        main.startLifetime = 0.85f; main.startSpeed = 1.6f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.34f);
        main.startColor = new Color(0.82f, 0.84f, 0.88f, 0.32f);
        main.maxParticles = 90; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = exhaust.emission; emission.rateOverTime = 0f;
        var shape = exhaust.shape; shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 14f; shape.radius = 0.06f;
        go.transform.localRotation = Quaternion.Euler(0, 180f, 0);
        var vel = exhaust.velocityOverLifetime; vel.enabled = true;
        vel.y = new ParticleSystem.MinMaxCurve(0.55f);
        var size = exhaust.sizeOverLifetime; size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.45f, 1f, 2.1f));
        var col = exhaust.colorOverLifetime; col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(0.82f, 0.84f, 0.88f), 0f), new GradientColorKey(new Color(0.9f, 0.91f, 0.94f), 1f) },
            new[] { new GradientAlphaKey(0.34f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.material = U.SmokeMaterial();
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
    }

    void UpdateVisualFluid(float dt)
    {
        // Culling: trafego longe nao renderiza nem anima detalhe (logica segue).
        cullTimer -= dt;
        if (cullTimer <= 0f)
        {
            cullTimer = 0.45f;
            if (visualRoot != null && Game.Player != null && !IsPlayer)
            {
                float d = Vector3.Distance(transform.position, Game.Player.transform.position);
                bool show = d < 205f || IsRacer || IsAmbulance || IsRescue;
                if (visualRoot.activeSelf != show) visualRoot.SetActive(show);
            }
        }
        // Suspensao: rolagem na curva + mergulho na freada + balanco na
        // aceleracao, amortecidos (separado da fisica).
        float accel = dt > 0f ? (Speed - prevSpeed) / dt : 0f;
        prevSpeed = Speed;
        float targetRoll = Mathf.Clamp(-SteerVisual * Mathf.Abs(Speed) * 0.16f, -3.4f, 3.4f);
        float targetPitch = Mathf.Clamp(-accel * 0.22f, -2.6f, 2.6f);
        suspRoll = Mathf.Lerp(suspRoll, targetRoll, dt * 5.5f);
        suspPitch = Mathf.Lerp(suspPitch, targetPitch, dt * 5f);
        if (suspRoot != null)
        {
            float bob = Mathf.Sin(Time.time * 9f + transform.position.x) * 0.012f *
                        Mathf.Clamp01(Mathf.Abs(Speed) / 12f);
            suspRoot.localRotation = Quaternion.Euler(suspPitch, 0, suspRoll);
            suspRoot.localPosition = new Vector3(0, bob, 0);
        }
        // Fumaca do escapamento conforme esforco
        if (exhaust != null)
        {
            var emission = exhaust.emission;
            float effort = Mathf.Clamp01(Mathf.Abs(accel) / 9f + Mathf.Abs(Speed) / 42f);
            emission.rateOverTime = (Game.State == GameState.Menu) ? 0f : 3f + effort * 26f;
        }
        // Marcas de pneu em derrapagem (jogador e bots, pool reutilizado)
        if (IsRacer && Mathf.Abs(Speed) > 8.5f &&
            (HandbrakeOn || Mathf.Abs(SteerVisual) > 0.72f))
            SkidMarks.Emit(transform);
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
        HandbrakeOn = handbrake;
        BrakeLightOn = canDrive && (throttle < -0.05f || handbrake) && Speed > 0.5f;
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
        if (Fuel <= 0.5f) return; // sem gasolina: quem resolve e o socorro (Game.UpdateRescue)
        fuelCheckTimer -= dt;
        if (fuelCheckTimer > 0f) return;
        fuelCheckTimer = 1f;
        // Se da p/ terminar com o que tem, nao para.
        if (RemainingDistance() * FuelPerMeter * 1.15f < Fuel - 2f) return; // da p/ terminar: nao para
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
                    BuildCircuitRoute(IsBot ? RouteJitter : 0f);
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

    bool RaceStartedFlag() { return Game.RaceStarted; }
    void FollowRoute(float dt, bool toStation)
    {
        // Watchdog: rota esgotada sem terminar (ex.: socorro no meio do
        // caminho p/ o posto) retoma o circuito do checkpoint atual.
        if (!toStation && IsRacer && Phase == FuelPhase.None && !Finished && WpIndex >= Route.Count)
            BuildCircuitRoute(RouteJitter);
        if (WpIndex >= Route.Count)
        {
            if (IsTraffic) WpIndex = 0;
            else { Speed = Mathf.MoveTowards(Speed, 0f, 10f * dt); return; }
        }
        Vector3 wp = Route[WpIndex];
        // Watchdog de progresso do corredor: sem avancar waypoint por 45s
        // (circulando quarteirao / rastejando em fila eterna) reposiciona
        // no waypoint atual. Nunca prende a corrida.
        if (IsRacer && RaceStartedFlag())
        {
            if (WpIndex != lastWpSeen) { lastWpSeen = WpIndex; wpProgressTimer = 0f; }
            else
            {
                wpProgressTimer += dt;
                if (wpProgressTimer > 45f)
                {
                    wpProgressTimer = 0f;
                    Vector3 dirP = wp - transform.position; dirP.y = 0f;
                    if (dirP.magnitude < 1f) dirP = transform.forward;
                    transform.position = wp + City.RightOf(dirP.normalized) * 3.1f + Vector3.up * 0.4f;
                    Speed = CruiseSpeed * 0.5f;
                }
            }
        }
        Vector3 to = wp - transform.position; to.y = 0f;
        float dist = to.magnitude;
        bool lastWp = WpIndex >= Route.Count - 1;
        float arriveR = (toStation && lastWp) ? 1.8f : IsRacer ? 3.2f : 5.5f;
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
        float laneBase = IsRacer ? 1.8f : 3.1f;
        float laneOff = laneFlipTimer > 0f ? -laneBase : laneBase;
        Vector3 target = (toStation && lastWp) ? wp : wp + City.RightOf(dir) * laneOff;
        // Pure-pursuit na faixa (V6.1): mira um ponto a frente sobre o
        // segmento da rota, nao so o waypoint distante. Sem isso o carro
        // cortava esquina pela calcada/loja e tomava multa/batida.
        if (IsRacer && !toStation && WpIndex > 0 && dist > 10f)
        {
            Vector3 a = Route[WpIndex - 1]; a.y = 0f;
            Vector3 b = wp; b.y = 0f;
            Vector3 seg = b - a;
            if (seg.sqrMagnitude > 100f)
            {
                Vector3 segDir = seg.normalized;
                Vector3 pos = transform.position; pos.y = 0f;
                float along = Mathf.Clamp(Vector3.Dot(pos - a, segDir), 0f, seg.magnitude);
                Vector3 look = a + segDir * Mathf.Min(seg.magnitude, along + 13f)
                    + City.RightOf(segDir) * laneOff;
                target = look;
            }
        }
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
        transform.rotation = Quaternion.Euler(0, yaw + Mathf.Clamp(diff, -TurnRate * dt, TurnRate * dt), 0);
        SteerVisual = Mathf.Clamp(diff / 40f, -1f, 1f);

        float targetSpeed = CruiseSpeed;
        if (inChicane) targetSpeed = Mathf.Min(targetSpeed, 6.5f);
        // Transito intenso: NPC anda bem devagar e forma fila; corredor tambem sente.
        if (City.InCongestion(transform.position))
            targetSpeed = Mathf.Min(targetSpeed, IsTraffic ? 7.6f : CongestionCap);
        if (IsRacer) // IA respeita o limite da via conforme o perfil do piloto
            targetSpeed = Mathf.Min(targetSpeed, City.SpeedLimitAt(transform.position) * LegalFactor / 3.6f);
        if (Mathf.Abs(diff) > 35f) targetSpeed = Mathf.Min(targetSpeed, CornerSharp);
        else if (Mathf.Abs(diff) > 15f) targetSpeed = Mathf.Min(targetSpeed, CornerGentle);
        // Antecipa a curva do proximo waypoint: sem isso o carro cortava a
        // esquina pela calcada/loja (multa + batida) no autodrive.
        if (IsRacer && WpIndex + 1 < Route.Count && dist < 22f)
        {
            Vector3 nextDir = Route[WpIndex + 1] - wp; nextDir.y = 0f;
            if (nextDir.sqrMagnitude > 1f &&
                Vector3.Angle(dir, nextDir.normalized) > 25f)
                targetSpeed = Mathf.Min(targetSpeed, CornerSharp + dist * 0.30f);
        }
        if (toStation && lastWp && dist < 14f) targetSpeed = Mathf.Min(targetSpeed, 4.5f);
        if (IsRacer && Fuel <= 0f) { targetSpeed = Phase == FuelPhase.ToStation ? 3.5f : 0f; HazardOn = true; } // sem gasolina: pisca-alerta

        bool stoppingAtRed = false;
        // Semaforo da PROPRIA aproximacao: para antes da linha no vermelho.
        int node = City.NearestNode(wp);
        Vector3 nodePos = City.NodePos(node);
        float distNode = Vector3.Distance(new Vector3(transform.position.x, 0, transform.position.z), nodePos);
        bool wpIsNode = Vector3.Distance(wp, nodePos) < 1f;
        if (wpIsNode && distNode > City.StopLineDist + 0.2f && distNode < 36f)
        {
            int approach = Mathf.Abs(dir.z) > Mathf.Abs(dir.x) ? (dir.z > 0 ? 0 : 1) : (dir.x > 0 ? 2 : 3);
            int light = City.LightStateForApproach(node, approach);
            if (light == 0)
            {
                int gk = node * 4 + approach + City.LightCycleIndex() * 1000;
                lightObeyDecided.Remove(gk); lightObeyYes.Remove(gk);
                // ciclo anterior tambem (a chave muda na virada do relogio)
                int gk2 = node * 4 + approach + (City.LightCycleIndex() - 1) * 1000;
                lightObeyDecided.Remove(gk2); lightObeyYes.Remove(gk2);
            }
            if (light == 2 || (light == 1 && distNode > City.StopLineDist + 6f))
            {
                bool obey = true;
                if (IsBot || (IsPlayer && Game.AutoDrive))
                {
                    int key = node * 4 + approach + City.LightCycleIndex() * 1000;
                    if (!lightObeyDecided.Contains(key))
                    {
                        lightObeyDecided.Add(key);
                        if (rnd.NextDouble() < Compliance) lightObeyYes.Add(key);
                    }
                    obey = lightObeyYes.Contains(key);
                    // Bonus so ao atravessar no verde depois de esperar (tracker V5)
                    if (obey && (IsBot || (IsPlayer && Game.AutoDrive)))
                    {
                        RedWaitTicks++;
                        if (light == 2 && Mathf.Abs(Speed) < 0.5f && distNode < 20f) RedStopTicks++;
                        int before = RedBonus.StateOf(node, approach);
                        RedBonus.Tick(node, approach, light,
                            light == 2 && Mathf.Abs(Speed) < 0.5f && distNode < 20f, false, dt);
                        if (IsPlayer && Game.TestMode != null && before != 1 &&
                            RedBonus.StateOf(node, approach) == 1)
                            Game.TestLogLine("RED_WAITING node=" + node + " approach=" + approach);
                    }
                }
                if (obey)
                {
                    stoppingAtRed = true;
                    // Freada antecipada conforme a velocidade (V6.1): a
                    // formula antiga so comecava a 19 m e com freio humano
                    // o bot atravessava a linha no vermelho e tomava -50
                    // mesmo "obedecendo". Agora mira parar antes da linha.
                    float distToStop = Mathf.Max(0f, distNode - (City.StopLineDist + 4.5f));
                    float stopSpeed = Mathf.Sqrt(2f * Mathf.Max(BrakeRate, 6f) * distToStop);
                    targetSpeed = Mathf.Min(targetSpeed, Mathf.Clamp(stopSpeed, 0f, CruiseSpeed));
                }
            }
        }
        // Cautela de corredor perto do trafego (V6.1): freia antes de
        // alcancar o NPC e reduz em cruzamento com carro atravessando.
        // Antes o autodrive tomava 14 acidentes/corrida (-700) e os bots
        // nao pagavam acidente nenhum: placar impossivel de disputar.
        if (IsRacer)
        {
            foreach (var other in Game.AllCars)
            {
                if (other == this || !(other.IsTraffic || (IsPlayer && Game.AutoDrive && other.IsBot))) continue;
                Vector3 d = other.transform.position - transform.position;
                float ahead = Vector3.Dot(transform.forward, d);
                float lateral = Mathf.Abs(Vector3.Dot(City.RightOf(transform.forward), d));
                float gapCare = (IsPlayer && Game.AutoDrive) ? 26f : 15f;
                if (ahead > 0.5f && ahead < gapCare && lateral < 2.8f)
                    targetSpeed = Mathf.Min(targetSpeed,
                        Mathf.Max(0f, Mathf.Abs(other.Speed) - 1f + Mathf.Max(0f, ahead - 12f) * 0.35f));
                else if (d.magnitude < 11f && ahead > 2f &&
                         Mathf.Abs(Vector3.Dot(transform.forward, other.Forward)) < 0.5f)
                    targetSpeed = Mathf.Min(targetSpeed, (IsPlayer && Game.AutoDrive) ? 3f : 5f);
            }
            // Pedestre na frente (faixa/bloqueio): para e da passagem.
            foreach (var rig in Peds.Rigs)
            {
                if (rig == null || rig.Gone || rig.Fallen || rig.IsDriver || !rig.Go.activeSelf) continue;
                Vector3 d = rig.Go.transform.position - transform.position;
                float ahead = Vector3.Dot(transform.forward, d);
                float lateral = Mathf.Abs(Vector3.Dot(City.RightOf(transform.forward), d));
                if (ahead > 1f && ahead < 18f && lateral < 3.5f)
                    targetSpeed = Mathf.Min(targetSpeed,
                        (IsPlayer && Game.AutoDrive && ahead < 12f) ? 0f
                        : Mathf.Max(0f, (ahead - 7f) * 0.6f));
            }
        }
        // Nao bater no carro da frente (so quem vai no MESMO sentido; sentido
        // contrario na outra faixa nao pode travar os dois - deadlock)
        foreach (var other in Game.AllCars)
        {
            if (other == this || other.IsAmbulance) continue;
            if (Vector3.Dot(transform.forward, other.Forward) < 0.5f) continue;
            Vector3 d = other.transform.position - transform.position;
            float gap = other.CarType == "bus" ? 11.5f : other.CarType == "truck" ? 9.5f : 7.2f;
            float ahead = Vector3.Dot(transform.forward, d);
            float lateral = Mathf.Abs(Vector3.Dot(City.RightOf(transform.forward), d));
            // Corredor ultrapassa a fila do transito: so freia de verdade
            // bem perto do NPC (senao a fila do sinal prende a corrida).
            if (IsRacer && other.IsTraffic && ahead > 8.5f) continue;
            if (ahead > 0.5f && ahead < gap && lateral < 1.7f)
                targetSpeed = Mathf.Min(targetSpeed, d.magnitude > gap * 0.62f ? Mathf.Max(2.2f, Mathf.Abs(other.Speed)) : Mathf.Max(0f, Mathf.Abs(other.Speed) - 1f));
        }
        // Anti-travamento: parado em fila/cone (sem ser sinal vermelho) ->
        // muda de faixa, desloca p/ o lado livre e retoma (nunca fica preso).
        if (!stoppingAtRed && Mathf.Abs(Speed) < (IsRacer ? 2.6f : 1.6f) && Game.RaceStarted &&
            (targetSpeed < 0.8f || targetSpeed > 2f))
        {
            stuckTimer += dt;
            if (stuckTimer > (IsRacer ? 5f : 3.5f))
            {
                stuckTimer = 0f; laneFlipTimer = 9f; stuckFlips++;
                // NPC travado de vez longe do jogador: respawn adiante na
                // propria rota (pool fora da visao - Claude/Gemini), sem
                // deadlock eterno prendendo os corredores atras.
                if (IsRacer && stuckFlips >= 4 && Route != null && WpIndex < Route.Count)
                {
                    // Corredor preso de verdade (fila eterna/entrada do posto
                    // bloqueada): watchdog reposiciona no proximo waypoint da
                    // rota. So dispara apos ~20s parado fora do sinal.
                    stuckFlips = 0;
                    Vector3 wpR = Route[WpIndex];
                    Vector3 dirR = wpR - transform.position; dirR.y = 0f;
                    if (dirR.magnitude < 1f) dirR = transform.forward;
                    transform.position = wpR + City.RightOf(dirR.normalized) * 3.1f + Vector3.up * 0.4f;
                    Speed = CruiseSpeed * 0.5f;
                }
                else if (IsTraffic && stuckFlips >= 3 && Game.Player != null &&
                    Vector3.Distance(transform.position, Game.Player.transform.position) > 55f &&
                    Route != null && Route.Count > 4)
                {
                    stuckFlips = 0;
                    WpIndex = (WpIndex + 3) % Route.Count;
                    Vector3 wp2 = Route[WpIndex];
                    Vector3 dir2 = Route[(WpIndex + 1) % Route.Count] - wp2; dir2.y = 0f;
                    transform.position = wp2 + City.RightOf(dir2.normalized) * 3.1f + Vector3.up * 0.4f;
                    transform.rotation = Quaternion.Euler(0, Mathf.Atan2(dir2.x, dir2.z) * Mathf.Rad2Deg, 0);
                    Speed = CruiseSpeed * 0.7f;
                }
                else if (IsTraffic)
                {
                    Vector3 side = City.RightOf(transform.forward) * (laneFlipTimer > 0f ? -2.0f : 2.0f);
                    transform.position += side;
                    Speed = 3.5f;
                }
                else
                {
                    // Corredor nao teleporta p/ o lado (caia na calcada e
                    // batia): so troca de faixa pela direcao e retoma devagar.
                    Speed = Mathf.Max(Speed, 3.5f);
                }
            }
        }
        else { stuckTimer = 0f; if (Mathf.Abs(Speed) > 4f) stuckFlips = 0; }
        BrakeLightOn = targetSpeed < Speed - 1.2f && Speed > 1f;
        float accel = targetSpeed > Speed ? AccelRate : BrakeRate;
        Speed = Mathf.MoveTowards(Speed, targetSpeed, accel * dt);
    }

    void ScoreAtNode(Vector3 wp)
    {
        int node = City.NearestNode(wp);
        if (node == lastNodeScored) return;
        lastNodeScored = node;
        double roll = rnd.NextDouble();
        if (roll < EventFineChance) Game.BotScore(this, -35, "excesso de velocidade");
        else if (roll < EventFineChance + EventYieldChance) Game.BotScore(this, Game.ScoreYield, "deu passagem ao pedestre");
        else if (roll < EventFineChance + EventYieldChance + EventCleanChance) Game.BotScore(this, Game.ScoreCleanStreak, "trecho limpo, direcao exemplar");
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
        if (IsBot && crashCooldown <= 0f && !Finished && !ScoreFrozen &&
            Game.RaceStarted && Mathf.Abs(Speed) > 8f)
        {
            // Bot tambem paga acidente (mesma tabela do jogador, V6.1).
            var other = col.gameObject.GetComponent<Car>();
            if (other != null && (other.IsAmbulance || other.IsRescue)) return;
            crashCooldown = 20f;
            Speed *= 0.3f;
            if (other != null) Game.BotScore(this, -50, "acidente com " + other.DriverName);
            else if (!col.gameObject.name.StartsWith("Cone"))
                Game.BotScore(this, -25, "bateu em " + col.gameObject.name);
            return;
        }
        if (!IsPlayer || crashCooldown > 0f) return;
        var otherCar = col.gameObject.GetComponent<Car>();
        float impact = Mathf.Abs(Speed);
        if (otherCar != null && (otherCar.IsAmbulance || otherCar.IsRescue)) return;
        if (Finished || ScoreFrozen) return; // modo livre pos-chegada: sem evento/pontos
        if (impact > 6f)
        {
            crashCooldown = 2.5f;
            Speed *= 0.3f;
            Game.OnPlayerCrash(otherCar, col.gameObject.name);
        }
        else if (impact > 2.5f) Speed *= 0.45f;
    }
}
