using UnityEngine;
using System.Collections.Generic;

// Cidade procedural 10x10 cruzamentos (ruas a cada 76 m, ~684 m de lado) com
// 6 distritos de identidade propria + circuito de 8 checkpoints pelos distritos.
// A rota do circuito usa bonus de novidade no Dijkstra (evita repetir ruas) e
// penalidade de congestionamento; obstaculos caem sobre a rota de cada trecho.
public class Station { public Vector3 ParkPos; public Vector3 PumpPos; public Vector3 EntrancePos; public string Name; }
public class NoParkZone { public Vector3 Center; public Vector3 Size; }
public class ChicaneZone { public Vector3 Center; public Vector3 Dir; public float Length; }
public class EventCenter { public Vector3 Mid; public string Type; public bool StreetNS; public int NodeA; public int NodeB; }
public class CongestionZone { public string Name; public Vector3 Center; public Vector2 Size; }

public static class City
{
    public static int EventSeedOverride = -1; // testes de balanceamento reproduziveis
    public const int N = 10;
    public const float Spacing = 76f;
    public static readonly float[] Coords = { -342f, -266f, -190f, -114f, -38f, 38f, 114f, 190f, 266f, 342f };
    public static readonly float[] BlockCenters = { -304f, -228f, -152f, -76f, 0f, 76f, 152f, 228f, 304f };
    public const float RoadW = 13f;
    public const float WorldHalf = 384f;
    public static Vector3 StartPos = new Vector3(-342f, 0f, -304f);
    public static Vector3 FinishPos = new Vector3(342f, 0f, -342f);
    // Circuito pelos distritos: Universitario -> Centro -> Parque -> Comercial
    // -> Industrial -> Comercial -> Centro -> Residencial -> chegada no sudeste.
    // Com o bonus de novidade, a rota sugerida quase nao repete ruas.
    public static readonly Vector3[] Checkpoints = {
        new Vector3(-342f, 0f, 342f),  // CP1 noroeste (Universitario)
        new Vector3(38f, 0f, 342f),    // CP2 norte (Centro)
        new Vector3(342f, 0f, 190f),   // CP3 leste (Parque)
        new Vector3(342f, 0f, -38f),   // CP4 avenida comercial leste
        new Vector3(190f, 0f, -342f),  // CP5 sul (Industrial)
        new Vector3(-114f, 0f, -38f),  // CP6 avenida comercial oeste
        new Vector3(114f, 0f, 266f),   // CP7 Centro/Parque
        new Vector3(-190f, 0f, -266f), // CP8 sudoeste (Residencial)
    };
    // Distritos por quarteirao [bz][bx], bz=8 (norte) .. 0 (sul):
    // U=Universitario C=Centro P=Parque M=Comercial I=Industrial R=Residencial
    static readonly string[] DistrictRows = {
        "UUURCCPPP", // bz=8
        "UURRCCPPP", // bz=7
        "RRRMMMMPP", // bz=6
        "RRMMMMMMR", // bz=5
        "RRMMMMMMR", // bz=4 (avenida comercial z=-38)
        "RRRRMRRII", // bz=3
        "RRRRRRIII", // bz=2
        "RRRRRRIII", // bz=1
        "RRRRRRIII", // bz=0
    };
    public static string DistrictName(char c)
    {
        switch (c)
        {
            case 'U': return "Universitario";
            case 'C': return "Centro";
            case 'P': return "Parque";
            case 'M': return "Comercial";
            case 'I': return "Industrial";
            default: return "Residencial";
        }
    }
    public static char DistrictCharAtBlock(int bx, int bz)
    {
        bx = Mathf.Clamp(bx, 0, 8); bz = Mathf.Clamp(bz, 0, 8);
        return DistrictRows[8 - bz][bx];
    }
    public static string DistrictAt(Vector3 p)
    {
        int bx = Mathf.Clamp(Mathf.FloorToInt((p.x - Coords[0]) / Spacing), 0, 8);
        int bz = Mathf.Clamp(Mathf.FloorToInt((p.z - Coords[0]) / Spacing), 0, 8);
        return DistrictName(DistrictCharAtBlock(bx, bz));
    }
    public static Color DistrictTint(char c)
    {
        switch (c)
        {
            case 'U': return new Color(0.62f, 0.5f, 0.95f);
            case 'C': return new Color(0.4f, 0.65f, 0.95f);
            case 'P': return new Color(0.25f, 0.75f, 0.35f);
            case 'M': return new Color(0.98f, 0.62f, 0.2f);
            case 'I': return new Color(0.62f, 0.55f, 0.45f);
            default: return new Color(0.85f, 0.85f, 0.5f);
        }
    }
    // Zonas de transito intenso (muito NPC, devagar, mancha no minimapa).
    public static readonly CongestionZone[] CongestionZones = {
        new CongestionZone { Name = "Centro", Center = new Vector3(38f, 0, 266f), Size = new Vector2(228f, 228f) },
        new CongestionZone { Name = "Av. Comercial", Center = new Vector3(0f, 0, -38f), Size = new Vector2(608f, 76f) },
    };
    public static bool InCongestion(Vector3 p, out string zoneName)
    {
        foreach (var z in CongestionZones)
            if (Mathf.Abs(p.x - z.Center.x) < z.Size.x / 2f && Mathf.Abs(p.z - z.Center.z) < z.Size.y / 2f)
            { zoneName = z.Name; return true; }
        zoneName = null; return false;
    }
    public static bool InCongestion(Vector3 p) { string z; return InCongestion(p, out z); }
    public static HashSet<string> Blocked = new HashSet<string>();
    public static List<Station> Stations = new List<Station>();
    public static List<NoParkZone> NoPark = new List<NoParkZone>();
    public static List<string> EventNames = new List<string>();
    public static List<string> EventSlots = new List<string>(); // onde cada obstaculo caiu (trecho/aresta)
    public static List<ChicaneZone> Chicanes = new List<ChicaneZone>();
    public static List<EventCenter> EventCenters = new List<EventCenter>();
    // Props de calcada (ponto de onibus, lixeira, hidrante, poste, placa,
    // banco): posicoes registradas p/ teste garantir nenhum sobre a pista.
    public static List<Vector3> SidewalkProps = new List<Vector3>();
    public static List<string> SidewalkPropNames = new List<string>();
    public static void RegisterProp(string name, Vector3 p)
    { SidewalkProps.Add(p); SidewalkPropNames.Add(name); }
    // Ponto esta sobre uma via (retangulo das ruas + margem)?
    public static bool OnRoad(Vector3 p, float margin = 0.8f)
    {
        float half = RoadW / 2f + margin;
        foreach (float c in Coords)
        {
            if (Mathf.Abs(p.x - c) < half && Mathf.Abs(p.z) < WorldHalf) return true;
            if (Mathf.Abs(p.z - c) < half && Mathf.Abs(p.x) < WorldHalf) return true;
        }
        return false;
    }
    public static float RouteOverlapPercent; // % da rota do circuito que repete rua
    public static int RouteEdgesTotal, RouteEdgesRepeated;
    public static float RouteLengthNoEvents; // rota otima sem bloqueios (p/ medir o desvio)
    public static Renderer[] StartLightR = new Renderer[3];
    // [no][aproximacao 0=norte 1=sul 2=leste 3=oeste] -> luzes [verde,amarelo,vermelho]
    static Renderer[][][] lightR;
    static Transform[][] lightGroups;   // [no][aproximacao] semaforo flutuante
    static Vector3[][] lightBasePos;
    static int[][] lightAppliedState;
    static bool[][] lightActive;
    public static int FloatLightCount, FloatLightColliders;
    public const float FloatLightHeight = 4.0f; // tamanho de um carro
    static Renderer[] cpBeacons = new Renderer[Checkpoints.Length];
    static List<Transform> clouds = new List<Transform>();
    static List<Transform> jets = new List<Transform>();
    static Material waterMat;
    static Material WaterMat()
    {
        if (waterMat != null) return waterMat;
        waterMat = U.BaseMat();
        waterMat.color = new Color(0.16f, 0.42f, 0.68f);
        waterMat.SetFloat("_Glossiness", 0.96f);
        waterMat.SetFloat("_Metallic", 0.35f);
        var nor = Visuals.Tex("water_normal");
        if (nor != null)
        {
            waterMat.EnableKeyword("_NORMALMAP");
            waterMat.SetTexture("_BumpMap", nor);
            waterMat.SetTextureScale("_BumpMap", new Vector2(6f, 6f));
            waterMat.SetFloat("_BumpScale", 0.6f);
        }
        return waterMat;
    }
    static int lastPhase = -1;
    public static Transform Root;

    public static int NodeId(int i, int j) { return j * N + i; }
    public static Vector3 NodePos(int id) { return new Vector3(Coords[id % N], 0f, Coords[id / N]); }
    public static int NearestNode(Vector3 p)
    {
        int bi = 0, bj = 0; float bd = 1e9f;
        for (int i = 0; i < N; i++) for (int j = 0; j < N; j++)
        { float d = (NodePos(NodeId(i, j)) - p).sqrMagnitude; if (d < bd) { bd = d; bi = i; bj = j; } }
        return NodeId(bi, bj);
    }
    public static string EdgeKey(int a, int b) { return a < b ? a + "-" + b : b + "-" + a; }
    public static bool EdgeBlocked(int a, int b) { return Blocked.Contains(EdgeKey(a, b)); }

