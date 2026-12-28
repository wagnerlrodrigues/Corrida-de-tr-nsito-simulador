using UnityEngine;
using System.Collections.Generic;

// Personagens simples e legiveis + pedestres (calcada e faixa com pedido de passagem)
// + baloes de fala 3D (discussao de acidente).
public class PersonRig
{
    public GameObject Go; public Transform ArmL, ArmR, LegL, LegR, Body;
    public float Phase; public bool Fallen, Fleeing, Waving, Gone;
    public bool IsDriver; // motorista (jogador/bot): nao e alvo de soco/atropelamento
    public Vector3 FleeDir; public float FleeTimer;
    Transform bubbleRoot; TextMesh bubbleText; GameObject bubbleBox;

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
        float w = 2.2f;
        foreach (string ln in wrapped.Split('\n')) w = Mathf.Max(w, ln.Length * 0.235f + 0.55f);
        bubbleBox.transform.localScale = new Vector3(w, lines > 1 ? 1.25f : 0.85f, 0.1f);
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
        if (bubbleRoot != null && bubbleRoot.gameObject.activeSelf && cam != null)
            bubbleRoot.rotation = cam.transform.rotation;
    }
    public bool BubbleVisible { get { return bubbleRoot != null && bubbleRoot.gameObject.activeSelf; } }
}
public class CrosswalkPed
{
    public PersonRig Rig; public Vector3 From, To; public int State; // 0 esperando 1 atravessando 2 fim
    public bool Rewarded, Penalized; public float WaitTimer; public bool Prompted;
    public float RespawnTimer;
}

public static class Peds
{
    public static List<PersonRig> Rigs = new List<PersonRig>();
    public static List<CrosswalkPed> Crosswalks = new List<CrosswalkPed>();
    static List<PersonRig> walkers = new List<PersonRig>();
    static List<List<Vector3>> walkerPaths = new List<List<Vector3>>();
    static List<int> walkerWp = new List<int>();

