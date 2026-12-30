using UnityEngine;
using System.Collections.Generic;

// V8 + V9 — dinamicas brasileiras e interacoes 3D flutuantes.
// V8: camelo, cachorro latindo, outdoors, aviao com faixa, policia/procurado,
//     personagens melhorados, skins/personalização, trem com passagem de nivel,
//     lombada e malabarista no semaforo.
// V9: paineis 3D flutuantes (dialogo/puzzle/prompt), velocimetro novo,
//     celular do jogador, guardas de transito, interagiveis visiveis.
// Ideias cruzadas das IAs do Wagner (Gemini/Claude/Codex): so perde pelo que
// escolheu e viu chegando; um evento grande por vez; encostar e cooperar
// sai mais barato que fugir; trem avisa antes e nunca na contagem final.
public static class Dyn
{
    // ---------- estado geral ----------
    static Transform root;
    static bool built;
    static float raceClock;
    public static string EventBanner = ""; static float bannerT;
    static AudioSource fxSrc; static AudioClip barkClip, bellClip, whistleClip, sirenClip2, planeClip;
    static void Fx(AudioClip c, float vol = 0.5f)
    { if (fxSrc != null && c != null) fxSrc.PlayOneShot(c, vol); }
    static void Banner(string txt, float seconds = 5f) { EventBanner = txt; bannerT = seconds; }

    // ---------- V8: camelo ----------
    class Vendor { public Vector3 Pos; public PersonRig Rig; public float BubbleT; public int Phrase;
        public bool Rewarded; public float HitCd; public GameObject Stall; public float FallenT; public float NearCd; }
    static List<Vendor> vendors = new List<Vendor>();
    static readonly string[] VendorPhrases = {
        "Agua gelada, 2 reais!", "Capinha de celular, chefe!", "Olha o cafezinho!",
        "Carregador turbo, so hoje!", "Bala, chiclete, amendoim!", "Guarda-chuva, vai chover!" };

    // ---------- V8: cachorro ----------
    class Dog { public GameObject Go; public Transform Tail, Head; public Vector3 Home;
        public float BarkCd, ChaseT, Phase; public bool Rewarded; public Color Col; }
    static List<Dog> dogs = new List<Dog>();
    public static int DogCount { get { return dogs.Count; } }

    // ---------- V8: outdoors / aviao ----------
    static List<Vector3> billboardPos = new List<Vector3>();
    static Transform plane; static float planeT = 55f; static int planeDir = 1;
    public static bool PlaneActive { get { return plane != null && plane.gameObject.activeSelf; } }
    static float challengeT; // desafio relampago do aviao: 20s sem multa = +100
    public static bool ChallengeActive { get { return challengeT > 0f; } }

    // ---------- V8: policia / procurado ----------
    public static int Wanted;                 // 0..3 estrelas
    static float wantedDecayT, infraWindowT; static int infraCount;
    static GameObject policeCar; static Transform policeLightR, policeLightB;
    static List<Vector3> policeRoute; static int policeWp;
    static float policeStopT, fleeTickT, policeSirenT;
    public static bool PoliceActive { get { return Wanted > 0 && policeCar != null && policeCar.activeSelf; } }
    public static Vector3 PolicePos { get { return policeCar != null ? policeCar.transform.position : Vector3.zero; } }
    static Car botWantedTarget; static float botWantedT;