    // Dijkstra no grafo de ruas (respeita bloqueios). jitter varia rotas dos bots;
    // avoidEdges = bonus de novidade (rua ja usada custa mais, prefere rua nova);
    // congestionPenalty faz o GPS preferir fugir das zonas de transito intenso.
    public static List<Vector3> Route(Vector3 from, Vector3 to, float jitter = 0f, System.Random rnd = null,
        HashSet<string> avoidEdges = null, float congestionPenalty = 18f)
    {
        int start = NearestNode(from), goal = NearestNode(to);
        var dist = new float[N * N]; var prev = new int[N * N]; var done = new bool[N * N];
        for (int i = 0; i < N * N; i++) { dist[i] = 1e9f; prev[i] = -1; }
        dist[start] = 0f;
        for (int iter = 0; iter < N * N; iter++)
        {
            int u = -1; float best = 1e9f;
            for (int i = 0; i < N * N; i++) if (!done[i] && dist[i] < best) { best = dist[i]; u = i; }
            if (u < 0 || u == goal) break;
            done[u] = true;
            int ux = u % N, uz = u / N;
            int[] dx = { 1, -1, 0, 0 }, dz = { 0, 0, 1, -1 };
            for (int k = 0; k < 4; k++)
            {
                int vx = ux + dx[k], vz = uz + dz[k];
                if (vx < 0 || vx > N - 1 || vz < 0 || vz > N - 1) continue;
                int v = NodeId(vx, vz);
                if (EdgeBlocked(u, v)) continue;
                float w = Spacing + (jitter > 0 && rnd != null ? (float)rnd.NextDouble() * jitter : 0f);
                if (avoidEdges != null && avoidEdges.Contains(EdgeKey(u, v))) w += 46f; // novidade
                if (congestionPenalty > 0f && InCongestion((NodePos(u) + NodePos(v)) / 2f)) w += congestionPenalty;
                if (dist[u] + w < dist[v]) { dist[v] = dist[u] + w; prev[v] = u; }
            }
        }
        var path = new List<Vector3>();
        if (prev[goal] < 0 && goal != start) { path.Add(to); return path; }
        var ids = new List<int>(); int cur = goal;
        while (cur >= 0) { ids.Add(cur); if (cur == start) break; cur = prev[cur]; }
        ids.Reverse();
        foreach (int id in ids) path.Add(NodePos(id));
        if (Vector3.Distance(path[path.Count - 1], to) > 1f) path.Add(to);
        // Remove primeiro no se ele for um desvio p/ tras (ex.: largada entre cruzamentos)
        while (path.Count > 2 &&
               Vector3.Distance(from, path[0]) + Vector3.Distance(path[0], path[1]) >
               Vector3.Distance(from, path[1]) + Spacing * 0.6f)
            path.RemoveAt(0);
        return path;
    }
    public static float RouteLength(List<Vector3> p, Vector3 from)
    {
        float L = 0f; Vector3 c = from;
        foreach (var v in p) { L += Vector3.Distance(c, v); c = v; }
        return L;
    }
    // Registra as arestas de um caminho (p/ bonus de novidade).
    public static void AddPathEdges(List<Vector3> path, HashSet<string> used)
    {
        for (int i = 0; i + 1 < path.Count; i++)
        {
            int a = NearestNode(path[i]), b = NearestNode(path[i + 1]);
            if (a != b) used.Add(EdgeKey(a, b));
        }
    }
    // Rota completa do circuito (largada -> CP1..CP8 -> chegada) com novidade,
    // medindo quantas ruas se repetem (objetivo: minimo possivel).
    public static float SuggestedRouteLength()
    {
        float total = 0f; Vector3 from = StartPos;
        var used = new HashSet<string>();
        var counts = new Dictionary<string, int>();
        var legs = new List<Vector3>(Checkpoints); legs.Add(FinishPos);
        foreach (var dest in legs)
        {
            var path = Route(from, dest, 0f, null, used);
            total += RouteLength(path, from);
            for (int i = 0; i + 1 < path.Count; i++)
            {
                int a = NearestNode(path[i]), b = NearestNode(path[i + 1]);
                if (a == b) continue;
                string k = EdgeKey(a, b);
                counts[k] = counts.ContainsKey(k) ? counts[k] + 1 : 1;
            }
            AddPathEdges(path, used);
            from = dest;
        }
        RouteEdgesTotal = 0; RouteEdgesRepeated = 0;
        foreach (var kv in counts)
        {
            RouteEdgesTotal += kv.Value;
            if (kv.Value > 1) RouteEdgesRepeated += kv.Value - 1;
        }
        RouteOverlapPercent = RouteEdgesTotal > 0 ? 100f * RouteEdgesRepeated / RouteEdgesTotal : 0f;
        return total;
    }
    // Aresta de rua onde o ponto esta (p/ registrar ruas ja usadas pelo jogador).
    public static bool EdgeAt(Vector3 p, out string key)
    {
        key = null;
        float bestD = RoadW / 2f + 1f;
        for (int i = 0; i < N; i++)
        {
            float dv = Mathf.Abs(p.x - Coords[i]);
            if (dv < bestD && p.z > Coords[0] && p.z < Coords[N - 1])
            {
                int j = Mathf.Clamp(Mathf.FloorToInt((p.z - Coords[0]) / Spacing), 0, N - 2);
                bestD = dv; key = EdgeKey(NodeId(i, j), NodeId(i, j + 1));
            }
            float dh = Mathf.Abs(p.z - Coords[i]);
            if (dh < bestD && p.x > Coords[0] && p.x < Coords[N - 1])
            {
                int j = Mathf.Clamp(Mathf.FloorToInt((p.x - Coords[0]) / Spacing), 0, N - 2);
                bestD = dh; key = EdgeKey(NodeId(j, i), NodeId(j + 1, i));
            }
        }
        return key != null;
    }
    // Calcada = dentro da cidade, longe do centro de qualquer rua, fora de posto.
    public static bool IsOnSidewalk(Vector3 p)
    {
        if (Mathf.Abs(p.x) > Coords[N - 1] + RoadW / 2f || Mathf.Abs(p.z) > Coords[N - 1] + RoadW / 2f)
            return false;
        float dRoad = 1e9f;
        foreach (float c in Coords)
        {
            dRoad = Mathf.Min(dRoad, Mathf.Abs(p.x - c));
            dRoad = Mathf.Min(dRoad, Mathf.Abs(p.z - c));
        }
        if (dRoad < RoadW / 2f + 0.8f) return false;
        foreach (var st in Stations)
            if (Vector3.Distance(new Vector3(p.x, 0, p.z), st.ParkPos) < 42f) return false;
        return true;
    }
    // Distancia Manhattan do checkpoint idx ate a chegada (passando pelos demais).
    public static float RemainingFromCheckpoint(int idx)
    {
        float total = 0f; Vector3 from = idx < Checkpoints.Length ? Checkpoints[idx] : FinishPos;
        for (int i = idx + 1; i < Checkpoints.Length; i++)
        { total += Manhattan(from, Checkpoints[i]); from = Checkpoints[i]; }
        total += Manhattan(from, FinishPos);
        return total;
    }
    public static float Manhattan(Vector3 a, Vector3 b)
    { return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.z - b.z); }

    // ---------- Semaforos ----------
    // Aproximacoes: 0 = viajando p/ norte, 1 = sul, 2 = leste, 3 = oeste.
    public static readonly Vector3[] ApproachDir = {
        new Vector3(0, 0, 1), new Vector3(0, 0, -1), new Vector3(1, 0, 0), new Vector3(-1, 0, 0) };
    public const float StopLineDist = RoadW / 2f + 2.2f; // linha de parada antes da faixa
    public const float LightCycle = 10f;
    public static Vector3 RightOf(Vector3 dir) { return Vector3.Cross(Vector3.up, dir); }
    public static int LightState(int node, bool northSouth) // 0 verde 1 amarelo 2 vermelho
    {
        float t = (Time.time + (node % N) * 2.1f + (node / N) * 3.3f) % LightCycle;
        if (northSouth) return t < 4.2f ? 0 : t < 4.9f ? 1 : 2;
        return (t >= 5.4f && t < 9.2f) ? 0 : (t >= 9.2f && t < 9.9f) ? 1 : 2;
    }
    public static int LightStateForApproach(int node, int approach)
    { return LightState(node, approach < 2); }
    public static int LightCycleIndex() { return (int)(Time.time / LightCycle); }

    // O carro cruzou a LINHA DE PARADA entrando no cruzamento pela aproximacao dele?
    // So conta: avancando (speed>1.5), alinhado com a aproximacao, dentro da largura
    // da rua, cruzando o plano da linha de fora p/ dentro. Virar dentro do cruzamento,
    // sair dele, re ou sinal que fecha com o carro dentro NAO geram cruzamento novo.
    public static bool CrossedStopLine(Vector3 prev, Vector3 pos, Vector3 forward, float speed,
        out int node, out int approach)
    {
        node = -1; approach = -1;
        if (speed < 1.5f) return false;
        int n = NearestNode((prev + pos) * 0.5f);
        Vector3 np = NodePos(n);
        if (Vector3.Distance(pos, np) > 30f) return false;
        for (int a = 0; a < 4; a++)
        {
            Vector3 dir = ApproachDir[a];
            if (Vector3.Dot(forward, dir) < 0.7f) continue;
            Vector3 stopCenter = np - dir * StopLineDist;
            float sPrev = Vector3.Dot(prev - stopCenter, dir);
            float sPos = Vector3.Dot(pos - stopCenter, dir);
            if (sPrev >= 0f || sPos < 0f) continue;
            float lateral = Vector3.Dot(pos - np, RightOf(dir));
            if (Mathf.Abs(lateral) > RoadW / 2f + 1.5f) continue;
            node = n; approach = a;
            return true;
        }
        return false;
    }
    // Proximo semaforo da SUA aproximacao (p/ HUD e bonus de parada).
    public static bool ApproachAhead(Vector3 pos, Vector3 forward, float maxDist,
        out int node, out int approach, out float distToLine)
    {
        node = -1; approach = -1; distToLine = 1e9f;
        for (int n = 0; n < N * N; n++)
        {
            Vector3 np = NodePos(n);
            if (Vector3.Distance(pos, np) > maxDist + StopLineDist + 4f) continue;
            for (int a = 0; a < 4; a++)
            {
                Vector3 dir = ApproachDir[a];
                if (Vector3.Dot(forward, dir) < 0.7f) continue;
                Vector3 stopCenter = np - dir * StopLineDist;
                float s = Vector3.Dot(pos - stopCenter, dir); // negativo = antes da linha
                if (s > -1.5f || s < -maxDist) continue;
                float lateral = Vector3.Dot(pos - np, RightOf(dir));
                if (Mathf.Abs(lateral) > RoadW / 2f + 1.5f) continue;
                if (-s < distToLine) { distToLine = -s; node = n; approach = a; }
            }
        }
        return node >= 0;
    }
    public static int SpeedLimitAt(Vector3 p)
    {
        // Avenidas 60: horizontais z=-190/-38/114 e verticais x=-342 (largada) e x=38.
        foreach (float c in new[] { -190f, -38f, 114f })
            if (Mathf.Abs(p.z - c) < RoadW / 2f + 2f) return 60;
        if (Mathf.Abs(p.x + 342f) < RoadW / 2f + 2f || Mathf.Abs(p.x - 38f) < RoadW / 2f + 2f) return 60;
        return 50; // ruas comuns 50 (cidade maior, corrida sem virar maratona)
    }

    // V6: superficies PBR com texturas 1024 geradas (Tools/textures).
    static Material RoadMat()
    {
        return Visuals.Pbr("asphalt", Color.white, new Vector2(2.5f, 140f));
    }
    static Material SidewalkMat(Color tint)
    {
        return Visuals.Pbr("sidewalk", tint, new Vector2(18f, 18f));
    }
    static Material ZebraMat()
    {
        if (Visuals.Tex("zebra_albedo") != null)
            return Visuals.Pbr("zebra", Color.white, Vector2.one);
        var tex = new Texture2D(128, 32);
        for (int y = 0; y < 32; y++) for (int x = 0; x < 128; x++)
            tex.SetPixel(x, y, (x % 32 < 18) ? new Color(0.95f, 0.95f, 0.92f) : new Color(0.23f, 0.23f, 0.26f));
        tex.Apply();
        var m = U.BaseMat(); m.mainTexture = tex; m.SetFloat("_Glossiness", 0.05f);
        return m;
    }
    // Faixa central tracejada amarela (textura alpha gerada, tira longa).
    static Material dashMat;
    static Material DashMat()
    {
        if (dashMat != null) return dashMat;
        var tex = new Texture2D(16, 64);
        for (int y = 0; y < 64; y++) for (int x = 0; x < 16; x++)
            tex.SetPixel(x, y, y < 34 ? new Color(0.98f, 0.8f, 0.2f, 1f) : new Color(0, 0, 0, 0));
        tex.Apply(); tex.wrapMode = TextureWrapMode.Repeat;
        dashMat = U.BaseMat(); dashMat.mainTexture = tex;
        dashMat.mainTextureScale = new Vector2(1f, 120f);
        dashMat.SetFloat("_Mode", 3f);
        dashMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        dashMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        dashMat.SetInt("_ZWrite", 0);
        dashMat.DisableKeyword("_ALPHATEST_ON"); dashMat.EnableKeyword("_ALPHABLEND_ON");
        dashMat.renderQueue = 2940;
        dashMat.SetFloat("_Glossiness", 0.25f);
        return dashMat;
    }
    static Material edgeMat;
    static Material EdgeMat()
    {
        if (edgeMat == null)
        {
            edgeMat = U.BaseMat(); edgeMat.color = new Color(0.92f, 0.92f, 0.9f);
            edgeMat.SetFloat("_Glossiness", 0.3f);
        }
        return edgeMat;
    }
    static void RoadStrip(Vector3 pos, float yaw, float width, Material mat, string name)
    {
        var p = GameObject.CreatePrimitive(PrimitiveType.Plane); p.name = name;
        p.transform.SetParent(Root, false);
        p.transform.position = pos;
        p.transform.rotation = Quaternion.Euler(0, yaw, 0);
        p.transform.localScale = new Vector3(width / 10f, 1f, 72f);
        p.GetComponent<Renderer>().sharedMaterial = mat;
        p.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        p.GetComponent<Renderer>().receiveShadows = true;
        Object.Destroy(p.GetComponent<Collider>());
    }
    // Ceu gradiente procedural (horizonte quente -> azul no topo)
    public static bool HdriSkyActive;
    static void BuildSky()
    {
        // V7: HDRI CC0 Poly Haven (Kloofendal 48d Partly Cloudy Pure Sky 2K,
        // Tools/textures/import_cc0.py) como skybox panoramico + reflexo do
        // ambiente. Sem o arquivo (clone limpo), cai no gradiente procedural.
        var hdri = Resources.Load<Texture2D>("Textures/sky_hdri");
        var skyShader = Shader.Find("Skybox/Panoramic");
        if (hdri != null && skyShader != null)
        {
            var skyMat = U.BaseMat();
            skyMat.shader = skyShader;
            skyMat.SetTexture("_MainTex", hdri);
            skyMat.SetFloat("_Exposure", 0.78f);
            skyMat.SetFloat("_Rotation", 118f); // sol do HDRI ~ direcao do nosso sol
            RenderSettings.skybox = skyMat;
            HdriSkyActive = true;
            return;
        }
        HdriSkyActive = false;
        var tex = new Texture2D(1, 256);
        for (int y = 0; y < 256; y++)
        {
            float t = y / 255f;
            Color c = t < 0.5f
                ? Color.Lerp(new Color(0.98f, 0.9f, 0.78f), new Color(0.62f, 0.78f, 0.95f), t * 2f)
                : Color.Lerp(new Color(0.5f, 0.7f, 0.94f), new Color(0.18f, 0.42f, 0.85f), (t - 0.5f) * 2f);
            tex.SetPixel(0, y, c);
        }
        tex.Apply(); tex.wrapMode = TextureWrapMode.Clamp;
        var sky = U.BaseMat();
        sky.shader = Shader.Find("Skybox/Panoramic") != null ? Shader.Find("Skybox/Panoramic") : sky.shader;
        if (sky.shader.name.Contains("Panoramic"))
        {
            sky.SetTexture("_MainTex", tex);
            sky.SetFloat("_Exposure", 0.82f);
            RenderSettings.skybox = sky;
        }
    }

    public static void Build()
    {
        Root = new GameObject("Cidade").transform;
        Blocked.Clear(); Stations.Clear(); NoPark.Clear(); EventNames.Clear(); EventSlots.Clear(); Chicanes.Clear(); EventCenters.Clear();
        SidewalkProps.Clear(); SidewalkPropNames.Clear();
        clouds.Clear(); jets.Clear(); swayTrees.Clear(); lastPhase = -1;
        lightR = new Renderer[N * N][][];
        lightGroups = new Transform[N * N][]; lightBasePos = new Vector3[N * N][];
        lightAppliedState = new int[N * N][]; lightActive = new bool[N * N][];
        FloatLightCount = 0; FloatLightColliders = 0;
        var rnd = new System.Random(7);

        // Luz/ceu V5 (consenso Gemini+Claude+Codex): Trilight, sol quente,
        // fog alinhado ao culling (esconde pop-in), sombras mais curtas/nitidas.
        RenderSettings.fog = true; RenderSettings.fogColor = new Color(0.79f, 0.85f, 0.9f);
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 240f; RenderSettings.fogEndDistance = 680f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.5f, 0.66f, 0.84f);
        RenderSettings.ambientEquatorColor = new Color(0.85f, 0.82f, 0.77f);
        RenderSettings.ambientGroundColor = new Color(0.29f, 0.3f, 0.32f);
        QualitySettings.shadowDistance = 120f;
        QualitySettings.shadowCascades = 2;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable; // Claude V7
        BuildSky();
        var sun = new GameObject("Sol").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.3f; sun.color = new Color(1f, 0.945f, 0.84f);
        sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.72f; sun.transform.rotation = Quaternion.Euler(46f, -34f, 0f);
        sun.shadowBias = 0.03f; sun.shadowNormalBias = 0.4f;
        Visuals.BuildReflectionProbes(Root);

        var ground = U.Box(Root, "Grama", new Vector3(0, -0.55f, 0), new Vector3(1700, 1, 1700), new Color(0.32f, 0.56f, 0.3f)); // colisor = chao dos carros
        ground.GetComponent<Renderer>().sharedMaterial = Visuals.Pbr("grass", new Color(0.52f, 0.72f, 0.52f), new Vector2(150f, 150f));
        for (int i = 0; i < 14; i++)
        {
            float a = i / 14f * Mathf.PI * 2f;
            var hill = U.Sph(Root, "Colina", new Vector3(Mathf.Cos(a) * 700f, -10f, Mathf.Sin(a) * 700f), 95f + (i % 3) * 28f, new Color(0.3f, 0.55f, 0.35f));
            hill.transform.localScale = new Vector3(hill.transform.localScale.x, 40f, hill.transform.localScale.z);
            hill.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        for (int i = 0; i < (HdriSkyActive ? 0 : 14); i++)
        {
            var cl = new GameObject("Nuvem").transform; cl.SetParent(Root, false);
            cl.position = new Vector3(rnd.Next(-560, 560), 95 + rnd.Next(0, 30), rnd.Next(-560, 560));
            for (int k = 0; k < 4; k++)
            {
                var puff = U.Sph(cl, "p", new Vector3(k * 8f - 12f, rnd.Next(-1, 2), rnd.Next(-3, 3)), 6f + rnd.Next(0, 5), new Color(1f, 1f, 1f));
                puff.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            clouds.Add(cl);
        }

        // Ruas (comprimento cobrindo a grade + margem)
        var roadMat = RoadMat(); var zebra = ZebraMat();
        float roadLen = (Coords[N - 1] - Coords[0] + 36f) / 10f;
        foreach (float c in Coords)
        {
            var ns = GameObject.CreatePrimitive(PrimitiveType.Plane); ns.name = "RuaNS";
            ns.transform.SetParent(Root, false); ns.transform.position = new Vector3(c, 0.02f, 0);
            ns.transform.localScale = new Vector3(RoadW / 10f, 1f, roadLen);
            ns.GetComponent<Renderer>().sharedMaterial = roadMat;
            Object.Destroy(ns.GetComponent<Collider>());
            var ew = GameObject.CreatePrimitive(PrimitiveType.Plane); ew.name = "RuaEW";
            ew.transform.SetParent(Root, false); ew.transform.position = new Vector3(0, 0.03f, c);
            ew.transform.rotation = Quaternion.Euler(0, 90, 0);
            ew.transform.localScale = new Vector3(RoadW / 10f, 1f, roadLen);
            ew.GetComponent<Renderer>().sharedMaterial = roadMat;
            Object.Destroy(ew.GetComponent<Collider>());
        }
        // Marcacoes viarias em geometria: faixa central tracejada + bordas
        foreach (float c in Coords)
        {
            RoadStrip(new Vector3(c, 0.055f, 0), 0f, 0.22f, DashMat(), "FaixaCentral");
            RoadStrip(new Vector3(0, 0.055f, c), 90f, 0.22f, DashMat(), "FaixaCentral");
            foreach (float off in new[] { -RoadW / 2f + 0.45f, RoadW / 2f - 0.45f })
            {
                RoadStrip(new Vector3(c + off, 0.05f, 0), 0f, 0.18f, EdgeMat(), "FaixaBorda");
                RoadStrip(new Vector3(0, 0.05f, c + off), 90f, 0.18f, EdgeMat(), "FaixaBorda");
            }
        }
        // Faixas de pedestre + 4 semaforos por cruzamento
        for (int i = 0; i < N; i++) for (int j = 0; j < N; j++)
        {
            Vector3 n = NodePos(NodeId(i, j));
            for (int k = 0; k < 4; k++)
            {
                var p = GameObject.CreatePrimitive(PrimitiveType.Plane); p.name = "Faixa";
                p.transform.SetParent(Root, false);
                float off = RoadW / 2f + 1.6f;
                Vector3 pos = n + (k == 0 ? new Vector3(0, 0, off) : k == 1 ? new Vector3(0, 0, -off) : k == 2 ? new Vector3(off, 0, 0) : new Vector3(-off, 0, 0));
                p.transform.position = pos + Vector3.up * 0.045f;
                p.transform.rotation = Quaternion.Euler(0, k < 2 ? 0 : 90, 0);
                p.transform.localScale = new Vector3(RoadW / 10f, 1f, 0.32f);
                p.GetComponent<Renderer>().sharedMaterial = zebra;
                p.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Object.Destroy(p.GetComponent<Collider>());
            }
            BuildTrafficLights(n, NodeId(i, j));
        }

        // Quarteiroes 9x9 por DISTRITO (cada um com arquitetura/paleta propria)
        Color[] palette = { new Color(0.95f,0.75f,0.55f), new Color(0.65f,0.8f,0.95f), new Color(0.95f,0.65f,0.6f),
            new Color(0.75f,0.9f,0.7f), new Color(0.9f,0.85f,0.6f), new Color(0.8f,0.7f,0.95f), new Color(0.95f,0.9f,0.85f) };
        // Postos espalhados pelos distritos (entrada pela rua ao sul do quarteirao)
        int[,] stationBlocks = { {1,5}, {4,7}, {7,5}, {2,2}, {5,3}, {8,2}, {0,6} };
        for (int bx = 0; bx < 9; bx++) for (int bz = 0; bz < 9; bz++)
        {
            Vector3 center = new Vector3(BlockCenters[bx], 0, BlockCenters[bz]);
            char dist = DistrictCharAtBlock(bx, bz);
            Color walkC = dist == 'P' ? new Color(0.4f, 0.62f, 0.36f)
                : dist == 'I' ? new Color(0.52f, 0.5f, 0.48f)
                : dist == 'M' ? new Color(0.66f, 0.6f, 0.55f)
                : new Color(0.6f, 0.6f, 0.58f);
            var walk = U.Box(Root, "Calcada", center + Vector3.up * 0.09f, new Vector3(63, 0.18f, 63), walkC, false);
            walk.GetComponent<Renderer>().sharedMaterial = dist == 'P'
                ? Visuals.Pbr("grass", new Color(0.62f, 0.85f, 0.62f), new Vector2(26f, 26f))
                : SidewalkMat(walkC);
            walk.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // Meio-fio elevado nas 4 bordas do quarteirao (silhueta da rua)
            Color curbC = new Color(0.78f, 0.78f, 0.8f);
            U.Box(Root, "MeioFio", center + new Vector3(0, 0.16f, -31.7f), new Vector3(63.4f, 0.32f, 0.55f), curbC, false);
            U.Box(Root, "MeioFio", center + new Vector3(0, 0.16f, 31.7f), new Vector3(63.4f, 0.32f, 0.55f), curbC, false);
            U.Box(Root, "MeioFio", center + new Vector3(-31.7f, 0.16f, 0), new Vector3(0.55f, 0.32f, 63.4f), curbC, false);
            U.Box(Root, "MeioFio", center + new Vector3(31.7f, 0.16f, 0), new Vector3(0.55f, 0.32f, 63.4f), curbC, false);
            bool isStation = false;
            for (int stI = 0; stI < stationBlocks.GetLength(0); stI++)
                if (stationBlocks[stI, 0] == bx && stationBlocks[stI, 1] == bz) isStation = true;
            if (isStation) { BuildStation(center, Stations.Count); continue; }
            if (bx == 8 && bz == 8) { BuildHillPark(center); continue; }
            if (dist == 'C') BuildCentroBlock(center, rnd, palette);
            else if (dist == 'M') BuildComercialBlock(center, rnd, palette);
            else if (dist == 'I') BuildIndustrialBlock(center, rnd);
            else if (dist == 'P') BuildParqueBlock(center, rnd, bx, bz);
            else if (dist == 'U') BuildUniversitarioBlock(center, rnd, palette);
            else BuildResidencialBlock(center, rnd, palette);
        }
        // Postes de luz e placas de limite
        foreach (float c in Coords)
        {
            for (float t = -304f; t <= 304f; t += 76f)
            {
                Lamp(new Vector3(c + RoadW / 2f + 1f, 0, t));
                Lamp(new Vector3(t, 0, c - RoadW / 2f - 1f));
            }
            int vLim = (c == -342f || c == 38f) ? 60 : 50;
            int hLim = (c == -190f || c == -38f || c == 114f) ? 60 : 50;
            SpeedSign(new Vector3(c + RoadW / 2f + 1.2f, 0, -304f), vLim, 180f);
            SpeedSign(new Vector3(c - RoadW / 2f - 1.2f, 0, 304f), vLim, 0f);
            SpeedSign(new Vector3(-304f, 0, c - RoadW / 2f - 1.2f), hLim, 90f);
            SpeedSign(new Vector3(304f, 0, c + RoadW / 2f + 1.2f), hLim, 270f);
        }
        // Props de rua modelados (V6): lixeiras, hidrantes e pontos de onibus
        // nas calcadas, fora da pista, sem colisor (decoracao atravessavel).
        for (int i = 0; i < Coords.Length; i++)
        {
            float c = Coords[i];
            for (int j = 0; j < Coords.Length; j++)
            {
                float d = Coords[j];
                if ((i + j) % 3 == 0)
                    StreetProp("prop_trash", new Vector3(c + RoadW / 2f + 2.2f, 0, d + RoadW / 2f + 2.2f), (i * 40 + j * 25) % 360);
                if ((i * 2 + j) % 5 == 0)
                    StreetProp("prop_hydrant", new Vector3(c - RoadW / 2f - 2.2f, 0, d + RoadW / 2f + 2.2f), 0f);
            }
        }
        // V7 (bug do playtest): t andava de -266 em passos de 152 = exatamente
        // as coordenadas das ruas TRANSVERSAIS (-266,-114,38,190), entao o
        // ponto de onibus nascia no meio do cruzamento/via transversal.
        // Agora t = centros de quarteirao (meio da quadra, sobre a calcada).
        foreach (float c in new[] { -342f, 38f })
            foreach (float t in new[] { -228f, -76f, 76f, 228f })
                StreetProp("prop_busstop", new Vector3(c + RoadW / 2f + 3.2f, 0, t), -90f);
        foreach (float c in new[] { -190f, -38f, 114f })
            foreach (float t in new[] { -228f, -76f, 76f, 228f })
                StreetProp("prop_busstop", new Vector3(t, 0, c - RoadW / 2f - 3.2f), 0f);
        // Entorno da cidade
        for (float t = -342f; t <= 342f; t += 38f)
        {
            Tree(new Vector3(-378f, 0, t)); Tree(new Vector3(378f, 0, t + 19f));
            Tree(new Vector3(t, 0, -378f)); Tree(new Vector3(t + 19f, 0, 378f));
        }
        for (int i = 0; i < 16; i++)
        {
            float t = -320f + i * 43f;
            var h1 = U.Box(Root, "Casa", new Vector3(-412f, 3.5f, t), new Vector3(12f, 7f, 14f), Color.white);
            h1.GetComponent<Renderer>().sharedMaterial = Visuals.FacadePbr('R', palette[i % palette.Length]);
            U.Box(Root, "TelhadoCasa", new Vector3(-412f, 7.4f, t), new Vector3(13f, 0.8f, 15f), new Color(0.6f, 0.3f, 0.22f), false);
            var h2 = U.Box(Root, "Casa", new Vector3(t, 3.5f, -412f), new Vector3(14f, 7f, 12f), Color.white);
            h2.GetComponent<Renderer>().sharedMaterial = Visuals.FacadePbr('R', palette[(i + 3) % palette.Length]);
            U.Box(Root, "TelhadoCasa", new Vector3(t, 7.4f, -412f), new Vector3(15f, 0.8f, 13f), new Color(0.6f, 0.3f, 0.22f), false);
        }
        // Telhados com textura de telha PBR
        foreach (var r in Root.GetComponentsInChildren<Renderer>(true))
            if (r.gameObject.name.StartsWith("Telhado"))
                r.sharedMaterial = Visuals.Pbr("roof", Color.white, new Vector2(4f, 4f));
        BuildStartFinish();
        BuildCheckpointArches();
        BuildNoParkZones();
        BuildEvents(new System.Random(EventSeedOverride >= 0 ? EventSeedOverride : System.DateTime.Now.Millisecond + 13));
    }


    // ---------- Distritos ----------
    static void BuildCentroBlock(Vector3 center, System.Random rnd, Color[] palette)
    {
        // Torres altas de vidro + praca com arvores
        Color[] glass = { new Color(0.85f,0.92f,1f), new Color(0.95f,1f,1f), new Color(0.78f,0.88f,1f) };
        for (int q = 0; q < 2; q++)
        {
            float h = 30f + rnd.Next(0, 20);
            Vector3 bp = center + new Vector3(q == 0 ? -15f : 15f, h / 2f, q == 0 ? -12f : 12f);
            if (q == 1)
            {
                // Predio modular modelado no Blender (platibanda, marquise,
                // caixa d'agua/AC no telhado), escalado p/ a altura do bloco.
                var bm = Visuals.SpawnModel("prop_building", Root, glass[rnd.Next(glass.Length)]);
                if (bm != null)
                {
                    bm.transform.position = new Vector3(bp.x, 0f, bp.z);
                    bm.transform.rotation = Quaternion.Euler(0, 180, 0);
                    bm.transform.localScale = new Vector3(1.05f, h / 30f, 1.05f);
                    var bc = bm.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0, 15f, 0); bc.size = new Vector3(20f, 30f, 20f);
                    continue;
                }
            }
            var b = U.Box(Root, "TorreCentro", bp, new Vector3(22f, h, 22f), Color.white);
            b.GetComponent<Renderer>().sharedMaterial = Visuals.FacadePbr('C', glass[rnd.Next(glass.Length)]);
            U.Box(Root, "Telhado", bp + Vector3.up * (h / 2f + 0.4f), new Vector3(23f, 0.8f, 23f), new Color(0.25f, 0.3f, 0.38f), false);
            // Recuo no topo (silhueta menos caixa) + caixa de telhado
            var setback = U.Box(Root, "RecuoTopo", bp + Vector3.up * (h / 2f + 2.6f), new Vector3(15f, 3.6f, 15f), Color.white);
            setback.GetComponent<Renderer>().sharedMaterial = Visuals.FacadePbr('C', glass[rnd.Next(glass.Length)]);
            U.Box(Root, "CaixaTelhado", bp + new Vector3(4f, h / 2f + 5.2f, -3f), new Vector3(5f, 1.8f, 4f),
                new Color(0.45f, 0.47f, 0.5f), false);
            if (q == 0) U.Cyl(Root, "Antena", bp + Vector3.up * (h / 2f + 3f), 0.12f, 5f, new Color(0.4f, 0.42f, 0.46f), false);
        }
        Tree(center + new Vector3(-26, 0, 24)); Tree(center + new Vector3(26, 0, -24));
        U.Box(Root, "PracaCentro", center + Vector3.up * 0.22f, new Vector3(16, 0.12f, 16), new Color(0.72f, 0.7f, 0.66f), false);
    }
    static void BuildComercialBlock(Vector3 center, System.Random rnd, Color[] palette)
    {
        // Lojas baixas coloridas com toldo e letreiro
        string[] shops = { "LOJA", "CAFE", "MERCADO", "FARMACIA", "PADARIA", "LIVRARIA", "PIZZARIA", "OFICINA" };
        for (int q = 0; q < 3; q++)
        {
            float h = 7f + rnd.Next(0, 5);
            Vector3 bp = center + new Vector3(-20f + q * 20f, h / 2f, q % 2 == 0 ? -14f : 14f);
            var b = U.Box(Root, "Loja", bp, new Vector3(17f, h, 20f), Color.white);
            b.GetComponent<Renderer>().sharedMaterial = Visuals.FacadePbr('M', palette[rnd.Next(palette.Length)]);
            U.Box(Root, "TelhadoLoja", bp + Vector3.up * (h / 2f + 0.3f), new Vector3(18f, 0.6f, 21f), new Color(0.5f, 0.35f, 0.3f), false);
            float front = bp.z < center.z ? -10.4f : 10.4f;
            var awn = U.Box(Root, "Toldo", bp + new Vector3(0, 3.1f - h / 2f, front), new Vector3(15f, 0.18f, 2.6f),
                palette[rnd.Next(palette.Length)], false, 0.15f);
            awn.transform.rotation = Quaternion.Euler(front < 0 ? 18f : -18f, 0, 0);
            // Fachada sul (front<0) e lida de -Z: identidade. Fachada norte: 180.
            // Dupla-face: de dentro/tras nunca aparece espelhado.
            U.TextDouble(Root, shops[rnd.Next(shops.Length)],
                bp + new Vector3(0, h / 2f - 1.1f, front * 1.01f), 0.11f, Color.white,
                front < 0 ? Quaternion.identity : Quaternion.Euler(0, 180, 0), 0.04f);
        }
        Tree(center + new Vector3(28, 0, 28)); Tree(center + new Vector3(-28, 0, -28));
    }
    static void BuildResidencialBlock(Vector3 center, System.Random rnd, Color[] palette)
    {
        // Casinhas com cerca e muitas arvores
        for (int q = 0; q < 2; q++)
        {
            float h = 5.5f + rnd.Next(0, 3);
            Vector3 bp = center + new Vector3(q == 0 ? -15f : 15f, h / 2f, q == 0 ? 12f : -12f);
            var b = U.Box(Root, "Casinha", bp, new Vector3(15f, h, 13f), Color.white);
            b.GetComponent<Renderer>().sharedMaterial = Visuals.FacadePbr('R', palette[rnd.Next(palette.Length)]);
            var roof = U.Box(Root, "TelhadoCasa", bp + new Vector3(0, h / 2f + 1.35f, -3.1f), new Vector3(16.5f, 0.35f, 7.4f),
                new Color(0.62f, 0.32f, 0.22f), false);
            roof.transform.rotation = Quaternion.Euler(-20f, 0, 0);
            var roof2 = U.Box(Root, "TelhadoCasa", bp + new Vector3(0, h / 2f + 1.35f, 3.1f), new Vector3(16.5f, 0.35f, 7.4f),
                new Color(0.68f, 0.36f, 0.25f), false);
            roof2.transform.rotation = Quaternion.Euler(20f, 0, 0);
        }
        // Cerca baixa ao redor do lote
        Color fence = new Color(0.92f, 0.9f, 0.85f);
        U.Box(Root, "Cerca", center + new Vector3(0, 0.55f, -29f), new Vector3(58, 1.1f, 0.25f), fence, false);
        U.Box(Root, "Cerca", center + new Vector3(0, 0.55f, 29f), new Vector3(58, 1.1f, 0.25f), fence, false);
        U.Box(Root, "Cerca", center + new Vector3(-29f, 0.55f, 0), new Vector3(0.25f, 1.1f, 58), fence, false);
        U.Box(Root, "Cerca", center + new Vector3(29f, 0.55f, 0), new Vector3(0.25f, 1.1f, 58), fence, false);
        Tree(center + new Vector3(-26, 0, -24)); Tree(center + new Vector3(26, 0, 24)); Tree(center + new Vector3(0, 0, 26));
    }
    static void BuildIndustrialBlock(Vector3 center, System.Random rnd)
    {
        // Galpao + chamine + conteineres
        var wh = U.Box(Root, "Galpao", center + new Vector3(-6f, 4.5f, 8f), new Vector3(38f, 9f, 26f), Color.white);
        wh.GetComponent<Renderer>().sharedMaterial = Visuals.FacadePbr('I', new Color(0.85f, 0.83f, 0.8f));
        U.Box(Root, "TelhadoGalpao", center + new Vector3(-6f, 9.4f, 8f), new Vector3(39f, 0.7f, 27f), new Color(0.4f, 0.42f, 0.46f), false);
        U.Cyl(Root, "Chamine", center + new Vector3(20f, 11f, 16f), 1.6f, 22f, new Color(0.7f, 0.45f, 0.38f));
        U.Cyl(Root, "ChamineTopo", center + new Vector3(20f, 22.4f, 16f), 1.85f, 1.2f, new Color(0.35f, 0.33f, 0.34f), false);
        for (int i = 0; i < 3; i++)
            U.Sph(Root, "Fumaca", center + new Vector3(20f + i * 1.6f, 24f + i * 1.8f, 16f), 1.5f + i * 0.7f, new Color(0.92f, 0.93f, 0.95f));
        Color[] cont = { new Color(0.85f,0.35f,0.2f), new Color(0.2f,0.45f,0.85f), new Color(0.25f,0.7f,0.4f), new Color(0.9f,0.65f,0.15f) };
        for (int i = 0; i < 4; i++)
        {
            Vector3 cp = center + new Vector3(-20f + (i % 2) * 14f, 1.4f + (i / 2) * 2.9f, -20f);
            U.Box(Root, "Conteiner", cp, new Vector3(12f, 2.8f, 5f), cont[rnd.Next(cont.Length)]);
        }
        U.Box(Root, "PatioIndustrial", center + new Vector3(14f, 0.2f, -18f), new Vector3(24, 0.1f, 20), new Color(0.5f, 0.5f, 0.52f), false);
    }
    static void BuildParqueBlock(Vector3 center, System.Random rnd, int bx, int bz)
    {
        // Verde denso, caminhos, lago em alguns quarteiroes, bancos
        U.Box(Root, "CaminhoParque", center + Vector3.up * 0.2f, new Vector3(60, 0.1f, 4), new Color(0.82f, 0.76f, 0.62f), false);
        U.Box(Root, "CaminhoParque", center + Vector3.up * 0.21f, new Vector3(4, 0.1f, 60), new Color(0.82f, 0.76f, 0.62f), false);
        if ((bx + bz) % 2 == 0)
        {
            var lake = U.Cyl(Root, "Lago", center + new Vector3(13f, 0.16f, -13f), 11f, 0.22f, new Color(0.3f, 0.65f, 0.95f), false);
            lake.GetComponent<Renderer>().sharedMaterial = WaterMat();
        }
        for (int i = 0; i < 6; i++)
            Tree(center + new Vector3(rnd.Next(-26, 27), 0, rnd.Next(-26, 27)));
        for (int i = 0; i < 2; i++)
        {
            RegisterProp("prop_bench", center + new Vector3(-8f + i * 16f, 0, 4f));
            var bench = Visuals.SpawnModel("prop_bench", Root, Color.white);
            if (bench != null) bench.transform.position = center + new Vector3(-8f + i * 16f, 0.18f, 4f);
            else U.Box(Root, "BancoParque", center + new Vector3(-8f + i * 16f, 0.55f, 4f), new Vector3(3.2f, 0.35f, 1f),
                new Color(0.55f, 0.38f, 0.24f), false);
        }
        U.TextDouble(Root, "PARQUE", center + new Vector3(0, 3.4f, -29f), 0.13f, new Color(0.15f, 0.45f, 0.2f), Quaternion.identity, 0.05f);
        U.TextDouble(Root, "PARQUE", center + new Vector3(0, 3.4f, 29f), 0.13f, new Color(0.15f, 0.45f, 0.2f), Quaternion.Euler(0, 180, 0), 0.05f);
    }
    static void BuildUniversitarioBlock(Vector3 center, System.Random rnd, Color[] palette)
    {
        // Predios de campus + quadra/campo
        for (int q = 0; q < 2; q++)
        {
            float h = 12f + rnd.Next(0, 8);
            Vector3 bp = center + new Vector3(q == 0 ? -15f : 16f, h / 2f, 14f);
            var b = U.Box(Root, "Campus", bp, new Vector3(24f, h, 20f), Color.white);
            b.GetComponent<Renderer>().sharedMaterial =
                Visuals.FacadePbr('U', q == 0 ? Color.white : new Color(0.85f, 0.82f, 1f));
            U.Box(Root, "TelhadoCampus", bp + Vector3.up * (h / 2f + 0.35f), new Vector3(25f, 0.7f, 21f), new Color(0.42f, 0.3f, 0.36f), false);
        }
        U.TextDouble(Root, "UNIVERSIDADE", center + new Vector3(0, 6.5f, 3.6f), 0.13f, Color.white, Quaternion.identity, 0.05f);
        U.Box(Root, "Quadra", center + new Vector3(0, 0.22f, -18f), new Vector3(34, 0.12f, 18), new Color(0.3f, 0.62f, 0.35f), false);
        U.Box(Root, "LinhaQuadra", center + new Vector3(0, 0.3f, -18f), new Vector3(0.5f, 0.06f, 18), Color.white, false);
        Tree(center + new Vector3(-27, 0, -4)); Tree(center + new Vector3(27, 0, -4)); Tree(center + new Vector3(0, 0, 28));
    }

    static List<Transform> swayTrees = new List<Transform>();
    static void Tree(Vector3 p)
    {
        var treeModel = Visuals.SpawnModel("prop_tree", Root, Color.white);
        if (treeModel != null)
        {
            float scm = 0.9f + (Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f)) % 0.4f);
            treeModel.transform.position = p;
            treeModel.transform.rotation = Quaternion.Euler(0, (p.x * 37f + p.z * 17f) % 360f, 0);
            treeModel.transform.localScale = Vector3.one * scm;
            swayTrees.Add(treeModel.transform);
            return;
        }
        // Copa em 3 esferas de verdes variados + escala por posicao (Gemini/Claude)
        float sc = 0.85f + (Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f)) % 0.45f);
        U.Cyl(Root, "Tronco", p + Vector3.up * 1.1f * sc, 0.2f, 2.2f * sc, new Color(0.42f, 0.28f, 0.17f));
        Color[] greens = { new Color(0.18f,0.48f,0.22f), new Color(0.24f,0.58f,0.26f),
                           new Color(0.32f,0.66f,0.3f), new Color(0.2f,0.52f,0.34f) };
        int gi = Mathf.Abs((int)(p.x * 3f + p.z * 7f)) % greens.Length;
        var c1 = U.Sph(Root, "Copa", p + Vector3.up * 3.5f * sc, 1.75f * sc, greens[gi]);
        var c2 = U.Sph(Root, "Copa2", p + new Vector3(0.95f, 2.75f, 0.45f) * sc, 1.15f * sc, greens[(gi + 1) % greens.Length]);
        var c3 = U.Sph(Root, "Copa3", p + new Vector3(-0.85f, 2.95f, -0.4f) * sc, 1.0f * sc, greens[(gi + 2) % greens.Length]);
        c2.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        c3.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
    static void Lamp(Vector3 p)
    {
        RegisterProp("prop_lamp", p);
        var lampModel = Visuals.SpawnModel("prop_lamp", Root, Color.white);
        if (lampModel != null)
        {
            lampModel.transform.position = p;
            foreach (var r in lampModel.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return;
        }
        var post = U.Cyl(Root, "Poste", p + Vector3.up * 3f, 0.12f, 6f, new Color(0.3f, 0.32f, 0.36f), false);
        post.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var bulb = U.Sph(Root, "Luz", p + Vector3.up * 6.1f, 0.32f, new Color(1f, 0.9f, 0.6f), 0.9f);
        bulb.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
    static void StreetProp(string model, Vector3 p, float yaw)
    {
        RegisterProp(model, p);
        var m = Visuals.SpawnModel(model, Root, Color.white);
        if (m == null) return;
        // Sombra de contato (blob) sob o prop: sem ela o objeto "flutua"
        // (diagnostico Gemini V7). Quad escuro translucido rente ao chao.
        float blobR = model == "prop_busstop" ? 2.6f : 0.85f;
        var blob = GameObject.CreatePrimitive(PrimitiveType.Quad);
        blob.name = "BlobSombra"; blob.transform.SetParent(Root, false);
        blob.transform.position = new Vector3(p.x, 0.21f, p.z);
        blob.transform.rotation = Quaternion.Euler(90f, yaw, 0);
        blob.transform.localScale = new Vector3(blobR * 2f, blobR * 1.5f, 1f);
        blob.GetComponent<Renderer>().sharedMaterial = U.BlobMaterial();
        blob.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        blob.GetComponent<Renderer>().receiveShadows = false;
        Object.Destroy(blob.GetComponent<Collider>());
        m.transform.position = p;
        m.transform.rotation = Quaternion.Euler(0, yaw, 0);
        foreach (var r in m.GetComponentsInChildren<Renderer>(true))
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }
    static void SpeedSign(Vector3 p, int limit, float yaw)
    {
        RegisterProp("placa" + limit, p);
        var g = new GameObject("Placa" + limit); g.transform.SetParent(Root, false);
        g.transform.position = p; g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        U.Cyl(g.transform, "Poste", Vector3.up * 1.4f, 0.07f, 2.8f, new Color(0.5f, 0.5f, 0.52f), false);
        var ring = U.Cyl(g.transform, "Anel", new Vector3(0, 3.1f, 0.01f), 0.85f, 0.06f, new Color(0.85f, 0.15f, 0.15f), false);
        ring.transform.rotation = Quaternion.Euler(90, 0, 0);
        var disc = U.Cyl(g.transform, "Disco", new Vector3(0, 3.1f, -0.02f), 0.68f, 0.06f, Color.white, false);
        disc.transform.rotation = Quaternion.Euler(90, 0, 0);
        U.TextDouble(g.transform, limit.ToString(), new Vector3(0, 3.1f, 0f), 0.09f, Color.black, Quaternion.identity, 0.09f);
    }

    // Materiais compartilhados das luzes (on/off por cor) p/ nao explodir draw calls.
    static Material[,] lightMats; // [cor][0=apagada 1=acesa]
    static Material LightMat(int colorIdx, bool on)
    {
        if (lightMats == null)
        {
            Color[] cols = { new Color(0.2f, 0.95f, 0.3f), new Color(1f, 0.78f, 0.1f), new Color(1f, 0.16f, 0.16f) };
            lightMats = new Material[3, 2];
            for (int i = 0; i < 3; i++)
            {
                lightMats[i, 0] = U.UniqueMat(cols[i] * 0.22f);
                var m = U.UniqueMat(cols[i]);
                m.SetColor("_EmissionColor", cols[i] * 1.6f);
                lightMats[i, 1] = m;
            }
        }
        return lightMats[colorIdx, on ? 1 : 0];
    }
    // Semaforo FLUTUANTE gigante (icone de mapa): ~4 m de altura (tamanho de um
    // carro), sobre o meio da faixa de quem se aproxima, SEM colisao, com bob
    // suave e pulso de escala bem pequeno. Um por aproximacao, face p/ o motorista.
    static Renderer[] FloatLight(Vector3 basePos, float yaw, int node, int approach)
    {
        var g = new GameObject("SemaforoFlutuante");
        g.transform.SetParent(Root, false);
        g.transform.position = basePos;
        g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        var box = U.Box(g.transform, "CaixaFlutuante", Vector3.zero,
            new Vector3(1.5f, FloatLightHeight, 0.7f), new Color(0.1f, 0.1f, 0.13f), false, 0.12f);
        box.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        // Moldura clara p/ destacar de longe
        var frame = U.Box(g.transform, "Moldura", new Vector3(0, 0, 0.06f),
            new Vector3(1.72f, FloatLightHeight + 0.22f, 0.5f), new Color(0.95f, 0.95f, 0.92f), false, 0.25f);
        frame.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var r = new Renderer[3];
        for (int i = 0; i < 3; i++)
        {
            var sph = U.Sph(g.transform, "Luz" + i, new Vector3(0, 1.28f - i * 1.28f, -0.42f), 0.52f, Color.white);
            sph.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sph.GetComponent<Renderer>().sharedMaterial = LightMat(i, false);
            r[i] = sph.GetComponent<Renderer>();
        }
        // Setinha embaixo indicando a via que ele controla (aponta p/ frente da via)
        var arrow = U.Box(g.transform, "SetaVia", new Vector3(0, -FloatLightHeight / 2f - 0.55f, -0.2f),
            new Vector3(0.62f, 0.62f, 0.22f), new Color(1f, 0.85f, 0.25f), false, 0.7f);
        arrow.transform.localRotation = Quaternion.Euler(0, 0, 45f);
        arrow.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        FloatLightCount++;
        FloatLightColliders += g.GetComponentsInChildren<Collider>(true).Length;
        lightGroups[node][approach] = g.transform;
        lightBasePos[node][approach] = basePos;
        lightAppliedState[node][approach] = -1;
        lightActive[node][approach] = true;
        return r; // [verde, amarelo, vermelho], luzes na face -Z local
    }
    // 4 icones flutuantes: um por aproximacao, sobre a faixa da direita de quem
    // chega, um pouco antes da linha de parada, virados p/ o motorista.
    static void BuildTrafficLights(Vector3 n, int node)
    {
        lightR[node] = new Renderer[4][];
        lightGroups[node] = new Transform[4];
        lightBasePos[node] = new Vector3[4];
        lightAppliedState[node] = new int[4];
        lightActive[node] = new bool[4];
        float[] yaws = { 0f, 180f, 90f, 270f }; // norte, sul, leste, oeste
        for (int a = 0; a < 4; a++)
        {
            Vector3 dir = ApproachDir[a];
            Vector3 pos = n - dir * (StopLineDist + 3.5f) + RightOf(dir) * 3.1f + Vector3.up * 4.9f;
            lightR[node][a] = FloatLight(pos, yaws[a], node, a);
        }
    }
    static void SetLight(Renderer[] r, int state)
    {
        for (int i = 0; i < 3; i++) r[i].sharedMaterial = LightMat(i, i == state);
    }
    public static void SetStartSignal(int state) // 0 verde 1 amarelo 2 vermelho
    {
        int[] order = { 2, 1, 0 };
        for (int i = 0; i < 3; i++)
        {
            if (StartLightR[i] == null) continue;
            StartLightR[i].sharedMaterial = LightMat(order[i], order[i] == state);
        }
    }
    // state: 0 futuro (azul), 1 proximo (verde forte), 2 ja passou (cinza)
    public static void SetCheckpointState(int idx, int state)
    {
        if (idx < 0 || idx >= cpBeacons.Length || cpBeacons[idx] == null) return;
        Color c = state == 1 ? new Color(0.25f, 1f, 0.4f) : state == 2 ? new Color(0.45f, 0.45f, 0.48f) : new Color(0.25f, 0.55f, 1f);
        var m = cpBeacons[idx].sharedMaterial;
        m.color = c; m.SetColor("_EmissionColor", c * (state == 1 ? 1.5f : 0.55f));
    }

    static void BuildStation(Vector3 center, int idx)
    {
        var g = new GameObject("Posto"); g.transform.SetParent(Root, false); g.transform.position = center;
        var patio = U.Box(g.transform, "Patio", Vector3.up * 0.12f, new Vector3(62, 0.24f, 62), new Color(0.62f, 0.63f, 0.66f), false);
        patio.GetComponent<Renderer>().sharedMaterial = Visuals.Pbr("concrete", new Color(0.8f, 0.8f, 0.82f), new Vector2(18f, 18f));
        var loja = U.Box(g.transform, "LojaPosto", new Vector3(0, 2.6f, 20f), new Vector3(30, 5.2f, 9), Color.white);
        loja.GetComponent<Renderer>().sharedMaterial = Visuals.FacadePbr('M', new Color(1f, 0.85f, 0.7f));
        U.Box(g.transform, "Letreiro", new Vector3(0, 5.7f, 15.3f), new Vector3(22, 1.5f, 0.4f), new Color(0.9f, 0.25f, 0.15f), false, 0.4f);
        U.TextFitDouble(g.transform, "POSTO GASOLINA", new Vector3(0, 5.7f, 15.3f), 0.13f, Color.white, Quaternion.identity, 20f, 0.26f);
        U.Box(g.transform, "Cobertura", new Vector3(0, 5.6f, -6f), new Vector3(26, 0.5f, 16), new Color(0.92f, 0.92f, 0.94f), false);
        U.Box(g.transform, "FaixaCob", new Vector3(0, 5.2f, -14.1f), new Vector3(26, 0.7f, 0.3f), new Color(0.9f, 0.25f, 0.15f), false, 0.3f);
        foreach (float px in new[] { -12f, 12f }) foreach (float pz in new[] { -13f, 1f })
            U.Cyl(g.transform, "Pilar", new Vector3(px, 2.8f, pz), 0.3f, 5.6f, new Color(0.85f, 0.85f, 0.88f));
        Vector3 pumpLocal = new Vector3(3.4f, 0, -6f);
        foreach (float px in new[] { -3.4f, 3.4f })
        {
            var pump = Visuals.SpawnModel("prop_gaspump", g.transform, Color.white);
            if (pump != null)
            {
                pump.transform.localPosition = new Vector3(px, 0.24f, -6f);
                var pc = pump.AddComponent<BoxCollider>();
                pc.size = new Vector3(0.9f, 1.7f, 0.6f); pc.center = new Vector3(0, 0.85f, 0);
                pump.name = "Bomba";
            }
            else
            {
                U.Box(g.transform, "Bomba", new Vector3(px, 0.85f, -6f), new Vector3(0.9f, 1.7f, 0.6f), new Color(0.9f, 0.3f, 0.15f));
                U.Box(g.transform, "Tela", new Vector3(px, 1.25f, -6.35f), new Vector3(0.6f, 0.45f, 0.08f), new Color(0.6f, 0.9f, 1f), false, 0.8f);
            }
        }
        Vector3 parkLocal = new Vector3(0, 0, -6f);
        for (int i = 0; i < 4; i++)
        {
            bool horiz = i < 2;
            U.Box(g.transform, "VagaLinha", parkLocal + new Vector3(horiz ? 0 : (i == 2 ? -2.8f : 2.8f), 0.26f, horiz ? (i == 0 ? -3.6f : 3.6f) : 0),
                horiz ? new Vector3(5.8f, 0.04f, 0.35f) : new Vector3(0.35f, 0.04f, 7.4f), new Color(1f, 0.85f, 0.2f), false, 0.25f);
        }
        // Totem alto no canto sudoeste (visivel da rua de entrada)
        U.Cyl(g.transform, "Totem", new Vector3(-26f, 5f, -26f), 0.24f, 10f, new Color(0.4f, 0.4f, 0.44f), false);
        U.Box(g.transform, "TotemPlaca", new Vector3(-26f, 10.6f, -26f), new Vector3(7f, 3f, 0.4f), new Color(0.9f, 0.25f, 0.15f), false, 0.45f);
        U.TextDouble(g.transform, "POSTO", new Vector3(-26f, 10.6f, -26f), 0.19f, Color.white, Quaternion.identity, 0.26f);
        Stations.Add(new Station
        {
            ParkPos = center + parkLocal,
            PumpPos = center + pumpLocal,
            EntrancePos = new Vector3(center.x, 0f, center.z - Spacing / 2f),
            Name = "Posto " + (idx + 1)
        });
    }

    static void BuildHillPark(Vector3 center)
    {
        U.Box(Root, "Plato", center + new Vector3(8f, 1.5f, 0), new Vector3(42, 3f, 58), new Color(0.38f, 0.66f, 0.34f));
        var ramp = U.Box(Root, "Rampa", center + new Vector3(-21f, 1.35f, 0), new Vector3(17f, 0.5f, 11f), new Color(0.55f, 0.56f, 0.6f));
        ramp.transform.rotation = Quaternion.Euler(0, 0, -11f);
        U.TextDouble(Root, "PARQUE DA COLINA", center + new Vector3(8f, 4.4f, -29.4f), 0.12f, new Color(0.15f, 0.4f, 0.18f), Quaternion.identity, 0.05f);
        Tree(center + new Vector3(0, 3f, -18)); Tree(center + new Vector3(20, 3f, 14)); Tree(center + new Vector3(2, 3f, 20));
        U.Box(Root, "Mirante", center + new Vector3(24f, 3.6f, 0), new Vector3(5, 1.2f, 16), new Color(0.8f, 0.72f, 0.6f));
    }

    // Arco discreto e 100% atravessavel: postes finos nos cantos da calcada
    // (deslocados p/ tras do centro) e NENHUM colisor em parte alguma.
    static void Arch(Vector3 pos, float yaw, string label, Color color, bool checker, bool big = false)
    {
        var g = new GameObject("Arco_" + label); g.transform.SetParent(Root, false);
        g.transform.position = pos; g.transform.rotation = Quaternion.Euler(0, yaw, 0);
        float half = RoadW / 2f + 2.0f;          // 8,5 m: fora da pista, na calcada
        float back = big ? 0f : -8.5f;           // checkpoint: postes nos cantos do cruzamento
        float h = big ? 6.2f : 5.0f;
        var archModel = Visuals.SpawnModel("prop_checkpoint", g.transform, color);
        if (archModel != null)
        {
            archModel.transform.localPosition = new Vector3(0, 0, back);
            archModel.transform.localScale = new Vector3(half * 2f / 11f, h / 6f, 1f);
            foreach (var r in archModel.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        else foreach (float px in new[] { -half, half })
        {
            var post = U.Cyl(g.transform, "PosteArco", new Vector3(px, h / 2f, back), big ? 0.26f : 0.15f, h, color, false);
            post.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            U.Sph(g.transform, "BolaArco", new Vector3(px, h + 0.25f, back), big ? 0.34f : 0.24f, color, 0.35f);
        }
        float bw = half * 2f + 0.6f;
        U.Box(g.transform, "Banner", new Vector3(0, h - 0.45f, back),
            new Vector3(bw, big ? 1.25f : 0.85f, 0.35f), color, false, 0.2f);
        // Texto correto dos dois lados do banner (frente p/ quem chega e
        // verso p/ quem ja passou), cada um na sua face: sem espelho.
        U.TextFitDouble(g.transform, label, new Vector3(0, h - 0.45f, back), big ? 0.16f : 0.105f, Color.white, Quaternion.identity, bw - 1.5f, 0.24f);
        if (checker)
            for (int i = 0; i < 8; i++)
                U.Box(g.transform, "Quad", new Vector3(-7f + i * 2f, h - 1.35f, back), new Vector3(2f, 0.5f, 0.4f), i % 2 == 0 ? Color.white : Color.black, false);
    }
    static void BuildStartFinish()
    {
        // Largada: portal + semaforo grande virado p/ a grade (sul)
        Vector3 archPos = StartPos + new Vector3(0, 0, 6f);
        Arch(archPos, 0f, "LARGADA", new Color(0.25f, 0.5f, 0.9f), false, true);
        var g = new GameObject("SinalLargada"); g.transform.SetParent(Root, false); g.transform.position = archPos;
        U.Box(g.transform, "CaixaSinal", new Vector3(0, 5.3f, 0), new Vector3(2.8f, 1.1f, 0.5f), new Color(0.12f, 0.12f, 0.14f), false);
        for (int i = 0; i < 3; i++)
        {
            var s = U.Sph(g.transform, "Sinal" + i, new Vector3(-0.85f + i * 0.85f, 5.3f, -0.32f), 0.35f, Color.white);
            s.GetComponent<Renderer>().sharedMaterial = LightMat(2 - i, false);
            StartLightR[i] = s.GetComponent<Renderer>();
        }
        CheckerLine(archPos + Vector3.up * 0.06f, false);
        // Chegada: abordagem vindo do oeste (arco virado p/ oeste)
        Arch(FinishPos, 90f, "CHEGADA", new Color(0.15f, 0.15f, 0.17f), true, true);
        CheckerLine(FinishPos + Vector3.up * 0.06f, true);
    }
    static void CheckerLine(Vector3 pos, bool alongZ)
    {
        for (int i = 0; i < 8; i++) for (int j = 0; j < 2; j++)
        {
            Vector3 off = alongZ
                ? new Vector3(-0.8f + j * 1.6f, 0, -5.6f + i * 1.6f)
                : new Vector3(-5.6f + i * 1.6f, 0, -0.8f + j * 1.6f);
            U.Box(Root, "QuadLinha", pos + off, new Vector3(1.6f, 0.04f, 1.6f),
                (i + j) % 2 == 0 ? Color.white : Color.black, false);
        }
    }
    static void BuildCheckpointArches()
    {
        // yaw = direcao de chegada ao checkpoint (banner virado p/ quem chega)
        float[] yaws = { 0f, 90f, 90f, 180f, 270f, 0f, 0f, 270f };
        for (int i = 0; i < Checkpoints.Length; i++)
        {
            Arch(Checkpoints[i], yaws[i], "CP " + (i + 1), new Color(0.2f, 0.45f, 0.85f), false);
            // Feixe de luz fino visivel de longe (azul futuro, verde proximo, cinza passou)
            var beam = U.Cyl(Root, "FeixeCP" + (i + 1), Checkpoints[i] + Vector3.up * 13f, 0.26f, 26f, Color.white, false);
            var m = U.UniqueMat(new Color(0.25f, 0.55f, 1f));
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(0.25f, 0.55f, 1f) * 0.55f);
            beam.GetComponent<Renderer>().sharedMaterial = m;
            beam.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            cpBeacons[i] = beam.GetComponent<Renderer>();
        }
    }

    static void BuildNoParkZones()
    {
        // {centro, tamanho} faixas vermelhas ao longo das ruas
        Vector3[,] spots = {
            { new Vector3(-334.4f,0,-114f), new Vector3(2.6f,0.06f,16f) },
            { new Vector3(-30.4f,0,114f), new Vector3(2.6f,0.06f,16f) },
            { new Vector3(114f,0,-30.4f), new Vector3(16f,0.06f,2.6f) },
            { new Vector3(-190f,0,-182.4f), new Vector3(16f,0.06f,2.6f) },
            { new Vector3(197.6f,0,114f), new Vector3(2.6f,0.06f,16f) },
            { new Vector3(0f,0,-334.4f), new Vector3(16f,0.06f,2.6f) },
            { new Vector3(273.6f,0,38f), new Vector3(2.6f,0.06f,16f) },
        };
        for (int i = 0; i < spots.GetLength(0); i++)
        {
            Vector3 s = spots[i, 0]; Vector3 size = spots[i, 1];
            U.Box(Root, "Proibido", s + Vector3.up * 0.07f, size, new Color(0.85f, 0.15f, 0.15f), false, 0.2f);
            bool vertical = size.z > size.x;
            var signPos = s + (vertical ? new Vector3(2.4f, 0, 0) : new Vector3(0, 0, 2.4f));
            U.Cyl(Root, "PosteProib", signPos + Vector3.up * 1.4f, 0.07f, 2.8f, new Color(0.5f, 0.5f, 0.52f), false);
            U.Box(Root, "PlacaProib", signPos + Vector3.up * 3.1f, new Vector3(2.6f, 1.15f, 0.12f), new Color(0.9f, 0.15f, 0.15f), false, 0.3f);
            U.TextDouble(Root, "PROIBIDO\nESTACIONAR", signPos + new Vector3(0, 3.1f, 0f), 0.055f, Color.white, Quaternion.identity, 0.10f);
            NoPark.Add(new NoParkZone { Center = s, Size = size });
        }
    }

    static void Cone(Vector3 p, bool solid = false)
    {
        var coneModel = Visuals.SpawnModel("prop_cone", Root, Color.white);
        if (coneModel != null)
        {
            coneModel.transform.position = p;
            if (solid)
            {
                var cc = coneModel.AddComponent<BoxCollider>();
                cc.size = new Vector3(0.55f, 0.8f, 0.55f); cc.center = new Vector3(0, 0.4f, 0);
                coneModel.name = "ConeObra";
            }
            return;
        }
        U.Box(Root, "ConeBase", p + Vector3.up * 0.06f, new Vector3(0.55f, 0.12f, 0.55f), new Color(0.95f, 0.45f, 0.1f), false);
        U.Cyl(Root, "ConeObra", p + Vector3.up * 0.45f, 0.15f, 0.75f, new Color(0.95f, 0.45f, 0.1f), solid);
        U.Cyl(Root, "ConeFaixa", p + Vector3.up * 0.5f, 0.21f, 0.18f, Color.white, false);
    }
    static void Barrier(Vector3 mid, bool streetIsNS)
    {
        Vector3 size = streetIsNS ? new Vector3(RoadW, 1.1f, 1.2f) : new Vector3(1.2f, 1.1f, RoadW);
        U.Box(Root, "Barreira", mid + Vector3.up * 0.55f, size, new Color(0.95f, 0.55f, 0.1f), true, 0.15f);
        for (int i = -2; i <= 2; i++)
            Cone(mid + (streetIsNS ? new Vector3(i * 2.6f, 0, -2.4f) : new Vector3(-2.4f, 0, i * 2.6f)));
    }
    // Chicane de obra: cones alternando o lado bloqueado ao longo do trecho;
    // sobra sempre um vao de ~6 m p/ slalomar devagar (nao bloqueia a rua).
    static void BuildChicane(Vector3 mid, bool streetIsNS)
    {
        Vector3 dir = streetIsNS ? Vector3.forward : Vector3.right;
        Vector3 right = RightOf(dir);
        Chicanes.Add(new ChicaneZone { Center = mid, Dir = dir, Length = 44f });
        for (int row = 0; row < 5; row++)
        {
            float along = -18f + row * 9f;
            float side = row % 2 == 0 ? -1f : 1f; // lado bloqueado alterna
            for (int k = 0; k < 3; k++)
                Cone(mid + dir * along + right * side * (1.2f + k * 2.4f), true);
            // placa de obra no inicio da chicane
            if (row == 0)
            {
                Vector3 sp = mid + dir * (along - 5f) + right * (RoadW / 2f + 1.6f);
                U.Cyl(Root, "PosteObra", sp + Vector3.up * 1.4f, 0.07f, 2.8f, new Color(0.5f, 0.5f, 0.52f), false);
                U.Box(Root, "PlacaObra", sp + Vector3.up * 3.2f, new Vector3(3.4f, 1.2f, 0.12f), new Color(0.98f, 0.6f, 0.1f), false, 0.3f);
                U.TextDouble(Root, "OBRA - REDUZA", sp + new Vector3(0, 3.2f, 0f), 0.07f, Color.black, Quaternion.identity, 0.10f);
            }
        }
    }

    // Obstaculos ESTRATEGICOS: um por trecho do circuito, sobre a aresta do meio
    // da rota otima daquele trecho (com sorteio entre as arestas centrais).
    // Bloqueante forca desvio (GPS recalcula, bots tambem); chicane obriga a
    // reduzir e slalomar no meio da reta. Nunca em cima de CP/posto/largada e
    // nunca fecha o unico caminho (confere que o trecho continua alcancavel).
    static void BuildEvents(System.Random rnd)
    {
        RouteLengthNoEvents = SuggestedRouteLength();
        var legs = new List<Vector3> { StartPos };
        legs.AddRange(Checkpoints); legs.Add(FinishPos);
        string[] legNames = { "largada->CP1", "CP1->CP2", "CP2->CP3", "CP3->CP4",
                              "CP4->CP5", "CP5->CP6", "CP6->CP7", "CP7->CP8", "CP8->chegada" };
        // Tipos por trecho (embaralhados a cada corrida, chicane sempre presente 2x)
        var types = new List<string> { "interditada", "chicane", "manifestacao", "chicane",
                                       "bueiro", "acidente", "chicane", "interditada", "chicane" };
        for (int i = types.Count - 1; i > 0; i--)
        { int j = rnd.Next(i + 1); string t = types[i]; types[i] = types[j]; types[j] = t; }

        var usedEdges = new HashSet<string>(); // novidade: nao repetir ruas entre trechos
        for (int leg = 0; leg < legs.Count - 1; leg++)
        {
            Vector3 from = legs[leg], to = legs[leg + 1];
            var path = Route(from, to, 0f, null, usedEdges); // rota do circuito (novidade + bloqueios)
            AddPathEdges(path, usedEdges);
            // Arestas candidatas: miolo do trecho (fora das pontas = CP/largada/chegada)
            var cand = new List<int[]>();
            for (int k = 0; k + 1 < path.Count; k++)
            {
                int a = NearestNode(path[k]), b = NearestNode(path[k + 1]);
                if (a == b) continue;
                if (Vector3.Distance(NodePos(a), from) < 1f || Vector3.Distance(NodePos(b), to) < 1f) continue;
                if (k == 0 || k + 2 >= path.Count) continue; // nao encosta nas pontas
                if (EdgeBlocked(a, b)) continue;
                Vector3 mid = (NodePos(a) + NodePos(b)) / 2f;
                bool nearStation = false;
                foreach (var st in Stations)
                    if (Vector3.Distance(mid, st.EntrancePos) < 46f || Vector3.Distance(mid, st.ParkPos) < 52f)
                        nearStation = true;
                if (nearStation) continue;
                cand.Add(new[] { a, b });
            }
            if (cand.Count == 0) { EventSlots.Add(legNames[leg] + ": sem slot seguro"); continue; }
            // Prefere o meio da reta; sorteio entre as 3 arestas mais centrais.
            cand.Sort((x, y) =>
            {
                float mx = Vector3.Distance((NodePos(x[0]) + NodePos(x[1])) / 2f, (from + to) / 2f);
                float my = Vector3.Distance((NodePos(y[0]) + NodePos(y[1])) / 2f, (from + to) / 2f);
                return mx.CompareTo(my);
            });
            var pick = cand[rnd.Next(Mathf.Min(3, cand.Count))];
            int na = pick[0], nb = pick[1];
            string type = types[leg % types.Count];
            Vector3 midE = (NodePos(na) + NodePos(nb)) / 2f;
            bool streetIsNS = (na % N) == (nb % N);
            if (type != "chicane")
            {
                Blocked.Add(EdgeKey(na, nb));
                // Garante desvio: se o trecho ficar inalcancavel/longissimo, desfaz.
                float len = RouteLength(Route(from, to), from);
                if (len > Manhattan(from, to) + Spacing * 4f)
                {
                    Blocked.Remove(EdgeKey(na, nb));
                    type = "chicane"; // vira chicane no mesmo slot (nao bloqueia)
                }
            }
            EventCenters.Add(new EventCenter { Mid = midE, Type = type, StreetNS = streetIsNS, NodeA = na, NodeB = nb });
            EventSlots.Add(legNames[leg] + ": " + type + " na aresta " + na + "-" + nb +
                " em (" + Mathf.RoundToInt(midE.x) + "," + Mathf.RoundToInt(midE.z) + ")" +
                (type == "chicane" ? " (reduz/slalom)" : " (bloqueia, GPS desvia)"));
            if (type == "chicane")
            {
                BuildChicane(midE, streetIsNS);
                EventNames.Add("Obra com chicane de cones em " + legNames[leg]);
            }
            else if (type == "interditada")
            {
                Barrier(midE, streetIsNS);
                U.TextDouble(Root, "RUA INTERDITADA", midE + new Vector3(0, 2.6f, 0), 0.14f, new Color(0.9f, 0.2f, 0.1f), Quaternion.identity, 0.06f);
                EventNames.Add("Rua interditada em " + legNames[leg]);
            }
            else if (type == "manifestacao")
            {
                // Multidao animada (com cartazes) e criada em Peds.Build a partir
                // de EventCenters, junto com os pedestres dos demais bloqueios.
                Barrier(midE, streetIsNS);
                EventNames.Add("Manifestacao em " + legNames[leg]);
            }
            else if (type == "bueiro")
            {
                Barrier(midE, streetIsNS);
                U.Cyl(Root, "Bueiro", midE + Vector3.up * 0.15f, 0.9f, 0.3f, new Color(0.25f, 0.25f, 0.28f), false);
                var jet = U.Cyl(Root, "Jato", midE + Vector3.up * 3.5f, 0.55f, 7f, new Color(0.65f, 0.85f, 1f), false);
                jet.GetComponent<Renderer>().sharedMaterial = U.Mat(new Color(0.65f, 0.85f, 1f), 0.5f);
                jets.Add(jet.transform);
                for (int i = 0; i < 6; i++) U.Sph(Root, "Espuma", midE + new Vector3(rnd.Next(-2, 3), 0.3f, rnd.Next(-2, 3)), 0.7f, Color.white);
                EventNames.Add("Bueiro explodindo em " + legNames[leg]);
            }
            else // acidente de NPCs
            {
                Barrier(midE, streetIsNS);
                var c1 = Car.BuildCarVisual(Root, new Color(0.85f, 0.3f, 0.25f), false);
                c1.transform.position = midE + new Vector3(1.5f, 0, 1f); c1.transform.rotation = Quaternion.Euler(0, 38, 0);
                var c2 = Car.BuildCarVisual(Root, new Color(0.3f, 0.45f, 0.9f), false);
                c2.transform.position = midE + new Vector3(-1.8f, 0, -1.2f); c2.transform.rotation = Quaternion.Euler(0, -55, 0);
                EventNames.Add("Acidente entre NPCs em " + legNames[leg]);
            }
        }
    }

    // focus = posicao do jogador: semaforos flutuantes so renderizam/animam
    // perto dele (culling), com bob suave e pulso de escala de icone de mapa.
    public static void Tick(Vector3 focus)
    {
        if (lightGroups != null)
        {
            int phase = (int)(Time.time * 2f);
            bool phaseChanged = phase != lastPhase;
            if (phaseChanged) lastPhase = phase;
            for (int n = 0; n < N * N; n++)
            {
                if (lightGroups[n] == null) continue;
                Vector3 np = NodePos(n);
                bool near = Vector3.Distance(new Vector3(focus.x, 0, focus.z), np) < 195f;
                for (int a = 0; a < 4; a++)
                {
                    var grp = lightGroups[n][a];
                    if (grp == null) continue;
                    if (near != lightActive[n][a])
                    {
                        lightActive[n][a] = near;
                        grp.gameObject.SetActive(near);
                        lightAppliedState[n][a] = -1; // reaplica a cor ao reaparecer
                    }
                    if (!near) continue;
                    int state = LightStateForApproach(n, a);
                    if (phaseChanged || lightAppliedState[n][a] != state)
                    {
                        lightAppliedState[n][a] = state;
                        SetLight(lightR[n][a], state);
                    }
                    float ph = Time.time * 1.7f + (n % 7) * 0.9f + a * 1.57f;
                    grp.position = lightBasePos[n][a] + Vector3.up * (Mathf.Sin(ph) * 0.28f);
                    float pulse = 1f + Mathf.Sin(ph * 1.35f) * 0.04f;
                    grp.localScale = Vector3.one * pulse;
                }
            }
        }
        if (waterMat != null && waterMat.HasProperty("_BumpMap"))
            waterMat.SetTextureOffset("_BumpMap", new Vector2(Time.time * 0.008f, Time.time * 0.005f));
        foreach (var c in clouds) { c.position += Vector3.right * Time.deltaTime * 1.4f; if (c.position.x > 640f) c.position = new Vector3(-640f, c.position.y, c.position.z); }
        for (int i = 0; i < swayTrees.Count; i++)
        {
            var tr = swayTrees[i];
            if (tr == null) continue;
            float sway = Mathf.Sin(Time.time * 0.9f + i * 1.37f) * 0.7f;
            tr.localRotation = Quaternion.Euler(sway * 0.4f, tr.localEulerAngles.y, sway);
        }
        foreach (var j in jets)
        {
            float s = 1f + Mathf.Sin(Time.time * 9f) * 0.18f;
            j.localScale = new Vector3(1.1f * s, 3.5f * (1f + Mathf.Sin(Time.time * 7f) * 0.12f), 1.1f * s);
        }
    }
}
