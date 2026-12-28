using UnityEngine;
using System.Collections.Generic;

// Personagens simples e legiveis + pedestres (calcada e faixa com pedido de passagem).
public class PersonRig
{
    public GameObject Go; public Transform ArmL, ArmR, LegL, LegR, Body;
    public float Phase; public bool Fallen, Fleeing, Waving, Gone;
    public Vector3 FleeDir; public float FleeTimer;
}
public class CrosswalkPed
{
    public PersonRig Rig; public Vector3 From, To; public int State; // 0 esperando 1 atravessando 2 fim
    public bool Rewarded, Penalized; public float WaitTimer; public bool Prompted;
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
        Rigs.Clear(); Crosswalks.Clear(); walkers.Clear(); walkerPaths.Clear(); walkerWp.Clear();
        var rnd = new System.Random(99);
        Color[] shirts = { new Color(0.9f,0.3f,0.3f), new Color(0.25f,0.5f,0.95f), new Color(0.3f,0.8f,0.4f),
            new Color(0.95f,0.8f,0.25f), new Color(0.75f,0.4f,0.9f), new Color(0.95f,0.55f,0.2f), Color.white };
        float[] bc = { -66f, -22f, 22f, 66f };
        // Pedestres andando nas calcadas (contorno dos quarteiroes)
        for (int i = 0; i < 16; i++)
        {
            float cx = bc[rnd.Next(4)], cz = bc[rnd.Next(4)];
            float o = 16.8f;
            var path = new List<Vector3> {
                new Vector3(cx-o,0,cz-o), new Vector3(cx+o,0,cz-o), new Vector3(cx+o,0,cz+o), new Vector3(cx-o,0,cz+o) };
            int start = rnd.Next(4);
            var rig = BuildPerson(parent, path[start], shirts[rnd.Next(shirts.Length)], new Color(0.25f, 0.3f, 0.5f), 0);
            walkers.Add(rig); walkerPaths.Add(path); walkerWp.Add((start + 1) % 4);
        }
        // Pedestres na faixa pedindo passagem (acenando)
        Vector3[,] spots = {
            { new Vector3(8.5f,0,-30f), new Vector3(-8.5f,0,-30f) },
            { new Vector3(-30f,0,8.5f), new Vector3(-30f,0,-8.5f) },
            { new Vector3(52.5f,0,30f), new Vector3(35.5f,0,30f) },
            { new Vector3(30f,0,52.5f), new Vector3(30f,0,35.5f) },
            { new Vector3(-35.5f,0,10f), new Vector3(-52.5f,0,10f) },
        };
        for (int i = 0; i < spots.GetLength(0); i++)
        {
            var rig = BuildPerson(parent, spots[i, 0], shirts[i % shirts.Length], new Color(0.2f, 0.2f, 0.25f), 0);
            rig.Go.transform.LookAt(new Vector3(spots[i, 1].x, 0, spots[i, 1].z));
            // Marcador no mundo: exclamao flutuante
            U.Text(rig.Go.transform, "!", new Vector3(0, 2.7f, 0), 0.22f, new Color(1f, 0.8f, 0.1f), Quaternion.identity);
            Crosswalks.Add(new CrosswalkPed { Rig = rig, From = spots[i, 0], To = spots[i, 1] });
        }
    }

    static void Animate(PersonRig r, float speed, float dt)
    {
        if (r.Fallen) { r.Body.localRotation = Quaternion.Euler(-86f, 0, 0); r.Body.localPosition = new Vector3(0, 0.25f, 0); return; }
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

    public static bool PunchNear(Vector3 pos, Vector3 forward)
    {
        PersonRig best = null; float bd = 2.1f;
        foreach (var r in Rigs)
        {
            if (r.Gone || r.Fallen || !r.Go.activeSelf) continue;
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
        // Andarilhos da calcada
        for (int i = 0; i < walkers.Count; i++)
        {
            var r = walkers[i];
            if (r.Gone || !r.Go.activeSelf) continue;
            if (r.Fallen) { Animate(r, 0, dt); continue; }
            if (r.Fleeing)
            {
                r.FleeTimer -= dt;
                r.Go.transform.position += r.FleeDir * 4.2f * dt;
                r.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(r.FleeDir.x, r.FleeDir.z) * Mathf.Rad2Deg, 0);
                Animate(r, 1.6f, dt);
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
            Animate(r, 1f, dt);
            CheckHit(r, player);
        }
        // Faixas de pedestre
        Game.PedPrompt = false;
        foreach (var cw in Crosswalks)
        {
            var r = cw.Rig;
            if (cw.State == 2 || r.Gone) continue;
            if (r.Fallen) { Animate(r, 0, dt); continue; }
            Vector3 ppos = player.transform.position;
            float distPlayer = Vector3.Distance(ppos, r.Go.transform.position);
            if (cw.State == 0)
            {
                r.Waving = distPlayer < 30f;
                Animate(r, 0f, dt);
                if (distPlayer < 30f)
                {
                    cw.Prompted = true; cw.WaitTimer += dt;
                    if (distPlayer < 26f) Game.PedPrompt = true;
                    // Jogador parou perto: pedestre atravessa e recompensa
                    if (!Game.OnFoot && Mathf.Abs(player.Speed) < 0.6f && distPlayer < 21f && Game.RaceStarted)
                    {
                        cw.State = 1; r.Waving = false;
                        if (!cw.Rewarded) { cw.Rewarded = true; Game.AddScore(50, "Deu passagem ao pedestre"); }
                    }
                    else if (cw.WaitTimer > 16f) { cw.State = 1; r.Waving = false; }
                    // Passou sem esperar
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
                if (to.magnitude < 0.6f) { cw.State = 2; Animate(r, 0, dt); }
                else
                {
                    r.Go.transform.position += to.normalized * 1.7f * dt;
                    r.Go.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 0);
                    Animate(r, 1.1f, dt);
                }
            }
            CheckHit(r, player);
        }
    }

    static void CheckHit(PersonRig r, Car player)
    {
        if (Game.OnFoot || r.Fallen || r.Gone || !Game.RaceStarted) return;
        float d = Vector3.Distance(player.transform.position, r.Go.transform.position);
        if (d < 1.7f && Mathf.Abs(player.Speed) > 1.5f)
        {
            r.Fallen = true;
            Game.OnRunOver(r);
        }
    }
}