    // ---------- V8: trem ----------
    static Transform train; static float trainTimer = 150f, trainX;
    static bool trainComing, trainCrossing;
    static List<Transform> gateArms = new List<Transform>();
    static List<Renderer> crossingLights = new List<Renderer>();
    // V10: z=-104 fica na faixa livre entre a borda da calcada (-107,5) e a
    // frente dos predios da fileira z=-76 (max -101). Em z=-100 a linha
    // cortava paredes/cercas/arvores (feedback do playtest). Alem de mover,
    // ClearTrainCorridor remove o que ainda intersectar o corredor.
    public const float TrainZ = -104f;
    public const float TrainCorridorHalf = 3.4f;
    public static int TrainCorridorCleared;
    // V10.1: terreno/chao NUNCA entra na limpeza do corredor. A "Grama"
    // (caixa 1700x1x1700, colisor = chao dos carros) tem altura 1 > 0,6 e
    // cruza o corredor: a V10 a destruiu e todos os carros cairam pelo
    // chao na largada (playtest 2026-12-30). Exclui por nome e por tamanho.
    static bool CorridorExempt(string nm, Bounds b)
    {
        if (nm.StartsWith("Calcada") || nm.StartsWith("MeioFio") ||
            nm.StartsWith("Rua") || nm.StartsWith("Faixa") ||
            nm.StartsWith("Trilho") || nm.StartsWith("Leito") ||
            nm.StartsWith("Dormente") || nm.StartsWith("Cancela") ||
            nm.StartsWith("BracoCancela") || nm.StartsWith("FaixaCancela") ||
            nm.StartsWith("PosteCancela") || nm.StartsWith("LuzPassagem") ||
            nm.StartsWith("Patio") || nm.StartsWith("Quadra") ||
            nm.StartsWith("LinhaQuadra") || nm.StartsWith("Caminho") ||
            nm.StartsWith("Txt_") || nm.StartsWith("Grama") ||
            nm.StartsWith("Colina") || nm.StartsWith("Nuvem") ||
            nm.StartsWith("Praca") || nm.StartsWith("Lago")) return true;
        if (b.size.x > 80f || b.size.z > 80f) return true; // terreno/rua longa
        if (b.min.y < -0.2f) return true; // chao/terreno abaixo do nivel da rua
        return false;
    }
    // Conta objetos altos intersectando o corredor do trem (teste V10).
    public static int TrainCorridorBlocked()
    {
        int n = 0;
        if (City.Root == null) return -1;
        foreach (var r in City.Root.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || !r.gameObject.activeInHierarchy) continue;
            string nm = r.gameObject.name;
            if (CorridorExempt(nm, r.bounds)) continue;
            Bounds b = r.bounds;
            if (b.size.y < 0.6f || b.min.y > 5.2f) continue; // chao ou letreiro acima do trem
            if (b.max.z > TrainZ - TrainCorridorHalf && b.min.z < TrainZ + TrainCorridorHalf &&
                b.max.x > -420f && b.min.x < 420f) n++;
        }
        return n;
    }
    static void ClearTrainCorridor()
    {
        TrainCorridorCleared = 0;
        if (City.Root == null) return;
        var kill = new List<GameObject>();
        foreach (var r in City.Root.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            string nm = r.gameObject.name;
            if (CorridorExempt(nm, r.bounds)) continue;
            Bounds b = r.bounds;
            if (b.size.y < 0.6f || b.min.y > 5.2f) continue;
            if (b.max.z > TrainZ - TrainCorridorHalf && b.min.z < TrainZ + TrainCorridorHalf &&
                b.max.x > -420f && b.min.x < 420f)
            {
                // remove o objeto de topo sob a raiz da cidade (predio/prop inteiro)
                Transform t = r.transform;
                while (t.parent != null && t.parent != City.Root) t = t.parent;
                // grupo grande (posto/predio composto): remove so a peca
                if (t.GetComponentsInChildren<Renderer>(true).Length > 6)
                    t = r.transform;
                if (!kill.Contains(t.gameObject)) kill.Add(t.gameObject);
            }
        }
        foreach (var go in kill) { Object.DestroyImmediate(go); TrainCorridorCleared++; }
    }
    static float trainWaitRewardT; static bool trainRewarded;
    public static bool TrainActive { get { return trainComing || trainCrossing; } }
    public static float TrainTimerForTest { get { return trainTimer; } }

    // ---------- V8: lombada / malabarista ----------
    static List<Vector3> speedBumps = new List<Vector3>(); static float bumpCd;
    static List<PersonRig> jugglers = new List<PersonRig>(); static float karmaT;
    public static bool KarmaActive { get { return karmaT > 0f; } }

    // ---------- V9: guardas / celular ----------
    class Guard { public PersonRig Rig; public Vector3 Pos; public float WhistleCd; public float FallenT; public float NearCd; }
    static List<Guard> guards = new List<Guard>();
    public static int GuardCount { get { return guards.Count; } }
    public static bool PhoneOpen;
    static int phoneSel; static float phoneFineCd;
    public static readonly string[] PhoneApps = {
        "GPS: posto/checkpoint", "Socorro gasolina (-150)", "Objetivo da corrida",
        "Placar ao vivo", "Personalizar (parado)", "Fechar celular" };

    // ---------- V9: painel 3D flutuante ----------
    static Transform panel3d; static TextMesh panelTitle, panelBody; static GameObject panelBox;
    static string panelKey = "";
    // Quebra de texto p/ painel 3D: largura fixa em caracteres, sem cortar palavra.
    public static string WrapText(string txt, int maxChars)
    {
        if (string.IsNullOrEmpty(txt)) return "";
        var lines = new List<string>();
        foreach (string para in txt.Split('\n'))
        {
            string line = "";
            foreach (string wd in para.Split(' '))
            {
                if (wd.Length == 0) continue;
                if (line.Length > 0 && line.Length + 1 + wd.Length > maxChars)
                { lines.Add(line); line = wd; }
                else line = line.Length > 0 ? line + " " + wd : wd;
                while (line.Length > maxChars) // palavra gigante: corta com seguranca
                { lines.Add(line.Substring(0, maxChars)); line = line.Substring(maxChars); }
            }
            lines.Add(line);
        }
        return string.Join("\n", lines.ToArray());
    }
    // Mostra painel 3D flutuante billboard num ponto do mundo (dialogo/puzzle).
    public static void ShowPanel3D(Vector3 pos, string title, string body, string key)
    {
        if (panel3d == null)
        {
            panel3d = new GameObject("Painel3D").transform;
            panelBox = U.Box(panel3d, "Caixa", Vector3.zero, Vector3.one,
                new Color(0.07f, 0.1f, 0.16f), false, 0.35f);
            var edge = U.Box(panel3d, "Moldura", new Vector3(0, 0, 0.06f), Vector3.one,
                new Color(0.2f, 0.75f, 0.95f), false, 0.8f);
            edge.name = "MolduraPainel";
            panelTitle = MakePanelText(panel3d, 0.085f, new Color(1f, 0.85f, 0.4f));
            panelBody = MakePanelText(panel3d, 0.062f, Color.white);
        }
        panel3d.gameObject.SetActive(true);
        panel3d.position = pos + Vector3.up * (3.6f + Mathf.Sin(Time.time * 2f) * 0.12f);
        if (Game.CameraForBubbles != null)
            panel3d.rotation = Game.CameraForBubbles.transform.rotation;
        if (key != panelKey)
        {
            panelKey = key;
            panelTitle.text = WrapText(title, 34);
            panelBody.text = WrapText(body, 40);
            // Dimensiona pelo texto (linhas x largura media do glifo):
            // largura fixa de quebra + altura que cresce, nunca corta.
            string[] bl = panelBody.text.Split('\n');
            int maxChars = 0; foreach (string l in bl) maxChars = Mathf.Max(maxChars, l.Length);
            int titleChars = 0;
            foreach (string l in panelTitle.text.Split('\n')) titleChars = Mathf.Max(titleChars, l.Length);
            float w = Mathf.Clamp(Mathf.Max(maxChars * 0.062f, titleChars * 0.085f) * 2.75f + 0.9f, 3.6f, 8.5f);
            float h = Mathf.Clamp(1.0f + bl.Length * 0.42f, 1.9f, 5.5f);
            panelBox.transform.localScale = new Vector3(w, h, 0.12f);
            var edge = panel3d.Find("MolduraPainel");
            if (edge != null) edge.localScale = new Vector3(w + 0.14f, h + 0.14f, 0.06f);
            panelTitle.transform.localPosition = new Vector3(0, h / 2f - 0.55f, -0.1f);
            panelBody.transform.localPosition = new Vector3(0, -0.35f, -0.1f);
        }
    }
    static TextMesh MakePanelText(Transform parent, float size, Color c)
    {
        var go = new GameObject("PainelTexto");
        go.transform.SetParent(parent, false);
        var tm = go.AddComponent<TextMesh>();
        tm.fontSize = 72; tm.characterSize = size;
        tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
        tm.color = c; tm.fontStyle = FontStyle.Bold;
        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null && mr.sharedMaterial != null) mr.sharedMaterial = U.TextDepthMaterial(mr.sharedMaterial.mainTexture);
        return tm;
    }
    public static void HidePanel3D()
    { if (panel3d != null) panel3d.gameObject.SetActive(false); panelKey = ""; }

    // Icone flutuante "!" pulsante sobre quem pode interagir (V9).
    static List<Transform> interactIcons = new List<Transform>();
    static Transform MakeIcon(Vector3 pos, string txt, Color c)
    {
        var g = new GameObject("IconeInteracao").transform;
        g.SetParent(root, false); g.position = pos;
        var disc = U.Cyl(g, "Disco", Vector3.zero, 0.34f, 0.08f, c, false);
        disc.transform.rotation = Quaternion.Euler(90, 0, 0);
        U.TextDouble(g, txt, new Vector3(0, 0, -0.02f), 0.09f, Color.white, Quaternion.identity, 0.1f);
        interactIcons.Add(g);
        return g;
    }

    // ================= BUILD =================
    public static void Build(Transform parent)
    {
        root = parent; built = true;
        vendors.Clear(); dogs.Clear(); billboardPos.Clear(); guards.Clear();
        speedBumps.Clear(); jugglers.Clear(); gateArms.Clear(); crossingLights.Clear();
        interactIcons.Clear(); Wanted = 0; PhoneOpen = false; challengeT = 0f; karmaT = 0f;
        trainTimer = 150f; trainComing = trainCrossing = false; planeT = 55f;
        var fxGo = new GameObject("DynAudio"); fxGo.transform.SetParent(parent, false);
        fxSrc = fxGo.AddComponent<AudioSource>();
        barkClip = U.Tone(320f, 0.16f, 0.7f, 180f, true);
        bellClip = U.Tone(1560f, 0.22f, 0.4f, 1560f);
        whistleClip = U.Tone(2400f, 0.35f, 0.45f, 2600f);
        sirenClip2 = U.Loop(0f, 2.8f, true);
        planeClip = U.Loop(90f, 1.4f);
        BuildVendors(); BuildDogs(); BuildBillboards(); BuildPlane();
        BuildTrain(); BuildGuards(); BuildBumpsAndJugglers(); BuildPoliceCar();
        ApplySkin();
    }
    public static void ResetRace()
    {
        Wanted = 0; infraCount = 0; challengeT = 0f; karmaT = 0f; PhoneOpen = false;
        trainTimer = Mathf.Max(trainTimer, 120f); // trem nao cai na largada
        if (policeCar != null) policeCar.SetActive(false);
        foreach (var v in vendors) { v.Rewarded = false; }
        foreach (var d in dogs) { d.Rewarded = false; d.Go.transform.position = d.Home; }
        HidePanel3D();
    }

    static void BuildVendors()
    {
        // Barracas em calcadas movimentadas (Centro/Comercial), meio da quadra,
        // nunca apos esquina cega e sempre com faixa livre p/ desviar.
        Vector3[] spots = {
            new Vector3(47.7f, 0, 228f), new Vector3(-47.7f, 0, -76f),
            new Vector3(123.7f, 0, -47.7f), new Vector3(-199.7f, 0, -28.3f),
            new Vector3(28.3f, 0, 275.7f), new Vector3(-123.7f, 0, 123.7f) };
        Color[] awning = { new Color(0.95f,0.5f,0.15f), new Color(0.2f,0.65f,0.9f),
            new Color(0.9f,0.25f,0.3f), new Color(0.3f,0.8f,0.4f),
            new Color(0.95f,0.8f,0.2f), new Color(0.7f,0.4f,0.95f) };
        for (int i = 0; i < spots.Length; i++)
        {
            Vector3 p = spots[i];
            var stall = new GameObject("BarracaCamelo").transform;
            stall.SetParent(root, false); stall.position = p;
            stall.rotation = Quaternion.Euler(0, i % 2 == 0 ? -90f : 90f, 0);
            U.Box(stall, "Balcao", new Vector3(0, 0.55f, 0), new Vector3(2.6f, 1.1f, 1.1f),
                new Color(0.55f, 0.38f, 0.24f), false);
            var roof = U.Box(stall, "ToldoCamelo", new Vector3(0, 2.35f, 0),
                new Vector3(3.1f, 0.14f, 1.9f), awning[i], false);
            roof.transform.rotation = Quaternion.Euler(10f, 0, 0);
            for (int k = 0; k < 5; k++)
                U.Box(stall, "Mercadoria", new Vector3(-1f + k * 0.5f, 1.25f, 0.2f),
                    new Vector3(0.34f, 0.3f, 0.34f), awning[(i + k) % awning.Length], false);
            U.Cyl(stall, "PosteBarraca", new Vector3(-1.4f, 1.1f, 0.7f), 0.05f, 2.2f,
                new Color(0.4f, 0.4f, 0.42f), false);
            U.Cyl(stall, "PosteBarraca", new Vector3(1.4f, 1.1f, 0.7f), 0.05f, 2.2f,
                new Color(0.4f, 0.4f, 0.42f), false);
            var rig = Peds.BuildPerson(root, p + new Vector3(0, 0, 1.6f),
                awning[i], new Color(0.25f, 0.25f, 0.35f), 180);
            rig.IsCrowd = true; rig.HomePos = rig.Go.transform.position;
            MakeIcon(p + Vector3.up * 3.1f, "!", new Color(0.98f, 0.6f, 0.12f));
            City.RegisterProp("barraca_camelo", p);
            vendors.Add(new Vendor { Pos = p, Rig = rig, Stall = stall.gameObject, Phrase = i });
        }
    }

    static void BuildDogs()
    {
        Vector3[] spots = {
            new Vector3(275.7f, 0, 228f), new Vector3(199.7f, 0, 275.7f),   // Parque
            new Vector3(-275.7f, 0, -228f), new Vector3(-123.7f, 0, -275.7f), // Residencial
            new Vector3(47.7f, 0, 76f), new Vector3(-47.7f, 0, 228f),
            new Vector3(275.7f, 0, -123.7f), new Vector3(-275.7f, 0, 76f) };
        Color[] cols = { new Color(0.75f,0.55f,0.35f), new Color(0.25f,0.22f,0.2f),
            Color.white, new Color(0.85f,0.7f,0.45f) };
        for (int i = 0; i < spots.Length; i++)
        {
            var go = new GameObject("Cachorro").transform;
            go.SetParent(root, false); go.position = spots[i];
            Color c = cols[i % cols.Length];
            U.Box(go, "CorpoCao", new Vector3(0, 0.48f, 0), new Vector3(0.42f, 0.42f, 0.85f), c, false);
            var head = new GameObject("CabecaCao").transform;
            head.SetParent(go, false); head.localPosition = new Vector3(0, 0.72f, 0.52f);
            U.Sph(head, "Focinho", Vector3.zero, 0.24f, c);
            U.Box(head, "Orelha", new Vector3(-0.16f, 0.2f, -0.05f), new Vector3(0.12f, 0.26f, 0.06f),
                c * 0.7f, false);
            U.Box(head, "Orelha", new Vector3(0.16f, 0.2f, -0.05f), new Vector3(0.12f, 0.26f, 0.06f),
                c * 0.7f, false);
            U.Sph(head, "Nariz", new Vector3(0, -0.04f, 0.24f), 0.07f, Color.black);
            var tail = new GameObject("Rabo").transform;
            tail.SetParent(go, false); tail.localPosition = new Vector3(0, 0.62f, -0.45f);
            U.Box(tail, "RaboMesh", new Vector3(0, 0.18f, -0.1f), new Vector3(0.1f, 0.45f, 0.1f), c, false);
            foreach (float sx in new[] { -0.15f, 0.15f })
                foreach (float sz in new[] { -0.3f, 0.3f })
                    U.Cyl(go, "Pata", new Vector3(sx, 0.18f, sz), 0.07f, 0.36f, c * 0.85f, false);
            // coleira colorida: cachorro de rua bem cuidado da vizinhanca
            U.Cyl(go, "Coleira", new Vector3(0, 0.66f, 0.42f), 0.2f, 0.09f,
                new Color(0.9f, 0.2f, 0.25f), false);
            dogs.Add(new Dog { Go = go.gameObject, Tail = tail, Head = head,
                Home = spots[i], Col = c, Phase = i * 1.7f });
            City.RegisterProp("cachorro", spots[i]);
        }
    }

    static void BuildBillboards()
    {
        // Outdoors ficticios engracados (sem marca real), dupla-face, alguns
        // luminosos. Longe de semaforo/placa oficial p/ nao confundir.
        string[] ads = {
            "PASTEL DA ESQUINA\nfrito na hora!", "AUTOESCOLA BOA DIRECAO\npasse de primeira",
            "OFICINA DO ZE\nfreio revisado, vida longa", "SORVETE GELADO\n2 bolas pelo preco de 3",
            "BANCO DO BAIRRO\njuros baixinhos*", "PIZZA VELOZ\nchega antes do sinal abrir",
            "ACADEMIA FORTE\nprimeira semana gratis", "MERCADINHO ECONOMIA\ntudo fresquinho",
            "LAVA-CAR BRILHO\nseu carro novo de novo", "RADIO TRANSITO FM\nso noticia boa" };
        Vector3[] spots = {
            new Vector3(85f, 0, -85f), new Vector3(-85f, 0, 161f), new Vector3(237f, 0, -9f),
            new Vector3(-237f, 0, -161f), new Vector3(9f, 0, 237f), new Vector3(161f, 0, 85f),
            new Vector3(-161f, 0, -237f), new Vector3(313f, 0, 161f),
            new Vector3(-313f, 0, 9f), new Vector3(85f, 0, -313f) };
        Color[] bg = { new Color(0.98f,0.75f,0.2f), new Color(0.25f,0.6f,0.95f),
            new Color(0.95f,0.45f,0.25f), new Color(0.55f,0.85f,0.95f),
            new Color(0.3f,0.8f,0.45f), new Color(0.9f,0.3f,0.35f),
            new Color(0.65f,0.45f,0.95f), new Color(0.98f,0.85f,0.4f),
            new Color(0.35f,0.75f,0.85f), new Color(0.95f,0.6f,0.85f) };
        for (int i = 0; i < spots.Length; i++)
        {
            Vector3 p = spots[i];
            var g = new GameObject("Outdoor").transform;
            g.SetParent(root, false); g.position = p;
            g.rotation = Quaternion.Euler(0, (i * 53) % 180, 0);
            U.Cyl(g, "PosteOutdoor", new Vector3(-2.6f, 3f, 0), 0.16f, 6f,
                new Color(0.35f, 0.36f, 0.4f), false);
            U.Cyl(g, "PosteOutdoor", new Vector3(2.6f, 3f, 0), 0.16f, 6f,
                new Color(0.35f, 0.36f, 0.4f), false);
            bool lit = i % 3 == 0;
            U.Box(g, "PainelOutdoor", new Vector3(0, 7.6f, 0), new Vector3(9f, 3.6f, 0.3f),
                bg[i], false, lit ? 0.55f : 0.08f);
            U.TextDouble(g, ads[i], new Vector3(0, 7.6f, 0), 0.16f,
                Color.white, Quaternion.identity, 0.2f);
            billboardPos.Add(p);
        }
    }

    static void BuildPlane()
    {
        var g = new GameObject("Aviao").transform;
        g.SetParent(root, false);
        Color white = new Color(0.95f, 0.96f, 0.98f), blue = new Color(0.15f, 0.45f, 0.9f);
        var body = U.Cyl(g, "Fuselagem", Vector3.zero, 1.6f, 22f, white, false);
        body.transform.rotation = Quaternion.Euler(90, 0, 0);
        U.Sph(g, "Nariz", new Vector3(0, 0, 11f), 1.6f, white);
        U.Box(g, "Asa", new Vector3(0, -0.4f, 0.5f), new Vector3(26f, 0.35f, 3.4f), blue, false);
        U.Box(g, "Cauda", new Vector3(0, 2.2f, -10.5f), new Vector3(0.35f, 4.6f, 2.6f), blue, false);
        U.Box(g, "Estabilizador", new Vector3(0, 0.6f, -10.5f), new Vector3(9f, 0.3f, 2f), blue, false);
        foreach (float sx in new[] { -6f, 6f })
        {
            var eng = U.Cyl(g, "Motor", new Vector3(sx, -1.4f, 1.6f), 0.85f, 3f,
                new Color(0.3f, 0.32f, 0.36f), false);
            eng.transform.rotation = Quaternion.Euler(90, 0, 0);
        }
        // Faixa de propaganda atras (Desafio Relampago)
        var banner = U.Box(g, "FaixaAviao", new Vector3(0, -1.2f, -30f),
            new Vector3(0.12f, 3.2f, 30f), new Color(0.98f, 0.8f, 0.2f), false, 0.4f);
        U.TextDouble(g, "DESAFIO: 20s sem multa = +100", new Vector3(0, -1.2f, -30f),
            0.13f, new Color(0.15f, 0.1f, 0.05f), Quaternion.Euler(0, 90, 0), 0.1f);
        g.position = new Vector3(-900f, 150f, -120f);
        g.gameObject.SetActive(false);
        plane = g;
    }

    static void BuildTrain()
    {
        ClearTrainCorridor(); // V10: nenhum predio/prop no corredor
        // Linha leste-oeste em z=TrainZ (entre quadras, cruza as ruas NS).
        // Trilhos + dormentes + passagens de nivel com cancela/luzes nas ruas.
        var railMat = new Color(0.45f, 0.46f, 0.5f);
        foreach (float off in new[] { -0.75f, 0.75f })
            U.Box(root, "Trilho", new Vector3(0, 0.14f, TrainZ + off),
                new Vector3(900f, 0.16f, 0.14f), railMat, false);
        U.Box(root, "LeitoTrem", new Vector3(0, 0.05f, TrainZ),
            new Vector3(900f, 0.1f, 3.4f), new Color(0.42f, 0.38f, 0.34f), false);
        for (float x = -440f; x <= 440f; x += 4f)
            U.Box(root, "Dormente", new Vector3(x, 0.09f, TrainZ),
                new Vector3(0.5f, 0.08f, 2.6f), new Color(0.35f, 0.26f, 0.18f), false);
        foreach (float c in City.Coords)
        {
            // placa cruz de Santo Andre + luzes + cancela dos dois lados
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 p = new Vector3(c + side * (City.RoadW / 2f + 1.2f), 0, TrainZ - 2.2f);
                U.Cyl(root, "PosteCancela", p + Vector3.up * 1.6f, 0.09f, 3.2f,
                    new Color(0.85f, 0.85f, 0.88f), false);
                var lamp = U.Sph(root, "LuzPassagem", p + Vector3.up * 3.3f, 0.22f,
                    new Color(0.4f, 0.08f, 0.08f), 0.2f);
                crossingLights.Add(lamp.GetComponent<Renderer>());
                var armPivot = new GameObject("Cancela").transform;
                armPivot.SetParent(root, false);
                armPivot.position = p + Vector3.up * 1.05f;
                var arm = U.Box(armPivot, "BracoCancela",
                    new Vector3(-side * City.RoadW / 4f, 0, 0),
                    new Vector3(City.RoadW / 2f, 0.16f, 0.16f),
                    new Color(0.95f, 0.25f, 0.2f), false);
                for (int k = 0; k < 3; k++)
                    U.Box(armPivot, "FaixaCancela",
                        new Vector3(-side * (1.2f + k * 2f), 0.01f, 0),
                        new Vector3(0.9f, 0.18f, 0.18f), Color.white, false);
                armPivot.rotation = Quaternion.Euler(0, 0, side * 78f); // aberta
                gateArms.Add(armPivot);
                City.RegisterProp("cancela_trem", p);
            }
            U.TextDouble(root, "PARE\nOLHE\nESCUTE",
                new Vector3(c + City.RoadW / 2f + 1.2f, 4.3f, TrainZ - 2.2f),
                0.07f, Color.white, Quaternion.identity, 0.05f);
        }
        // Trem longo: locomotiva + 6 vagoes coloridos
        var g = new GameObject("Trem").transform;
        g.SetParent(root, false);
        Color[] wagon = { new Color(0.85f,0.35f,0.2f), new Color(0.2f,0.45f,0.85f),
            new Color(0.25f,0.7f,0.4f), new Color(0.9f,0.65f,0.15f),
            new Color(0.6f,0.35f,0.85f), new Color(0.85f,0.5f,0.2f) };
        for (int i = 0; i < 7; i++)
        {
            float x = -i * 15f;
            bool loco = i == 0;
            U.Box(g, loco ? "Locomotiva" : "Vagao", new Vector3(x, 2.1f, 0),
                new Vector3(13.5f, 3.4f, 3.1f),
                loco ? new Color(0.12f, 0.35f, 0.75f) : wagon[(i - 1) % wagon.Length], false);
            U.Box(g, "TetoTrem", new Vector3(x, 3.95f, 0), new Vector3(13.7f, 0.3f, 3.3f),
                new Color(0.25f, 0.26f, 0.3f), false);
            if (loco)
            {
                U.Box(g, "CabineLoco", new Vector3(x + 3.5f, 4.6f, 0),
                    new Vector3(4f, 1.6f, 2.9f), new Color(0.1f, 0.28f, 0.6f), false);
                U.Sph(g, "FarolTrem", new Vector3(x + 6.9f, 2.4f, 0), 0.42f,
                    new Color(1f, 0.95f, 0.7f), 1.2f);
                U.TextDouble(g, "EXPRESSO DA CIDADE", new Vector3(x, 2.6f, 0),
                    0.11f, Color.white, Quaternion.Euler(0, 90, 0), 1.6f);
            }
            foreach (float wx in new[] { -4.5f, 4.5f })
                foreach (float wz in new[] { -1.1f, 1.1f })
                {
                    var wheel = U.Cyl(g, "RodaTrem", new Vector3(x + wx, 0.55f, wz),
                        0.55f, 0.25f, new Color(0.12f, 0.12f, 0.14f), false);
                    wheel.transform.rotation = Quaternion.Euler(90, 0, 0);
                }
        }
        g.position = new Vector3(-700f, 0, TrainZ);
        g.gameObject.SetActive(false);
        train = g;
    }

    static void BuildGuards()
    {
        // Guardas em cruzamentos estrategicos: uniforme azul, colete refletivo
        // amarelo, bone, apito. Icone "!" visivel de longe (V9).
        Vector3[] spots = {
            new Vector3(47.7f, 0, -47.7f), new Vector3(-47.7f, 0, 47.7f),
            new Vector3(123.7f, 0, 123.7f), new Vector3(-123.7f, 0, -123.7f),
            new Vector3(275.7f, 0, -47.7f), new Vector3(-275.7f, 0, 199.7f) };
        foreach (var p in spots)
        {
            var rig = Peds.BuildPerson(root, p, new Color(0.12f, 0.25f, 0.65f),
                new Color(0.1f, 0.15f, 0.35f), 0);
            rig.IsCrowd = true; rig.HomePos = p;
            // colete refletivo + bone de guarda
            U.Box(rig.Body, "ColeteRefletivo", new Vector3(0, 1.18f, 0),
                new Vector3(0.58f, 0.62f, 0.36f), new Color(0.95f, 0.9f, 0.2f), false, 0.45f);
            U.Cyl(rig.Body, "BoneGuarda", new Vector3(0, 2.02f, 0.02f), 0.27f, 0.16f,
                new Color(0.1f, 0.2f, 0.55f), false);
            U.Box(rig.Body, "AbaBone", new Vector3(0, 1.97f, 0.3f),
                new Vector3(0.4f, 0.05f, 0.24f), new Color(0.1f, 0.2f, 0.55f), false);
            MakeIcon(p + Vector3.up * 3.2f, "!", new Color(0.15f, 0.4f, 0.95f));
            City.RegisterProp("guarda_transito", p);
            guards.Add(new Guard { Rig = rig, Pos = p });
        }
    }

    static void BuildBumpsAndJugglers()
    {
        Vector3[] bumps = {
            new Vector3(38f, 0, -190f), new Vector3(-114f, 0, 38f),
            new Vector3(190f, 0, 114f), new Vector3(-38f, 0, -266f),
            new Vector3(266f, 0, -114f), new Vector3(-190f, 0, 190f) };
        foreach (var p in bumps)
        {
            bool ns = Mathf.Abs(p.x % 76f) < 40f;
            var b = U.Cyl(root, "Lombada", p + Vector3.up * 0.02f, 0.55f, City.RoadW - 1f,
                new Color(0.95f, 0.8f, 0.2f), false);
            b.transform.rotation = Quaternion.Euler(0, 0, 90f);
            b.transform.localScale = new Vector3(1.1f, (City.RoadW - 1f) / 2f, 0.55f);
            speedBumps.Add(p);
        }
        // Malabarista no semaforo (extra brasileiro do Gemini): E = dar uma
        // forca, buff Bom Karma reduz a proxima multa leve.
        Vector3[] spots = { new Vector3(47.7f, 0, 47.7f), new Vector3(-47.7f, 0, -47.7f) };
        foreach (var p in spots)
        {
            var rig = Peds.BuildPerson(root, p, new Color(0.95f, 0.45f, 0.15f),
                new Color(0.3f, 0.2f, 0.5f), 0);
            rig.IsCrowd = true; rig.HomePos = p;
            for (int k = 0; k < 3; k++)
                U.Sph(rig.Go.transform, "BolaMalabares",
                    new Vector3(-0.5f + k * 0.5f, 2.3f + (k % 2) * 0.4f, 0.3f), 0.13f,
                    new Color(0.95f, 0.3f + k * 0.3f, 0.3f));
            MakeIcon(p + Vector3.up * 3.4f, "E", new Color(0.6f, 0.3f, 0.9f));
            jugglers.Add(rig);
        }
    }

    static void BuildPoliceCar()
    {
        var g = new GameObject("Viatura").transform;
        g.SetParent(root, false);
        var model = Visuals.SpawnModel("car_sedan", g, Color.white);
        if (model == null)
            U.Box(g, "ViaturaCorpo", new Vector3(0, 0.7f, 0), new Vector3(2f, 1f, 4.7f),
                Color.white, false);
        U.Box(g, "FaixaPolicia", new Vector3(0, 0.85f, 0), new Vector3(2.06f, 0.4f, 4.2f),
            new Color(0.1f, 0.25f, 0.75f), false);
        U.TextDouble(g, "POLICIA", new Vector3(0, 1.25f, 0), 0.09f,
            new Color(0.1f, 0.25f, 0.75f), Quaternion.Euler(0, 90, 0), 1.05f);
        policeLightR = U.Box(g, "GiroflexVermelho", new Vector3(-0.45f, 1.75f, 0),
            new Vector3(0.8f, 0.28f, 0.5f), new Color(0.95f, 0.15f, 0.15f), false, 1f).transform;
        policeLightB = U.Box(g, "GiroflexAzul", new Vector3(0.45f, 1.75f, 0),
            new Vector3(0.8f, 0.28f, 0.5f), new Color(0.15f, 0.35f, 0.98f), false, 1f).transform;
        g.position = new Vector3(0, -50f, 0);
        g.gameObject.SetActive(false);
        policeCar = g.gameObject;
    }

    // ================= SKINS / PERSONALIZACAO (V8) =================
    // Tudo liberado desde o inicio (sem grind, Claude/Gemini), so cosmetico.
    // Salvo em PlayerPrefs; menu de garagem no menu principal (tecla V / botao).
    public static readonly Color[] SkinColors = {
        new Color(0.15f,0.55f,0.95f), new Color(0.9f,0.2f,0.25f), new Color(0.98f,0.78f,0.1f),
        new Color(0.2f,0.8f,0.4f), new Color(0.6f,0.3f,0.9f), new Color(0.95f,0.5f,0.15f),
        new Color(0.1f,0.1f,0.12f), new Color(0.95f,0.95f,0.97f), new Color(0.95f,0.45f,0.75f),
        new Color(0.15f,0.75f,0.8f) };
    public static readonly string[] SkinColorNames = {
        "Azul", "Vermelho", "Taxi", "Verde", "Roxo", "Laranja", "Preto", "Branco", "Rosa", "Turquesa" };
    public static readonly string[] SkinStripes = { "Sem faixa", "Faixa branca", "Faixa preta", "Faixa dourada" };
    public static readonly string[] SkinOutfits = { "Camisa azul", "Camisa vermelha", "Colete verde", "Terno roxo" };
    public static int SkinColor { get { return PlayerPrefs.GetInt("skin_color", 0); } }
    public static int SkinStripe { get { return PlayerPrefs.GetInt("skin_stripe", 0); } }
    public static int SkinOutfit { get { return PlayerPrefs.GetInt("skin_outfit", 0); } }
    public static void CycleSkin(int what, int dir)
    {
        if (what == 0) PlayerPrefs.SetInt("skin_color",
            (SkinColor + dir + SkinColors.Length) % SkinColors.Length);
        else if (what == 1) PlayerPrefs.SetInt("skin_stripe",
            (SkinStripe + dir + SkinStripes.Length) % SkinStripes.Length);
        else PlayerPrefs.SetInt("skin_outfit",
            (SkinOutfit + dir + SkinOutfits.Length) % SkinOutfits.Length);
        PlayerPrefs.Save();
        ApplySkin();
    }
    static GameObject stripeMesh;
    public static void ApplySkin()
    {
        if (Game.Player == null) return;
        Color c = SkinColors[Mathf.Clamp(SkinColor, 0, SkinColors.Length - 1)];
        foreach (var r in Game.Player.GetComponentsInChildren<Renderer>(true))
            if (r.gameObject.name.StartsWith("Body") && !r.gameObject.name.StartsWith("BodyStripe"))
                r.sharedMaterial = Visuals.Paint(c);
        if (stripeMesh != null) Object.Destroy(stripeMesh);
        stripeMesh = null;
        if (SkinStripe > 0)
        {
            Color sc = SkinStripe == 1 ? Color.white :
                SkinStripe == 2 ? new Color(0.08f, 0.08f, 0.1f) : new Color(0.95f, 0.75f, 0.2f);
            stripeMesh = U.Box(Game.Player.transform, "FaixaSkin",
                new Vector3(0, 1.02f, 0), new Vector3(0.55f, 0.1f, 4.4f), sc, false);
        }
    }
    public static Color OutfitColor()
    {
        switch (SkinOutfit)
        {
            case 1: return new Color(0.9f, 0.25f, 0.25f);
            case 2: return new Color(0.25f, 0.75f, 0.35f);
            case 3: return new Color(0.45f, 0.3f, 0.7f);
            default: return new Color(0.2f, 0.45f, 0.9f);
        }
    }

    // ================= POLICIA: infracoes =================
    // Chamado pelo Game.AddScore em multas. Tolerancia: 2 infracoes leves na
    // janela nao ativam; grave (atropelar/furar) ou 3a infracao sobe estrela.
    public static void OnInfraction(int delta, string reason)
    {
        if (Game.TestMode != null) return;
        if (reason.StartsWith("Policia") || reason.StartsWith("Guarda")) return;
        if (challengeT > 0f)
        {
            challengeT = 0f;
            Banner("Desafio relampago perdido: multa durante o desafio.");
        }
        bool grave = delta <= -50;
        infraWindowT = 25f;
        infraCount++;
        if (!grave && infraCount < 3 && Wanted == 0) return; // tolerancia
        int before = Wanted;
        Wanted = Mathf.Clamp(Wanted + (grave ? 1 : 1), 1, 3);
        wantedDecayT = 45f;
        if (Wanted > before)
        {
            Banner("PROCURADO " + new string('*', Wanted) +
                " — encoste e coopere (multa menor) ou fuja (risco maior)!", 6f);
            Fx(sirenClip2, 0.35f);
            SpawnPolice();
        }
    }
    // V10: infracao gravissima testemunhada (atropelar guarda) sobe o
    // procurado na hora p/ pelo menos N estrelas e chama a viatura.
    public const int GuardHitFine = -150;
    public const int VendorHitFine = -100;
    public static void ForceWanted(int stars, string why)
    {
        if (Wanted < stars) Wanted = Mathf.Clamp(stars, 1, 3);
        wantedDecayT = 45f;
        Banner("PROCURADO " + new string('*', Wanted) + " — " + why, 6f);
        Fx(sirenClip2, 0.4f);
        SpawnPolice();
    }
    static void SpawnPolice()
    {
        if (policeCar == null) return;
        Vector3 p = Game.Player.transform.position;
        int node = City.NearestNode(p);
        Vector3 spawn = City.NodePos(node);
        if (Vector3.Distance(spawn, p) < 40f)
            spawn = City.NodePos(City.NearestNode(p + Game.Player.Forward * -90f));
        policeCar.transform.position = spawn + Vector3.up * 0.4f;
        policeCar.SetActive(true);
        policeRoute = City.Route(spawn, p);
        policeWp = 0; policeStopT = 0f; fleeTickT = 0f;
    }
    static void EndPursuit(string why, int fine)
    {
        if (fine != 0) Game.AddScore(fine, "Policia: " + why);
        else Banner("Policia: " + why);
        Wanted = 0; infraCount = 0;
        if (policeCar != null) policeCar.SetActive(false);
    }
    // Multa de cooperacao vs fuga (funcoes puras p/ teste).
    public static int CooperateFine(int stars) { return -(20 + 15 * stars); }
    public static int CaughtFine(int stars, float fleeSeconds)
    { return -(40 + 30 * stars + Mathf.RoundToInt(fleeSeconds) * 2); }

    // Screenshot V8/V9: trem visivel na passagem + aviao no ceu.
    public static void ForceShotScene()
    {
        if (train != null)
        {
            trainX = 30f; trainComing = trainCrossing = true;
            train.position = new Vector3(trainX, 0, TrainZ);
            train.gameObject.SetActive(true);
        }
        if (plane != null)
        {
            plane.position = new Vector3(-60f, 95f, 160f);
            plane.rotation = Quaternion.Euler(0, 90f, 0);
            plane.gameObject.SetActive(true);
        }
        if (vendors.Count > 0) vendors[0].Rig.SetBubble("Agua gelada, 2 reais!");
        if (guards.Count > 0) guards[0].Rig.SetBubble("Respeite o sinal!");
        ShowPanel3D(new Vector3(44f, 0, 214f), "ACIDENTE! Discussao na rua",
            "[1] Pedir desculpas (+75)  [2] Culpar o outro (-40)  [3] Chamar a policia (-20)", "shot");
    }
    // ================= TICK =================
    public static void Tick(float dt)
    {
        if (!built || Game.Player == null) return;
        raceClock += dt;
        if (bannerT > 0f) { bannerT -= dt; if (bannerT <= 0f) EventBanner = ""; }
        if (karmaT > 0f) karmaT -= dt;
        if (phoneFineCd > 0f) phoneFineCd -= dt;
        bool racing = Game.State == GameState.Racing && Game.RaceStarted;
        Vector3 pp = Game.Player.transform.position;
        float kmh = Game.Player.Kmh;
        // icones de interacao: pulso + billboard, so perto
        foreach (var icon in interactIcons)
        {
            if (icon == null) continue;
            float d = Vector3.Distance(icon.position, pp);
            icon.gameObject.SetActive(d < 40f);
            if (d < 40f)
            {
                float s = 1f + Mathf.Sin(Time.time * 5f) * 0.18f;
                icon.localScale = Vector3.one * s;
                if (Game.CameraForBubbles != null)
                    icon.rotation = Game.CameraForBubbles.transform.rotation;
            }
        }
        TickVendors(dt, pp, kmh, racing);
        TickDogs(dt, pp, kmh, racing);
        TickPlane(dt, racing);
        TickTrain(dt, pp, kmh, racing);
        TickPolice(dt, pp, kmh, racing);
        TickGuards(dt, pp, kmh, racing);
        TickBumpsJugglers(dt, pp, kmh, racing);
        if (challengeT > 0f && racing)
        {
            challengeT -= dt;
            if (challengeT <= 0f) Game.AddScore(100, "Desafio relampago do aviao: 20s sem multa!");
        }
        if (infraWindowT > 0f) { infraWindowT -= dt; if (infraWindowT <= 0f) infraCount = 0; }
    }

    static void TickVendors(float dt, Vector3 pp, float kmh, bool racing)
    {
        foreach (var v in vendors)
        {
            float d = Vector3.Distance(v.Pos, pp);
            if (d > 70f) { v.Rig.SetBubble(null); continue; }
            v.BubbleT -= dt;
            if (v.BubbleT <= 0f)
            {
                v.BubbleT = 4.5f;
                v.Rig.SetBubble(VendorPhrases[v.Phrase++ % VendorPhrases.Length]);
            }
            v.Rig.BillboardBubble(Game.CameraForBubbles);
            Peds.AnimateArguing(v.Rig, d < 25f, dt);
            if (v.FallenT > 0f)
            {
                v.FallenT -= dt;
                Peds.AnimateRig(v.Rig, 0f, dt);
                if (v.FallenT <= 0f) { v.Rig.Fallen = false; v.Rig.SetBubble("Ai... minha barraca!"); }
                continue;
            }
            if (!racing || Game.OnFoot) continue;
            if (v.HitCd > 0f) v.HitCd -= dt;
            if (v.NearCd > 0f) v.NearCd -= dt;
            // V10: atropelar o camelo (pessoa) tem reacao e consequencia
            if (d < 1.9f && kmh > 5f)
            {
                v.Rig.Fallen = true; v.FallenT = 6f; v.HitCd = 20f;
                v.Rig.SetBubble("Meu Deus! Voce me atropelou!");
                Fx(whistleClip, 0.5f);
                Game.AddScore(VendorHitFine, "Atropelou o camelo!");
                if (v.Stall != null) v.Stall.transform.rotation =
                    Quaternion.Euler(0, v.Stall.transform.eulerAngles.y, 7f);
                continue;
            }
            // quase-atropelamento: ele se assusta (reacao estilo GTA)
            if (d < 4.5f && kmh > 32f && v.NearCd <= 0f)
            { v.NearCd = 8f; v.Rig.SetBubble("Ei! Quase me pegou!"); }
            // bater na barraca: multa + mercadoria voando (balanca a barraca)
            if (d < 2.6f && kmh > 8f && v.HitCd <= 0f)
            {
                v.HitCd = 20f;
                Game.AddScore(-60, "Bateu na barraca do camelo! Mercadoria no chao");
                v.Rig.SetBubble("Meu Deus, minha mercadoria!");
                if (v.Stall != null) v.Stall.transform.rotation =
                    Quaternion.Euler(0, v.Stall.transform.eulerAngles.y, 7f);
            }
            // direcao defensiva: passar devagar perto do camelo = bonus
            else if (!v.Rewarded && d < 14f && d > 4f && kmh > 5f && kmh < 32f)
            {
                v.Rewarded = true;
                Game.AddScore(15, "Direcao defensiva perto do camelo");
            }
        }
    }

    static void TickDogs(float dt, Vector3 pp, float kmh, bool racing)
    {
        foreach (var dog in dogs)
        {
            dog.Phase += dt * 9f;
            if (dog.Tail != null)
                dog.Tail.localRotation = Quaternion.Euler(0, Mathf.Sin(dog.Phase) * 38f, 0);
            float d = Vector3.Distance(dog.Go.transform.position, pp);
            if (dog.BarkCd > 0f) dog.BarkCd -= dt;
            if (!racing || Game.OnFoot || d > 60f)
            {
                // volta p/ casa devagar
                dog.Go.transform.position = Vector3.MoveTowards(
                    dog.Go.transform.position, dog.Home, dt * 1.2f);
                continue;
            }
            // late e corre paralelo (nunca na frente do para-choque, nunca
            // atropelavel: se o carro vem rapido, ele foge p/ a calcada)
            if (d < 26f && dog.BarkCd <= 0f)
            {
                dog.BarkCd = 1.1f;
                Fx(barkClip, Mathf.Clamp01(1.1f - d / 30f) * 0.8f);
                if (dog.Head != null)
                    dog.Head.localRotation = Quaternion.Euler(-18f, 0, 0);
            }
            else if (dog.Head != null)
                dog.Head.localRotation = Quaternion.Lerp(dog.Head.localRotation,
                    Quaternion.identity, dt * 6f);
            Vector3 toPlayer = pp - dog.Go.transform.position; toPlayer.y = 0;
            if (d < 30f && kmh > 12f)
            {
                dog.ChaseT = 6f;
                Vector3 side = City.RightOf(Game.Player.Forward);
                float lat = Vector3.Dot(toPlayer, side) > 0 ? 1f : -1f;
                Vector3 target = pp - Game.Player.Forward * 4f + side * lat * 5.5f;
                target.y = 0;
                // seguranca: nunca entra na pista na frente do carro
                if (City.OnRoad(target, -1.5f)) target = dog.Home;
                dog.Go.transform.position = Vector3.MoveTowards(
                    dog.Go.transform.position, target, dt * 7.5f);
                dog.Go.transform.LookAt(new Vector3(pp.x, 0, pp.z));
            }
            else if (dog.ChaseT > 0f)
            {
                dog.ChaseT -= dt;
                if (dog.ChaseT <= 0f && !dog.Rewarded && kmh < 40f)
                {
                    dog.Rewarded = true;
                    Game.AddScore(20, "Amigo dos Animais: manteve a calma com o cachorro");
                }
            }
            // fuga garantida: carro muito perto e rapido -> cachorro sai da frente
            if (d < 4f && kmh > 20f)
                dog.Go.transform.position = dog.Home;
        }
    }

    static void TickPlane(float dt, bool racing)
    {
        if (!racing) return;
        if (!PlaneActive)
        {
            planeT -= dt;
            if (planeT <= 0f && !TrainActive && Wanted == 0) // um evento grande por vez
            {
                planeDir = -planeDir;
                plane.position = new Vector3(-950f * planeDir, 145f, -120f + (planeDir > 0 ? 0 : 240f));
                plane.rotation = Quaternion.Euler(0, planeDir > 0 ? 90f : -90f, 0);
                plane.gameObject.SetActive(true);
                Banner("Aviao com faixa: DESAFIO 20s sem multa = +100!", 6f);
                challengeT = 20f;
                Fx(planeClip, 0.25f);
            }
            return;
        }
        plane.position += Vector3.right * planeDir * 55f * dt;
        plane.position += Vector3.up * Mathf.Sin(Time.time * 0.7f) * dt * 1.5f;
        if (Mathf.Abs(plane.position.x) > 1000f)
        {
            plane.gameObject.SetActive(false);
            planeT = 150f + (raceClock % 60f);
        }
    }

    static void TickTrain(float dt, Vector3 pp, float kmh, bool racing)
    {
        // cancela/luzes conforme estado
        float gateTarget = (trainComing || trainCrossing) ? 4f : 78f;
        foreach (var arm in gateArms)
        {
            if (arm == null) continue;
            float side = arm.position.x > 0 && Mathf.Abs(arm.position.x % 76f) > 1f ? 1f : 1f;
            float cur = arm.eulerAngles.z;
            if (cur > 180f) cur -= 360f;
            float sign = cur < 0 ? -1f : 1f;
            float next = Mathf.MoveTowards(Mathf.Abs(cur), gateTarget, dt * 55f);
            arm.rotation = Quaternion.Euler(0, 0, sign * next);
        }
        bool lightsOn = trainComing || trainCrossing;
        foreach (var r in crossingLights)
            if (r != null) r.sharedMaterial = U.Mat(
                lightsOn && (Time.time * 2f) % 1f < 0.5f
                    ? new Color(1f, 0.15f, 0.12f) : new Color(0.4f, 0.08f, 0.08f),
                lightsOn ? 1.2f : 0.1f);
        if (!racing) return;
        if (!trainComing && !trainCrossing)
        {
            trainTimer -= dt;
            // nunca nos ultimos 30s da contagem final nem com policia ativa
            bool finalSoon = Game.FinalCountdownLeft > 0f && Game.FinalCountdownLeft < 35f;
            if (trainTimer <= 0f && !finalSoon && Wanted == 0)
            {
                trainComing = true; trainRewarded = false; trainWaitRewardT = 0f;
                trainX = -620f;
                train.position = new Vector3(trainX, 0, TrainZ);
                train.gameObject.SetActive(true);
                Banner("TREM A CAMINHO! Cancela fechando na linha z=" +
                    Mathf.RoundToInt(TrainZ) + " — pare e espere (+paciencia)", 7f);
                Fx(bellClip, 0.7f);
            }
            return;
        }
        // trem atravessando a cidade (oeste -> leste)
        trainX += dt * 26f;
        train.position = new Vector3(trainX, 0, TrainZ);
        if (trainX > -420f) trainCrossing = true;
        if ((Time.time * 2f) % 1f < dt * 2f) Fx(bellClip, 0.35f);
        // jogador perto da passagem: paciencia exemplar / furar cancela
        float distLine = Mathf.Abs(pp.z - TrainZ);
        bool nearCrossing = distLine < 16f && City.OnRoad(pp, 2f);
        if (nearCrossing && !Game.OnFoot)
        {
            if (kmh < 3f && distLine > 4.5f)
            {
                trainWaitRewardT += dt;
                if (trainWaitRewardT > 3f && !trainRewarded)
                {
                    trainRewarded = true;
                    Game.AddScore(30, "Paciencia Exemplar: esperou o trem passar");
                }
            }
            else if (distLine < 3.2f && kmh > 15f && trainCrossing &&
                     Mathf.Abs(trainX - pp.x) < 60f)
            {
                Game.AddScore(-80, "Furou a cancela com o trem vindo! Perigo real");
                trainWaitRewardT = -999f; // uma vez so
            }
        }
        if (trainX > 760f)
        {
            trainComing = trainCrossing = false;
            train.gameObject.SetActive(false);
            trainTimer = 210f + (raceClock % 90f); // ~3,5-5 min
            Banner("Trem passou. Cancela aberta, boa viagem!", 4f);
        }
    }

    static void TickPolice(float dt, Vector3 pp, float kmh, bool racing)
    {
        // bots tambem podem ser perseguidos (multa visivel no feed)
        if (racing && botWantedTarget == null && (raceClock % 97f) < dt && Game.Bots.Count > 0)
        {
            botWantedTarget = Game.Bots[(int)(raceClock / 97f) % Game.Bots.Count];
            botWantedT = 18f;
            Game.BotFeed("Policia atras de " + botWantedTarget.DriverName + "!");
        }
        if (botWantedTarget != null)
        {
            botWantedT -= dt;
            if (botWantedT <= 0f)
            {
                Game.BotScore(botWantedTarget, -60, "multa da policia");
                Game.BotFeed(botWantedTarget.DriverName + " encostou e pagou a multa da policia");
                botWantedTarget = null;
            }
        }
        if (Wanted == 0 || policeCar == null || !policeCar.activeSelf) return;
        // giroflex piscando + sirene distante
        bool phase = (Time.time * 3f) % 1f < 0.5f;
        if (policeLightR != null) policeLightR.gameObject.SetActive(phase);
        if (policeLightB != null) policeLightB.gameObject.SetActive(!phase);
        policeSirenT -= dt;
        if (policeSirenT <= 0f) { policeSirenT = 2.8f; Fx(sirenClip2, 0.22f); }
        // persegue pelas ruas (rota recalculada), sem teleportar em cima
        Vector3 cp = policeCar.transform.position;
        if (policeRoute == null || policeWp >= policeRoute.Count ||
            Vector3.Distance(cp, pp) > 130f)
        { policeRoute = City.Route(cp, pp); policeWp = 0; }
        Vector3 target = policeWp < policeRoute.Count ? policeRoute[policeWp] : pp;
        if (Vector3.Distance(cp, target) < 9f && policeWp < policeRoute.Count) policeWp++;
        Vector3 dir = target - cp; dir.y = 0;
        float dist = Vector3.Distance(cp, pp);
        float speed = dist > 25f ? 19f + Wanted * 1.5f : 11f;
        if (dir.sqrMagnitude > 0.1f)
        {
            policeCar.transform.position += dir.normalized * speed * dt;
            policeCar.transform.rotation = Quaternion.Slerp(policeCar.transform.rotation,
                Quaternion.Euler(0, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 0), dt * 4f);
        }
        policeCar.transform.position = new Vector3(policeCar.transform.position.x, 0.4f,
            policeCar.transform.position.z);
        // encostar e cooperar: parado perto da viatura por 3s
        if (kmh < 3f && dist < 26f)
        {
            policeStopT += dt;
            if (policeStopT > 3f)
            {
                EndPursuit("encostou e cooperou (multa reduzida)", CooperateFine(Wanted));
                return;
            }
        }
        else policeStopT = 0f;
        // fugindo: custo por tempo; pego (viatura colada e jogador lento)
        if (kmh > 25f) fleeTickT += dt;
        if (dist < 7f && kmh < 18f && fleeTickT > 4f)
        {
            EndPursuit("foi alcancado apos fugir", CaughtFine(Wanted, fleeTickT));
            return;
        }
        // despistar: sem nova infracao, nivel cai
        wantedDecayT -= dt;
        if (wantedDecayT <= 0f)
        {
            Wanted--;
            wantedDecayT = 45f;
            if (Wanted <= 0) EndPursuit("despistou a policia (sem novas infracoes)", 0);
            else Banner("Procurado caiu p/ " + new string('*', Wanted), 4f);
        }
    }

    static void TickGuards(float dt, Vector3 pp, float kmh, bool racing)
    {
        foreach (var g in guards)
        {
            float d = Vector3.Distance(g.Pos, pp);
            if (g.FallenT > 0f)
            {
                g.FallenT -= dt;
                Peds.AnimateRig(g.Rig, 0f, dt);
                if (g.FallenT <= 0f)
                { g.Rig.Fallen = false; g.Rig.SetBubble("Voce esta encrencado, motorista!"); }
                continue;
            }
            if (d > 80f) { g.Rig.SetBubble(null); continue; }
            if (g.NearCd > 0f) g.NearCd -= dt;
            // V10: atropelar o guarda TEM reacao (era o bug do playtest):
            // ele cai, apita, multa gravissima e procurado sobe na hora.
            if (racing && !Game.OnFoot && d < 2.0f && kmh > 5f)
            {
                g.Rig.Fallen = true; g.FallenT = 7f;
                Fx(whistleClip, 0.9f);
                g.Rig.SetBubble("Ai! Voce atropelou o guarda!");
                Game.AddScore(GuardHitFine, "Atropelou o guarda de transito! Infracao gravissima");
                ForceWanted(2, "atropelou o guarda! A viatura vem ai");
                continue;
            }
            if (racing && !Game.OnFoot && d < 4.5f && kmh > 32f && g.NearCd <= 0f)
            {
                g.NearCd = 8f;
                Fx(whistleClip, 0.7f);
                g.Rig.SetBubble("Ei! Quase me atropelou! Devagar!");
            }
            // guarda olha p/ o jogador e gesticula (visivel, V9)
            g.Rig.Go.transform.LookAt(new Vector3(pp.x, 0, pp.z));
            Peds.AnimateArguing(g.Rig, d < 35f, dt);
            if (g.WhistleCd > 0f) g.WhistleCd -= dt;
            if (!racing) continue;
            // celular ao volante na frente do guarda = multa (V9)
            if (PhoneOpen && !Game.OnFoot && kmh > 8f && d < 42f && phoneFineCd <= 0f)
            {
                phoneFineCd = 25f;
                Fx(whistleClip, 0.8f);
                g.Rig.SetBubble("Celular ao volante? Multa!");
                Game.AddScore(-70, "Guarda: uso de celular ao volante");
                Banner("O guarda viu voce no celular dirigindo! -70", 5f);
            }
            else if (d < 30f && kmh > City.SpeedLimitAt(pp) * 1.35f && g.WhistleCd <= 0f)
            {
                g.WhistleCd = 20f;
                Fx(whistleClip, 0.7f);
                g.Rig.SetBubble("Devagar ai, motorista!");
            }
            g.Rig.BillboardBubble(Game.CameraForBubbles);
        }
    }

    static void TickBumpsJugglers(float dt, Vector3 pp, float kmh, bool racing)
    {
        if (bumpCd > 0f) bumpCd -= dt;
        if (racing && !Game.OnFoot && bumpCd <= 0f)
            foreach (var b in speedBumps)
                if (Vector3.Distance(b, pp) < 2.2f)
                {
                    bumpCd = 6f;
                    if (kmh > 42f)
                        Game.AddScore(-20, "Passou voando na lombada (suspensao sofreu)");
                    else if (kmh > 6f)
                        Game.AddScore(10, "Preservacao do Veiculo: lombada devagar");
                    break;
                }
        foreach (var j in jugglers)
        {
            float d = Vector3.Distance(j.Go.transform.position, pp);
            if (j.Fallen)
            {
                j.RespawnT -= dt;
                Peds.AnimateRig(j, 0f, dt);
                if (j.RespawnT <= 0f) { j.Fallen = false; j.SetBubble("Ai ai... ta tudo bem, chefe"); }
                continue;
            }
            if (racing && !Game.OnFoot && d < 1.9f && kmh > 5f)
            {
                j.Fallen = true; j.RespawnT = 6f;
                j.SetBubble("Ai! Minhas bolinhas!");
                Game.AddScore(VendorHitFine, "Atropelou o malabarista!");
                continue;
            }
            Peds.AnimateArguing(j, d < 30f, dt);
            if (d < 40f)
            {
                j.SetBubble("Uma forcinha, chefe? [E]");
                j.BillboardBubble(Game.CameraForBubbles);
            }
            else j.SetBubble(null);
            if (racing && d < 9f && kmh < 4f &&
                (Input.GetKeyDown(KeyCode.E) || Pad.ConfirmDown) && karmaT <= 0f)
            {
                karmaT = 120f;
                Game.AddScore(-5, "Deu uma forca ao malabarista (Bom Karma ativo)");
                j.SetBubble("Valeu, chefe! Boa corrida!");
            }
        }
    }

    // ================= CELULAR (V9) =================
    // M ou clique do analogico direito abre/fecha. Setas/WASD ou D-pad navega,
    // Enter/A confirma, Esc/B fecha. Dirigindo pode, mas guarda multa (V9).
    public static void PhoneTick()
    {
        if (Game.State != GameState.Racing && Game.State != GameState.Countdown) return;
        if (Input.GetKeyDown(KeyCode.M) || Pad.PhoneDown)
        {
            PhoneOpen = !PhoneOpen;
            if (PhoneOpen) phoneSel = 0;
        }
        if (!PhoneOpen) return;
        if (Input.GetKeyDown(KeyCode.Escape) || Pad.BackDown) { PhoneOpen = false; return; }
        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
            phoneSel = (phoneSel + PhoneApps.Length - 1) % PhoneApps.Length;
        if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
            phoneSel = (phoneSel + 1) % PhoneApps.Length;
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.E) || Pad.ConfirmDown)
            PhoneActivate(phoneSel);
    }
    public static void PhoneActivate(int sel)
    {
        switch (sel)
        {
            case 0: Game.ToggleGpsFromPhone(); break;
            case 1: Game.CallRescueFromPhone(); PhoneOpen = false; break;
            case 2:
                Banner("Objetivo: checkpoint " + (Game.Player.CheckpointIndex + 1) +
                    "/8 — vence quem tem MAIS PONTOS respeitando as leis!", 6f);
                break;
            case 3:
                string s = "Placar: Voce " + Game.Player.Points;
                foreach (var b in Game.Bots) s += " | " + b.DriverName + " " + b.Points;
                Banner(s, 6f);
                break;
            case 4:
                if (Game.Player.Kmh < 3f) { Game.OpenGarage(); PhoneOpen = false; }
                else Banner("Personalizar so com o carro parado!", 4f);
                break;
            default: PhoneOpen = false; break;
        }
    }
    // Guarda vendo o celular? (funcao pura p/ teste)
    public static bool GuardSeesPhone(Vector3 playerPos, float kmh, bool phoneOpen, bool onFoot)
    {
        if (!phoneOpen || onFoot || kmh <= 8f) return false;
        foreach (var g in guards)
            if (Vector3.Distance(g.Pos, playerPos) < 42f) return true;
        return false;
    }

    // ================= V9: HUD (velocimetro, celular, avisos) =================
    static GUIStyle stBig, stMid, stSmall;
    static Texture2D texWhite;
    static void EnsureDynStyles()
    {
        if (stBig != null) return;
        stBig = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold };
        stMid = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
        stSmall = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
        texWhite = Texture2D.whiteTexture;
    }
    static void Rect_(Rect r, Color c)
    { var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, texWhite); GUI.color = old; }
    static void Txt(Rect r, string s, GUIStyle st, Color c)
    {
        var old = GUI.color;
        GUI.color = new Color(0, 0, 0, 0.75f);
        GUI.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), s, st);
        GUI.color = c; GUI.Label(r, s, st); GUI.color = old;
    }
    // Velocimetro bonito (V9): arco segmentado + agulha, limite marcado em
    // vermelho, km/h grande, gasolina integrada. Sem alocar por frame.
    public static void DrawSpeedometer(float W, float H)
    {
        EnsureDynStyles();
        float kmh = Game.Player.Kmh;
        int limit = City.SpeedLimitAt(Game.Player.transform.position);
        float cx = W - 168f, cy = H - 128f, radius = 104f;
        Rect_(new Rect(cx - 140, cy - 122, 280, 236), new Color(0.04f, 0.06f, 0.1f, 0.62f));
        // arco: segmentos de -210deg a +30deg (0..160 km/h)
        for (int i = 0; i <= 32; i++)
        {
            float v = i / 32f * 160f;
            float ang = Mathf.Lerp(-210f, 30f, i / 32f) * Mathf.Deg2Rad;
            float x = cx + Mathf.Cos(ang) * radius, y = cy + Mathf.Sin(ang) * radius;
            bool over = v > limit * 1.2f;
            bool reached = kmh >= v;
            Color c = over ? (reached ? new Color(1f, 0.3f, 0.25f) : new Color(0.55f, 0.18f, 0.16f))
                : reached ? new Color(0.35f, 0.9f, 0.95f) : new Color(0.3f, 0.34f, 0.4f);
            float sz = i % 4 == 0 ? 11f : 7f;
            Rect_(new Rect(x - sz / 2, y - sz / 2, sz, sz), c);
        }
        // agulha
        float na = Mathf.Lerp(-210f, 30f, Mathf.Clamp01(kmh / 160f)) * Mathf.Deg2Rad;
        for (int i = 0; i < 10; i++)
        {
            float t = i / 10f;
            float x = cx + Mathf.Cos(na) * radius * 0.92f * t;
            float y = cy + Mathf.Sin(na) * radius * 0.92f * t;
            Rect_(new Rect(x - 3, y - 3, 6, 6),
                kmh > limit * 1.2f ? new Color(1f, 0.35f, 0.3f) : Color.white);
        }
        var center = new GUIStyle(stBig) { alignment = TextAnchor.MiddleCenter, fontSize = 52 };
        Txt(new Rect(cx - 80, cy - 34, 160, 62), Mathf.RoundToInt(kmh) + "", center,
            kmh > limit * 1.2f ? new Color(1f, 0.4f, 0.35f) : Color.white);
        Txt(new Rect(cx - 80, cy + 26, 160, 26), "km/h  limite " + limit,
            new GUIStyle(stSmall) { alignment = TextAnchor.MiddleCenter },
            new Color(0.75f, 0.9f, 1f));
        // gasolina integrada
        float fuel = Game.Player.Fuel;
        Rect_(new Rect(cx - 118, cy + 58, 236, 20), new Color(0.22f, 0.24f, 0.28f, 0.95f));
        Rect_(new Rect(cx - 118, cy + 58, 236 * fuel / 100f, 20),
            fuel < 28f ? new Color(0.95f, 0.3f, 0.2f) : new Color(0.35f, 0.85f, 0.4f));
        Txt(new Rect(cx - 118, cy + 80, 236, 24),
            "GASOLINA " + Mathf.RoundToInt(fuel) + "%" + (KarmaActive ? "   BOM KARMA" : ""),
            new GUIStyle(stSmall) { alignment = TextAnchor.MiddleCenter }, Color.white);
    }
    // Banner de evento + estrelas de procurado + celular + adesivos (V9).
    public static void DrawOverlay(float W, float H)
    {
        EnsureDynStyles();
        if (EventBanner != "")
        {
            var st = new GUIStyle(stMid) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
            float bw = Mathf.Min(760f, W - 80f);
            float bh = Mathf.Max(46f, st.CalcHeight(new GUIContent(EventBanner), bw - 24f) + 18f);
            Rect_(new Rect((W - bw) / 2f, H - 158f, bw, bh), new Color(0.05f, 0.1f, 0.18f, 0.82f));
            Rect_(new Rect((W - bw) / 2f, H - 158f, bw, 5f), new Color(0.25f, 0.8f, 0.98f));
            Txt(new Rect((W - bw) / 2f + 12, H - 150f, bw - 24f, bh - 12f), EventBanner, st,
                new Color(1f, 0.92f, 0.6f));
        }
        if (Wanted > 0)
        {
            string stars = "";
            for (int i = 0; i < 3; i++) stars += i < Wanted ? "* " : "- ";
            Rect_(new Rect(W / 2f - 170, 74f, 340, 40), new Color(0.35f, 0.06f, 0.06f, 0.85f));
            Txt(new Rect(W / 2f - 170, 80f, 340, 32), "PROCURADO " + stars,
                new GUIStyle(stMid) { alignment = TextAnchor.MiddleCenter },
                new Color(1f, 0.75f, 0.4f));
        }
        if (PhoneOpen) DrawPhone(W, H);
        DrawInteractStickers(W, H);
    }
    static void DrawPhone(float W, float H)
    {
        // Celular 3D-ish no canto: aparelho arredondado, icones em grade.
        float pw = 250f, ph = 430f, px = W - pw - 330f, py = H - ph - 24f;
        if (px < 300f) px = 300f;
        Rect_(new Rect(px - 8, py - 8, pw + 16, ph + 16), new Color(0.08f, 0.08f, 0.1f, 0.97f));
        Rect_(new Rect(px, py, pw, ph), new Color(0.1f, 0.16f, 0.28f, 0.98f));
        Txt(new Rect(px + 14, py + 10, pw - 28, 30), "MEU CELULAR",
            new GUIStyle(stMid) { alignment = TextAnchor.MiddleCenter }, Color.white);
        string[] icons = { "GPS", "SOS", "ALVO", "PODIO", "SKIN", "SAIR" };
        Color[] cols = { new Color(0.2f,0.7f,0.95f), new Color(0.95f,0.35f,0.3f),
            new Color(0.35f,0.85f,0.45f), new Color(0.98f,0.8f,0.25f),
            new Color(0.75f,0.45f,0.95f), new Color(0.5f,0.55f,0.6f) };
        for (int i = 0; i < PhoneApps.Length; i++)
        {
            float iy = py + 54f + i * 56f;
            bool sel = i == phoneSel;
            if (sel) Rect_(new Rect(px + 8, iy - 4, pw - 16, 50), new Color(1f, 1f, 1f, 0.22f));
            Rect_(new Rect(px + 16, iy, 44, 44), cols[i]);
            Txt(new Rect(px + 16, iy + 12, 44, 24), icons[i],
                new GUIStyle(stSmall) { alignment = TextAnchor.MiddleCenter, fontSize = 13 },
                Color.white);
            var st = new GUIStyle(stSmall) { wordWrap = true, fontSize = 16 };
            Txt(new Rect(px + 70, iy + 2, pw - 82, 46), PhoneApps[i], st,
                sel ? new Color(1f, 0.92f, 0.55f) : Color.white);
        }
        Txt(new Rect(px + 10, py + ph - 34, pw - 20, 28),
            "Setas navega - Enter usa - Esc fecha",
            new GUIStyle(stSmall) { alignment = TextAnchor.MiddleCenter, fontSize = 13 },
            new Color(0.75f, 0.85f, 0.95f));
        if (!Game.OnFoot && Game.Player.Kmh > 8f)
            Txt(new Rect(px + 10, py - 40, pw - 20, 30), "CUIDADO: guarda multa celular ao volante!",
                new GUIStyle(stSmall) { alignment = TextAnchor.MiddleCenter, fontSize = 14 },
                new Color(1f, 0.55f, 0.45f));
    }
    // Adesivos na tela: quem pode interagir perto, com distancia (V9).
    static void DrawInteractStickers(float W, float H)
    {
        if (Game.Player == null || Game.CameraForBubbles == null) return;
        Vector3 pp = Game.Player.transform.position;
        float y = H * 0.30f;
        int shown = 0;
        System.Action<Vector3, string, Color> sticker = (pos, label, c) =>
        {
            float d = Vector3.Distance(pos, pp);
            if (d > 45f || shown >= 1) return;
            Vector3 sp = Game.CameraForBubbles.WorldToScreenPoint(pos + Vector3.up * 2.6f);
            if (sp.z < 0) return;
            string txt = label + "  " + Mathf.RoundToInt(d) + "m";
            float tw = stSmall.CalcSize(new GUIContent(txt)).x + 34f;
            float sx = Mathf.Clamp(sp.x / (Screen.width / W) - tw / 2f, 8f, W - tw - 8f);
            Rect_(new Rect(sx, y, tw, 32), new Color(0.05f, 0.08f, 0.14f, 0.82f));
            Rect_(new Rect(sx, y, 6, 32), c);
            Txt(new Rect(sx + 12, y + 5, tw - 16, 24), txt, stSmall, Color.white);
            y += 38f; shown++;
        };
        // V10 (limpeza): adesivo so p/ interacao acionavel, 1 por vez.
        // Guarda/camelo ja tem "!" no mundo; adesivo deles era poluicao.
        if (PoliceActive && policeCar != null)
            sticker(policeCar.transform.position, "VIATURA - encoste p/ cooperar",
                new Color(1f, 0.35f, 0.3f));
        foreach (var j in jugglers)
            sticker(j.Go.transform.position, "[E] Malabarista", new Color(0.7f, 0.45f, 0.98f));
    }
    // Garagem/personalização (V8): desenhada no menu e com carro parado.
    public static void DrawGarage(float W, float H)
    {
        EnsureDynStyles();
        float bw = 620f, bx = (W - bw) / 2f, by = H * 0.22f;
        Rect_(new Rect(bx - 16, by - 16, bw + 32, 330), new Color(0.06f, 0.09f, 0.16f, 0.94f));
        Rect_(new Rect(bx - 16, by - 16, bw + 32, 6), new Color(0.25f, 0.8f, 0.98f));
        Txt(new Rect(bx, by, bw, 40), "GARAGEM — PERSONALIZAR (tudo liberado, so visual)",
            new GUIStyle(stMid) { alignment = TextAnchor.MiddleCenter }, new Color(1f, 0.88f, 0.45f));
        Rect_(new Rect(bx + 30, by + 58, 70, 44), SkinColors[SkinColor]);
        Txt(new Rect(bx + 120, by + 64, bw - 150, 34),
            "[1] Cor do carro: " + SkinColorNames[SkinColor], stMid, Color.white);
        Txt(new Rect(bx + 30, by + 122, bw - 60, 34),
            "[2] Faixa/adesivo: " + SkinStripes[SkinStripe], stMid, Color.white);
        Txt(new Rect(bx + 30, by + 176, bw - 60, 34),
            "[3] Roupa do personagem: " + SkinOutfits[SkinOutfit], stMid, Color.white);
        Rect_(new Rect(bx + 30, by + 228, 70, 44), OutfitColor());
        Txt(new Rect(bx + 120, by + 234, bw - 150, 34),
            "Escolhas salvas automaticamente", stSmall, new Color(0.7f, 0.9f, 1f));
        Txt(new Rect(bx, by + 284, bw, 30), "[Esc/B] fechar garagem",
            new GUIStyle(stSmall) { alignment = TextAnchor.MiddleCenter }, Color.white);
    }
    public static void GarageTick()
    {
        if (Input.GetKeyDown(KeyCode.Alpha1)) CycleSkin(0, 1);
        if (Input.GetKeyDown(KeyCode.Alpha2)) CycleSkin(1, 1);
        if (Input.GetKeyDown(KeyCode.Alpha3)) CycleSkin(2, 1);
    }
}
