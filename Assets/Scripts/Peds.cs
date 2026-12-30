using UnityEngine;
using System.Collections.Generic;

// Personagens simples e legiveis + pedestres (calcada e faixa com pedido de passagem)
// + baloes de fala 3D (discussao de acidente).
public class PersonRig
{
    public GameObject Go; public Transform ArmL, ArmR, LegL, LegR, Body;
    public float Phase; public bool Fallen, Fleeing, Waving, Gone;
    public bool IsDriver; // motorista (jogador/bot): nao e alvo de soco/atropelamento
    public bool IsCrowd;  // multidao de bloqueio: guarda o ponto de origem
    public Vector3 HomePos; public float RespawnT; public float WanderPhase;
    public Vector3 FleeDir; public float FleeTimer;
    Transform bubbleRoot; TextMesh bubbleText; GameObject bubbleBox;
    float bubblePop = 1f;

    // Balao de fala sobre a cabeca. null/vazio esconde.
    public void SetBubble(string txt)
    {
        if (string.IsNullOrEmpty(txt))
        {
            if (bubbleRoot != null) bubbleRoot.gameObject.SetActive(false);
            return;
        }
        if (bubbleRoot == null)
        {
            bubbleRoot = new GameObject("Balao").transform;
            bubbleRoot.SetParent(Go.transform, false);
            bubbleRoot.localPosition = new Vector3(0, 2.72f, 0);
            bubbleBox = U.Box(bubbleRoot, "BalaoCaixa", Vector3.zero, new Vector3(2.4f, 0.95f, 0.1f),
                Color.white, false, 0.55f);
            var tail = U.Box(bubbleRoot, "BalaoRabicho", new Vector3(0, -0.62f, 0),
                new Vector3(0.34f, 0.34f, 0.08f), Color.white, false, 0.55f);
            tail.transform.localRotation = Quaternion.Euler(0, 0, 45f);
            var tgo = new GameObject("BalaoTexto");
            tgo.transform.SetParent(bubbleRoot, false);
            tgo.transform.localPosition = new Vector3(0, 0, -0.09f);
            tgo.transform.localRotation = Quaternion.identity;
            bubbleText = tgo.AddComponent<TextMesh>();
            bubbleText.fontSize = 72; bubbleText.characterSize = 0.075f;
            bubbleText.anchor = TextAnchor.MiddleCenter;
            bubbleText.alignment = TextAlignment.Center;
            bubbleText.color = new Color(0.08f, 0.08f, 0.12f);
            bubbleText.fontStyle = FontStyle.Bold;
        }
        bubbleRoot.gameObject.SetActive(true);
        string wrapped = Wrap(txt, 19);
        bubbleText.text = wrapped;
        int lines = wrapped.Split('\n').Length;
        // Caixa dimensionada pelo texto MEDIDO (renderer bounds), com padding.
        var rend = bubbleText.GetComponent<Renderer>();
        float tw = rend != null ? rend.bounds.size.x : 2.2f;
        float th = rend != null ? rend.bounds.size.y : 0.6f;
        float w = Mathf.Clamp(tw + 0.55f, 1.6f, 5.2f);
        float h = Mathf.Clamp(th + 0.42f, 0.8f, 2.2f);
        if (lines > 1) h = Mathf.Max(h, 1.15f);
        bubbleBox.transform.localScale = new Vector3(w, h, 0.1f);
        bubblePop = 0f; // pop-in suave no BillboardBubble
    }
    static string Wrap(string txt, int maxChars)
    {
        var words = txt.Split(' ');
        string line = "", outTxt = "";
        foreach (string wd in words)
        {
            if (line.Length > 0 && line.Length + 1 + wd.Length > maxChars)
            { outTxt += (outTxt.Length > 0 ? "\n" : "") + line; line = wd; }
            else line = line.Length > 0 ? line + " " + wd : wd;
        }
        outTxt += (outTxt.Length > 0 ? "\n" : "") + line;
        return outTxt;
    }
    // Balao sempre virado para a camera (billboard).
    public void BillboardBubble(Camera cam)
    {
        if (bubbleRoot == null || !bubbleRoot.gameObject.activeSelf || cam == null) return;
        bubbleRoot.rotation = cam.transform.rotation;
        if (bubblePop < 1f)
        {
            bubblePop = Mathf.Min(1f, bubblePop + Time.deltaTime * 6f);
            float k = 0.55f + 0.45f * (1f - Mathf.Pow(1f - bubblePop, 3f)); // ease-out
            bubbleRoot.localScale = Vector3.one * k;
        }
        else bubbleRoot.localScale = Vector3.one;
    }
    public bool BubbleVisible { get { return bubbleRoot != null && bubbleRoot.gameObject.activeSelf; } }
}
public class CrosswalkPed
{
    public PersonRig Rig; public Vector3 From, To; public int State; // 0 esperando 1 atravessando 2 fim
    public bool Rewarded, Penalized; public float WaitTimer; public bool Prompted;
    public float RespawnTimer;
    public string Bubble = ""; public float BubbleT; // balao de conversa (V5)
    public int PhraseIdx;
}