    public static PersonRig BuildPerson(Transform parent, Vector3 pos, Color shirt, Color pants, double yawDeg)
    {
        var go = new GameObject("Pessoa");
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0, (float)yawDeg, 0);
        var body = new GameObject("Corpo").transform; body.SetParent(go.transform, false);
        Color skin = new Color(0.96f, 0.76f, 0.6f);
        U.Box(body, "Tronco", new Vector3(0, 1.15f, 0), new Vector3(0.52f, 0.72f, 0.3f), shirt, false);
        U.Sph(body, "Cabeca", new Vector3(0, 1.78f, 0), 0.24f, skin);
        var hair = U.Sph(body, "Cabelo", new Vector3(0, 1.9f, -0.04f), 0.25f, new Color(0.25f, 0.16f, 0.1f));
        hair.transform.localScale = new Vector3(0.52f, 0.34f, 0.52f);
        U.Sph(body, "OlhoE", new Vector3(-0.09f, 1.8f, 0.21f), 0.035f, Color.black);
        U.Sph(body, "OlhoD", new Vector3(0.09f, 1.8f, 0.21f), 0.035f, Color.black);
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
        U.Sph(pivot, "Ponta", new Vector3(0, leg ? -0.8f : -0.66f, leg ? 0.05f : 0f), leg ? 0.11f : 0.09f, end);
        return pivot;
    }

    public static void Build(Transform parent)
    {
        // Preserva pessoas ja criadas nesta cena (ex.: manifestacao da City.Build);
        // remove apenas rigs de cenas anteriores (objetos destruidos).
        Rigs.RemoveAll(r => r.Go == null);
        Crosswalks.Clear(); walkers.Clear(); walkerPaths.Clear(); walkerWp.Clear();
        var rnd = new System.Random(99);
        Color[] shirts = { new Color(0.9f,0.3f,0.3f), new Color(0.25f,0.5f,0.95f), new Color(0.3f,0.8f,0.4f),
            new Color(0.95f,0.8f,0.25f), new Color(0.75f,0.4f,0.9f), new Color(0.95f,0.55f,0.2f), Color.white };
        float[] bc = City.BlockCenters;
        // Pedestres andando nas calcadas (contorno dos quarteiroes)
        for (int i = 0; i < 30; i++)
        {
            float cx = bc[rnd.Next(bc.Length)], cz = bc[rnd.Next(bc.Length)];
            float o = 34f;
            var path = new List<Vector3> {
                new Vector3(cx-o,0,cz-o), new Vector3(cx+o,0,cz-o), new Vector3(cx+o,0,cz+o), new Vector3(cx-o,0,cz+o) };
            int start = rnd.Next(4);
            var rig = BuildPerson(parent, path[start], shirts[rnd.Next(shirts.Length)], new Color(0.25f, 0.3f, 0.5f), 0);
            walkers.Add(rig); walkerPaths.Add(path); walkerWp.Add((start + 1) % 4);
        }
        // Pedestres na faixa pedindo passagem (acenando), ao longo das ruas do circuito.
        // Cada um atravessa uma rua horizontal (avenida 60) de norte p/ sul ou vice-versa.
        Vector3[,] spots = {
            { new Vector3(-252f,0,302.5f), new Vector3(-252f,0,285.5f) },
            { new Vector3(84f,0,201.5f),   new Vector3(84f,0,218.5f) },
            { new Vector3(-84f,0,134.5f),  new Vector3(-84f,0,117.5f) },
            { new Vector3(168f,0,-50.5f),  new Vector3(168f,0,-33.5f) },
            { new Vector3(-168f,0,-33.5f), new Vector3(-168f,0,-50.5f) },
            { new Vector3(0f,0,-134.5f),   new Vector3(0f,0,-117.5f) },
            { new Vector3(-84f,0,-218.5f), new Vector3(-84f,0,-201.5f) },
            { new Vector3(168f,0,-285.5f), new Vector3(168f,0,-302.5f) },
            { new Vector3(-302.5f,0,84f),  new Vector3(-285.5f,0,84f) },
            { new Vector3(285.5f,0,-168f), new Vector3(302.5f,0,-168f) },
        };
        for (int i = 0; i < spots.GetLength(0); i++)
        {
            var rig = BuildPerson(parent, spots[i, 0], shirts[i % shirts.Length], new Color(0.2f, 0.2f, 0.25f), 0);
            rig.Go.transform.LookAt(new Vector3(spots[i, 1].x, 0, spots[i, 1].z));
            U.Text(rig.Go.transform, "!", new Vector3(0, 2.7f, 0), 0.22f, new Color(1f, 0.8f, 0.1f), Quaternion.identity);
            Crosswalks.Add(new CrosswalkPed { Rig = rig, From = spots[i, 0], To = spots[i, 1] });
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

    public static void Tick(float dt)
    {
        var player = Game.Player;
        for (int i = 0; i < walkers.Count; i++)
        {
            var r = walkers[i];
            if (r.Gone || !r.Go.activeSelf) continue;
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
                    r.Gone = false; r.Go.SetActive(true);
                    r.Go.transform.position = cw.From;
                    r.Go.transform.LookAt(new Vector3(cw.To.x, 0, cw.To.z));
                }
                continue;
            }
            if (r.Gone) continue;
            if (r.Fallen) { AnimateRig(r, 0, dt); continue; }
            Vector3 ppos = player.transform.position;
            float distPlayer = Vector3.Distance(ppos, r.Go.transform.position);
            if (cw.State == 0)
            {
                r.Waving = distPlayer < 32f;
                AnimateRig(r, 0f, dt);
                if (distPlayer < 32f)
                {
                    cw.Prompted = true; cw.WaitTimer += dt;
                    if (distPlayer < 28f) Game.PedPrompt = true;
                    if (!Game.OnFoot && Mathf.Abs(player.Speed) < 0.6f && distPlayer < 23f && Game.RaceStarted)
                    {
                        cw.State = 1; r.Waving = false;
                        if (!cw.Rewarded) { cw.Rewarded = true; Game.AddScore(50, "Deu passagem ao pedestre"); }
                    }
                    else if (cw.WaitTimer > 20f) { cw.State = 1; r.Waving = false; }
                    Vector3 mid = (cw.From + cw.To) / 2f;
                    if (!cw.Penalized && !Game.OnFoot && Mathf.Abs(player.Speed) > 3f &&
                        Vector3.Distance(ppos, mid) < 4.5f)
                    {
                        cw.Penalized = true;
                        Game.AddScore(-60, "Nao deu passagem ao pedestre");
                        cw.State = 1; r.Waving = false;
                    }
                }
            }
            else if (cw.State == 1)
            {
                Vector3 to = cw.To - r.Go.transform.position; to.y = 0;
                if (to.magnitude < 0.6f) { cw.State = 2; cw.RespawnTimer = 28f; AnimateRig(r, 0, dt); }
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