public static class Peds
{
    public static List<PersonRig> Rigs = new List<PersonRig>();
    public static List<CrosswalkPed> Crosswalks = new List<CrosswalkPed>();
    static List<PersonRig> walkers = new List<PersonRig>();
    public static List<PersonRig> Crowd = new List<PersonRig>();
    public static int CrowdCount { get { return Crowd.Count; } }
    static List<List<Vector3>> walkerPaths = new List<List<Vector3>>();
    static List<int> walkerWp = new List<int>();

    public static PersonRig BuildPerson(Transform parent, Vector3 pos, Color shirt, Color pants, double yawDeg)
    {
        var go = new GameObject("Pessoa");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0, (float)yawDeg, 0);
        var body = new GameObject("Corpo").transform; body.SetParent(go.transform, false);
        // V8 design de personagens: tons de pele/cabelo variados, proporcao
        // melhor (ombros, quadril, pescoco, nariz, sorriso), roupas com
        // detalhe (gola, faixa, bolso, cinto, tenis) — procedural leve.
        int seed = Mathf.Abs(Mathf.RoundToInt(pos.x * 7f + pos.z * 13f));
        Color[] skins = { new Color(0.98f,0.8f,0.64f), new Color(0.85f,0.62f,0.45f),
            new Color(0.62f,0.42f,0.3f), new Color(0.45f,0.3f,0.22f) };
        Color[] hairs = { new Color(0.16f,0.11f,0.08f), new Color(0.35f,0.22f,0.12f),
            new Color(0.75f,0.6f,0.35f), new Color(0.55f,0.55f,0.58f), new Color(0.75f,0.35f,0.15f) };
        Color skin = skins[seed % skins.Length];
        float hScale = 0.94f + (seed % 5) * 0.03f;
        go.transform.localScale = Vector3.one * hScale;
        U.Box(body, "Quadril", new Vector3(0, 0.86f, 0), new Vector3(0.46f, 0.24f, 0.28f), pants, false);
        U.Box(body, "Cinto", new Vector3(0, 0.99f, 0), new Vector3(0.5f, 0.09f, 0.31f),
            new Color(0.25f, 0.18f, 0.12f), false);
        var torso = U.Box(body, "Tronco", new Vector3(0, 1.22f, 0), new Vector3(0.54f, 0.62f, 0.31f), shirt, false);
        U.Box(body, "Ombros", new Vector3(0, 1.5f, 0), new Vector3(0.66f, 0.2f, 0.33f), shirt, false);
        U.Box(body, "Gola", new Vector3(0, 1.56f, 0.1f), new Vector3(0.3f, 0.12f, 0.2f),
            shirt * 0.75f, false);
        U.Box(body, "FaixaCamisa", new Vector3(0, 1.18f, 0.165f), new Vector3(0.5f, 0.14f, 0.02f),
            Color.white, false);
        U.Box(body, "Bolso", new Vector3(0.16f, 1.34f, 0.165f), new Vector3(0.14f, 0.16f, 0.02f),
            shirt * 0.8f, false);
        U.Cyl(body, "Pescoco", new Vector3(0, 1.64f, 0), 0.1f, 0.18f, skin, false);
        U.Sph(body, "Cabeca", new Vector3(0, 1.86f, 0), 0.245f, skin);
        U.Sph(body, "Nariz", new Vector3(0, 1.83f, 0.24f), 0.045f, skin * 0.92f);
        U.Box(body, "Sorriso", new Vector3(0, 1.74f, 0.22f), new Vector3(0.14f, 0.03f, 0.03f),
            new Color(0.55f, 0.3f, 0.28f), false);
        var hair = U.Sph(body, "Cabelo", new Vector3(0, 1.99f, -0.05f), 0.255f, hairs[seed % hairs.Length]);
        hair.transform.localScale = new Vector3(0.53f, seed % 3 == 0 ? 0.5f : 0.34f, 0.53f);
        if (seed % 4 == 1) // bone p/ alguns
        {
            U.Cyl(body, "Bone", new Vector3(0, 2.08f, 0), 0.26f, 0.13f, shirt * 0.85f, false);
            U.Box(body, "AbaBone", new Vector3(0, 2.03f, 0.3f), new Vector3(0.38f, 0.04f, 0.22f),
                shirt * 0.85f, false);
        }
        U.Sph(body, "OlhoE", new Vector3(-0.09f, 1.89f, 0.215f), 0.036f, Color.black);
        U.Sph(body, "OlhoD", new Vector3(0.09f, 1.89f, 0.215f), 0.036f, Color.black);
        PersonRig rig = new PersonRig { Go = go, Body = body };
        rig.ArmL = Limb(body, new Vector3(-0.34f, 1.45f, 0), shirt, skin);
        rig.ArmR = Limb(body, new Vector3(0.34f, 1.45f, 0), shirt, skin);
        rig.LegL = Limb(body, new Vector3(-0.15f, 0.82f, 0), pants, new Color(0.15f, 0.15f, 0.18f));
        rig.LegR = Limb(body, new Vector3(0.15f, 0.82f, 0), pants, new Color(0.15f, 0.15f, 0.18f));
        Rigs.Add(rig);
        return rig;
    }
    static Transform Limb(Transform parent, Vector3 pivotPos, Color c, Color end)
    {
        var pivot = new GameObject("Membro").transform;
        pivot.SetParent(parent, false); pivot.localPosition = pivotPos;
        bool leg = pivotPos.y < 1f;
        U.Box(pivot, "Parte", new Vector3(0, leg ? -0.4f : -0.32f, 0), new Vector3(0.17f, leg ? 0.8f : 0.64f, 0.19f), c, false);
        if (leg) U.Box(pivot, "Tenis", new Vector3(0, -0.82f, 0.07f), new Vector3(0.19f, 0.11f, 0.34f),
                new Color(0.92f, 0.92f, 0.95f), false);
        else U.Sph(pivot, "Ponta", new Vector3(0, -0.66f, 0f), 0.09f, end);
        return pivot;
    }

    public static void Build(Transform parent)
    {
        // Preserva pessoas ja criadas nesta cena (ex.: manifestacao da City.Build);
        // remove apenas rigs de cenas anteriores (objetos destruidos).
        Rigs.RemoveAll(r => r.Go == null);
        Crosswalks.Clear(); walkers.Clear(); walkerPaths.Clear(); walkerWp.Clear(); Crowd.Clear();
        var rnd = new System.Random(99);
        Color[] shirts = { new Color(0.9f,0.3f,0.3f), new Color(0.25f,0.5f,0.95f), new Color(0.3f,0.8f,0.4f),
            new Color(0.95f,0.8f,0.25f), new Color(0.75f,0.4f,0.9f), new Color(0.95f,0.55f,0.2f), Color.white };
        float[] bc = City.BlockCenters;
        // Pedestres nas calcadas: mais gente no Centro/Comercial (areas movimentadas)
        var busyBlocks = new List<int[]>();
        for (int bx = 0; bx < 9; bx++) for (int bz = 0; bz < 9; bz++)
        {
            char d = City.DistrictCharAtBlock(bx, bz);
            if (d == 'C' || d == 'M') busyBlocks.Add(new[] { bx, bz });
        }
        for (int i = 0; i < 48; i++)
        {
            int bx, bz;
            if (i < 30 && busyBlocks.Count > 0) { var b = busyBlocks[rnd.Next(busyBlocks.Count)]; bx = b[0]; bz = b[1]; }
            else { bx = rnd.Next(9); bz = rnd.Next(9); }
            float cx = bc[bx], cz = bc[bz];
            float o = 33f;
            var path = new List<Vector3> {
                new Vector3(cx-o,0,cz-o), new Vector3(cx+o,0,cz-o), new Vector3(cx+o,0,cz+o), new Vector3(cx-o,0,cz+o) };
            int start = rnd.Next(4);
            var rig = BuildPerson(parent, path[start], shirts[rnd.Next(shirts.Length)], new Color(0.25f, 0.3f, 0.5f), 0);
            walkers.Add(rig); walkerPaths.Add(path); walkerWp.Add((start + 1) % 4);
        }
        // MULTIDAO NOS BLOQUEIOS: 11 pedestres por evento nas calcadas ao redor e
        // nas esquinas do desvio - cortar pela calcada fica arriscado (atropelar
        // chama a ambulancia) e lento. Manifestacao ganha cartazes.
        foreach (var ev in City.EventCenters)
        {
            Vector3 dir = ev.StreetNS ? Vector3.forward : Vector3.right;
            Vector3 right = City.RightOf(dir);
            float lat = City.RoadW / 2f + 2.3f; // sobre a calcada, colado na pista
            var spots = new List<Vector3>();
            float[] alongs = { -20f, -14f, -8f, -3f, 3f, 8f, 14f, 20f };
            for (int i = 0; i < alongs.Length; i++)
                spots.Add(ev.Mid + dir * alongs[i] + right * (i % 2 == 0 ? lat : -lat));
            // esquinas dos cruzamentos do desvio (pontas da aresta bloqueada)
            Vector3 a = City.NodePos(ev.NodeA), b = City.NodePos(ev.NodeB);
            spots.Add(a + right * lat - dir * 9f);
            spots.Add(a - right * lat - dir * 9f);
            spots.Add(b + right * lat + dir * 9f);
            foreach (var pos in spots)
            {
                var rig = BuildPerson(parent, new Vector3(pos.x, 0, pos.z),
                    shirts[rnd.Next(shirts.Length)], new Color(0.22f, 0.22f, 0.32f), rnd.Next(0, 360));
                rig.IsCrowd = true;
                rig.HomePos = rig.Go.transform.position;
                rig.WanderPhase = (float)rnd.NextDouble() * 6.28f;
                if (ev.Type == "manifestacao" && Crowd.Count % 3 == 0)
                    U.Box(rig.Go.transform, "Cartaz", new Vector3(0, 2.55f, 0.15f),
                        new Vector3(1.15f, 0.8f, 0.06f), Color.white, false);
                Crowd.Add(rig);
            }
        }
        // Pedestres na faixa pedindo passagem (acenando), espalhados pelos distritos.
        Vector3[,] spots2 = {
            { new Vector3(-304f,0,350.5f), new Vector3(-304f,0,333.5f) },
            { new Vector3(76f,0,265.5f),   new Vector3(76f,0,282.5f) },
            { new Vector3(228f,0,122.5f),  new Vector3(228f,0,105.5f) },
            { new Vector3(350.5f,0,76f),   new Vector3(333.5f,0,76f) },
            { new Vector3(152f,0,-29.5f),  new Vector3(152f,0,-46.5f) },
            { new Vector3(-76f,0,-46.5f),  new Vector3(-76f,0,-29.5f) },
            { new Vector3(-228f,0,46.5f),  new Vector3(-228f,0,29.5f) },
            { new Vector3(76f,0,-181.5f),  new Vector3(76f,0,-198.5f) },
            { new Vector3(-350.5f,0,-152f),new Vector3(-333.5f,0,-152f) },
            { new Vector3(304f,0,-265.5f), new Vector3(304f,0,-282.5f) },
            { new Vector3(-152f,0,198.5f), new Vector3(-152f,0,181.5f) },
            { new Vector3(0f,0,105.5f),    new Vector3(0f,0,122.5f) },
        };
        for (int i = 0; i < spots2.GetLength(0); i++)
        {
            var rig = BuildPerson(parent, spots2[i, 0], shirts[i % shirts.Length], new Color(0.2f, 0.2f, 0.25f), 0);
            rig.Go.transform.LookAt(new Vector3(spots2[i, 1].x, 0, spots2[i, 1].z));
            Crosswalks.Add(new CrosswalkPed { Rig = rig, From = spots2[i, 0], To = spots2[i, 1] });
        }
    }

    public static void AnimateRig(PersonRig r, float speed, float dt)
    {
        if (r.Fallen) { r.Body.localRotation = Quaternion.Euler(-86f, 0, 0); r.Body.localPosition = new Vector3(0, 0.25f, 0); return; }
        r.Body.localRotation = Quaternion.identity;
        r.Phase += dt * (2f + speed * 3.2f);
        float sw = Mathf.Sin(r.Phase) * Mathf.Clamp(speed, 0f, 1.6f) * 32f;
        r.LegL.localRotation = Quaternion.Euler(sw, 0, 0);
        r.LegR.localRotation = Quaternion.Euler(-sw, 0, 0);
        r.ArmL.localRotation = Quaternion.Euler(-sw * 0.8f, 0, 6f);
        if (r.Waving)
            r.ArmR.localRotation = Quaternion.Euler(0, 0, -155f + Mathf.Sin(Time.time * 9f) * 28f);
        else
            r.ArmR.localRotation = Quaternion.Euler(sw * 0.8f, 0, -6f);
        r.Body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(r.Phase)) * 0.05f * Mathf.Clamp(speed, 0, 1.5f), 0);
    }

    // Gesticulando na discussao: bracos sobem/descem alternados, corpo balanca.
    public static void AnimateArguing(PersonRig r, bool speaking, float dt)
    {
        if (r.Fallen) return;
        r.Body.localRotation = Quaternion.Euler(0, Mathf.Sin(Time.time * 3.1f) * (speaking ? 9f : 3f), 0);
        float t = Time.time * 7f;
        if (speaking)
        {
            r.ArmR.localRotation = Quaternion.Euler(-125f + Mathf.Sin(t) * 38f, 0, -18f);
            r.ArmL.localRotation = Quaternion.Euler(-60f + Mathf.Cos(t * 1.3f) * 34f, 0, 22f);
            r.Body.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(Time.time * 5f)) * 0.06f, 0);
        }
        else
        {
            // bracos cruzados, impaciente
            r.ArmR.localRotation = Quaternion.Euler(-38f, 0, 52f);
            r.ArmL.localRotation = Quaternion.Euler(-38f, 0, -52f);
            r.Body.localPosition = Vector3.zero;
        }
        r.LegL.localRotation = Quaternion.Euler(6f, 0, 0);
        r.LegR.localRotation = Quaternion.Euler(-6f, 0, 0);
    }

    public static bool PunchNear(Vector3 pos, Vector3 forward)
    {
        PersonRig best = null; float bd = 2.1f;
        foreach (var r in Rigs)
        {
            if (r.Gone || r.Fallen || r.IsDriver || !r.Go.activeSelf) continue;
            Vector3 d = r.Go.transform.position - pos; d.y = 0;
            if (d.magnitude < bd && Vector3.Dot(forward, d.normalized) > 0.35f) { bd = d.magnitude; best = r; }
        }
        if (best == null) return false;
        if (UnityEngine.Random.value < 0.5f) best.Fallen = true;
        else { best.Fleeing = true; best.FleeTimer = 3f; best.FleeDir = (best.Go.transform.position - pos).normalized; }
        return true;
    }

    static readonly string[] AskPhrases = { "Posso atravessar?", "Com licença!", "Oi! Posso passar?", "Licença, por favor!" };
    // Balao do pedestre da faixa: pede / agradece / reclama. So perto (culling).
    static void SetCrossBubble(CrosswalkPed cw, string txt, float seconds)
    {
        cw.Bubble = txt; cw.BubbleT = seconds;
        cw.Rig.SetBubble(string.IsNullOrEmpty(txt) ? null : txt);
    }
    public static void Tick(float dt)
    {
        var player = Game.Player;
        // Multidao dos bloqueios: vagueia perto do ponto, foge de carro rapido,
        // gesticula/reclama se o carro passar devagar colado na calcada.
        foreach (var r in Crowd)
        {
            if (r.Go == null) continue;
            float distP = Vector3.Distance(player.transform.position, r.Go.transform.position);
            if (distP > 230f) { if (r.Go.activeSelf) r.Go.SetActive(false); continue; }
            if (!r.Go.activeSelf && !r.Gone) r.Go.SetActive(true);
            if (r.Fallen)
            {
                AnimateRig(r, 0, dt);
                if (!Game.AmbulanceOnScene)
                {
                    r.RespawnT -= dt;
                    if (r.RespawnT <= 0f)
                    {
                        r.Fallen = false; r.Gone = false;
                        r.Go.SetActive(true);
                        r.Go.transform.position = r.HomePos;
                        r.Body.localRotation = Quaternion.identity;
                        r.Body.localPosition = Vector3.zero;
                    }
                }
                continue;
            }
            if (r.Gone) { r.RespawnT = 22f; r.Fallen = true; continue; }
            if (r.Fleeing)
            {
                r.FleeTimer -= dt;
                r.Go.transform.position += r.FleeDir * 4.4f * dt;
                r.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(r.FleeDir.x, r.FleeDir.z) * Mathf.Rad2Deg, 0);
                AnimateRig(r, 1.7f, dt);
                if (r.FleeTimer <= 0)
                {
                    r.Fleeing = false;
                    // volta p/ perto do ponto do bloqueio
                    r.Go.transform.position = Vector3.Lerp(r.Go.transform.position, r.HomePos, 0.6f);
                }
                CheckHit(r, player);
                continue;
            }
            if (!Game.OnFoot && distP < 11f && Mathf.Abs(player.Speed) > 4.5f)
            {
                r.Fleeing = true; r.FleeTimer = 1.6f;
                Vector3 away = r.Go.transform.position - player.transform.position; away.y = 0;
                r.FleeDir = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
                continue;
            }
            if (!Game.OnFoot && distP < 8f && Mathf.Abs(player.Speed) > 1.2f)
            {
                // reclamando com o carro na calcada
                Vector3 toCar = player.transform.position - r.Go.transform.position;
                r.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(toCar.x, toCar.z) * Mathf.Rad2Deg, 0);
                AnimateArguing(r, true, dt);
                CheckHit(r, player);
                continue;
            }
            r.WanderPhase += dt * 0.55f;
            Vector3 wander = r.HomePos + new Vector3(Mathf.Sin(r.WanderPhase) * 1.6f, 0, Mathf.Cos(r.WanderPhase * 0.8f) * 1.6f);
            Vector3 toW = wander - r.Go.transform.position; toW.y = 0;
            if (toW.magnitude > 0.25f)
            {
                r.Go.transform.position += toW.normalized * 0.85f * dt;
                r.Go.transform.rotation = Quaternion.Slerp(r.Go.transform.rotation,
                    Quaternion.Euler(0, Mathf.Atan2(toW.x, toW.z) * Mathf.Rad2Deg, 0), dt * 5f);
                AnimateRig(r, 0.55f, dt);
            }
            else AnimateRig(r, 0f, dt);
            CheckHit(r, player);
        }
        for (int i = 0; i < walkers.Count; i++)
        {
            var r = walkers[i];
            if (r.Gone) continue;
            if (Vector3.Distance(player.transform.position, r.Go.transform.position) > 240f)
            { if (r.Go.activeSelf) r.Go.SetActive(false); continue; }
            if (!r.Go.activeSelf) r.Go.SetActive(true);
            if (r.Fallen) { AnimateRig(r, 0, dt); continue; }
            if (r.Fleeing)
            {
                r.FleeTimer -= dt;
                r.Go.transform.position += r.FleeDir * 4.2f * dt;
                r.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(r.FleeDir.x, r.FleeDir.z) * Mathf.Rad2Deg, 0);
                AnimateRig(r, 1.6f, dt);
                if (r.FleeTimer <= 0) r.Fleeing = false;
                continue;
            }
            Vector3 wp = walkerPaths[i][walkerWp[i]];
            Vector3 to = wp - r.Go.transform.position; to.y = 0;
            if (to.magnitude < 1f) walkerWp[i] = (walkerWp[i] + 1) % 4;
            else
            {
                r.Go.transform.position += to.normalized * 1.45f * dt;
                r.Go.transform.rotation = Quaternion.Slerp(r.Go.transform.rotation,
                    Quaternion.Euler(0, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0), dt * 6f);
            }
            AnimateRig(r, 1f, dt);
            CheckHit(r, player);
        }
        Game.PedPrompt = false;
        foreach (var cw in Crosswalks)
        {
            var r = cw.Rig;
            if (cw.State == 2)
            {
                // Volta a pedir passagem depois de um tempo (corrida longa: sempre ha pedestre)
                cw.RespawnTimer -= dt;
                if (cw.RespawnTimer <= 0f && !r.Fallen)
                {
                    cw.State = 0; cw.Rewarded = false; cw.Penalized = false; cw.WaitTimer = 0f;
                    SetCrossBubble(cw, "", 0f);
                    r.Gone = false; r.Go.SetActive(true);
                    r.Go.transform.position = cw.From;
                    r.Go.transform.LookAt(new Vector3(cw.To.x, 0, cw.To.z));
                }
                continue;
            }
            if (r.Gone) continue;
            if (r.Fallen) { AnimateRig(r, 0, dt); continue; }
            Vector3 ppos = player.transform.position;
            if (cw.State == 0 && Vector3.Distance(ppos, r.Go.transform.position) > 240f)
            { if (r.Go.activeSelf) r.Go.SetActive(false); continue; }
            if (!r.Go.activeSelf) r.Go.SetActive(true);
            float distPlayer = Vector3.Distance(ppos, r.Go.transform.position);
            if (cw.State == 0)
            {
                r.Waving = distPlayer < 32f;
                AnimateRig(r, 0f, dt);
                // Balao pedindo passagem (so a ate 34 m; some longe p/ nao poluir)
                cw.BubbleT -= dt;
                if (distPlayer < 34f && !Game.Player.Finished)
                {
                    if (cw.BubbleT <= 0f)
                    {
                        cw.PhraseIdx++;
                        SetCrossBubble(cw, AskPhrases[cw.PhraseIdx % AskPhrases.Length], 3.2f);
                    }
                }
                else if (cw.Bubble != "") SetCrossBubble(cw, "", 0f);
                if (cw.Bubble != "" && Game.CameraForBubbles != null)
                    r.BillboardBubble(Game.CameraForBubbles);
                if (distPlayer < 32f)
                {
                    cw.Prompted = true; cw.WaitTimer += dt;
                    if (distPlayer < 28f) Game.PedPrompt = true;
                    if (!Game.OnFoot && Mathf.Abs(player.Speed) < 0.6f && distPlayer < 23f && Game.RaceStarted)
                    {
                        cw.State = 1; r.Waving = false;
                        SetCrossBubble(cw, "Obrigado!", 3.5f);
                        if (!cw.Rewarded) { cw.Rewarded = true; Game.AddScore(Game.ScoreYield, "Deu passagem ao pedestre"); }
                    }
                    else if (cw.WaitTimer > 20f) { cw.State = 1; r.Waving = false; }
                    Vector3 mid = (cw.From + cw.To) / 2f;
                    if (!cw.Penalized && !Game.OnFoot && Mathf.Abs(player.Speed) > 3f &&
                        Vector3.Distance(ppos, mid) < 4.5f)
                    {
                        cw.Penalized = true;
                        Game.AddScore(-40, "Nao deu passagem ao pedestre");
                        SetCrossBubble(cw, "Ei! Quase me atropelou!", 4f);
                        cw.State = 1; r.Waving = false;
                    }
                }
            }
            else if (cw.State == 1)
            {
                cw.BubbleT -= dt;
                if (cw.Bubble != "" && cw.BubbleT <= 0f) SetCrossBubble(cw, "", 0f);
                if (cw.Bubble != "" && Game.CameraForBubbles != null)
                    r.BillboardBubble(Game.CameraForBubbles);
                Vector3 to = cw.To - r.Go.transform.position; to.y = 0;
                if (to.magnitude < 0.6f)
                {
                    cw.State = 2; cw.RespawnTimer = 28f; AnimateRig(r, 0, dt);
                    SetCrossBubble(cw, "", 0f);
                }
                else
                {
                    r.Go.transform.position += to.normalized * 1.7f * dt;
                    r.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0);
                    AnimateRig(r, 1.1f, dt);
                }
            }
            CheckHit(r, player);
        }
    }

    static void CheckHit(PersonRig r, Car player)
    {
        if (Game.OnFoot || r.Fallen || r.Gone || r.IsDriver || !Game.RaceStarted) return;
        float d = Vector3.Distance(player.transform.position, r.Go.transform.position);
        if (d < 1.7f && Mathf.Abs(player.Speed) > 1.5f)
        {
            r.Fallen = true;
            Game.OnRunOver(r);
        }
    }
}
