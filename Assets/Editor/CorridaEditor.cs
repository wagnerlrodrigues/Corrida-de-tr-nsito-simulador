using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.IO;
using System.Reflection;

// Pipeline batchmode: screenshots em edit-mode, screenshot em PlayMode e build Windows.
// Unity -batchmode -quit -executeMethod CorridaEditor.CaptureEdit -shotMode city|accident|light|checkpoint|ambulance|centro|parque|comercial|onfoot
// Unity -batchmode -quit -executeMethod CorridaEditor.BuildWindows
public static class CorridaEditor
{
    static double startTime; static int frames; static string mode = "race"; static bool captured;

    public static void SetupAssets()
    {
        System.IO.Directory.CreateDirectory("Assets/Resources");
        if (AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/StandardMat.mat") == null)
            AssetDatabase.CreateAsset(new Material(Shader.Find("Standard")), "Assets/Resources/StandardMat.mat");
        var gs = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
        if (gs != null)
        {
            var so = new SerializedObject(gs);
            var arr = so.FindProperty("m_AlwaysIncludedShaders");
            // Standard (materiais por codigo) + Skybox/Panoramic (ceu HDRI V7):
            // sem isto o shader stripping remove o Panoramic do build e o ceu
            // some no player (achado no teste headless da V7).
            foreach (string shName in new[] { "Standard", "Skybox/Panoramic" })
            {
                var sh = Shader.Find(shName);
                if (sh == null) continue;
                bool found = false;
                for (int i = 0; i < arr.arraySize; i++)
                    if (arr.GetArrayElementAtIndex(i).objectReferenceValue == sh) found = true;
                if (!found)
                {
                    arr.InsertArrayElementAtIndex(arr.arraySize);
                    arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = sh;
                }
            }
            so.ApplyModifiedProperties();
        }
        // V6: import settings das texturas PBR e modelos Blender
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/Textures" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) continue;
            bool isNormal = path.Contains("_normal");
            bool isMs = path.Contains("_ms");
            imp.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !isNormal && !isMs;
            imp.wrapMode = path.Contains("sky_hdri") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Trilinear;
            imp.anisoLevel = 8;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
        }
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Resources/Models" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) continue;
            imp.globalScale = 1f;
            imp.useFileScale = true;
            imp.importNormals = ModelImporterNormals.Import;
            imp.importTangents = ModelImporterTangents.CalculateMikk;
            imp.importAnimation = false;
            imp.materialImportMode = ModelImporterMaterialImportMode.None;
            imp.SaveAndReimport();
        }
        PlayerSettings.productName = "Corrida de Transito Simulador";
        PlayerSettings.companyName = "Wagner";
        AssetDatabase.SaveAssets();
        Debug.Log("SETUP_OK");
    }

    public static void CapturePlay()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "-shotMode") mode = args[i + 1];
        bool playRace = mode == "race" || mode == "hud";
        PlayerPrefs.SetInt("corrida_autostart", playRace ? 1 : 0);
        PlayerPrefs.SetInt("corrida_autodrive", playRace ? 1 : 0);
        PlayerPrefs.Save();
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        captured = false; frames = 0; startTime = EditorApplication.timeSinceStartup;
        EditorApplication.update += PlayTick;
        EditorApplication.EnterPlaymode();
    }

    static void PlayTick()
    {
        if (!EditorApplication.isPlaying) return;
        frames++;
        double elapsed = EditorApplication.timeSinceStartup - startTime;
        double wait = mode == "race" ? 16.0 : mode == "hud" ? 9.0 : 3.0;
        if (!captured && (elapsed > wait || frames > 2500))
        {
            captured = true;
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "shots");
            Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, mode + ".png"));
            Debug.Log("SHOT_OK " + mode);
        }
        if (elapsed > wait + 2.5 || frames > 3200)
        {
            EditorApplication.update -= PlayTick;
            PlayerPrefs.SetInt("corrida_autodrive", 0);
            PlayerPrefs.SetInt("corrida_autostart", 0);
            PlayerPrefs.Save();
            EditorApplication.ExitPlaymode();
            EditorApplication.Exit(0);
        }
    }

    static Game BootEditScene()
    {
        var boot = new GameObject("CorridaBootstrap");
        var comp = boot.AddComponent<CorridaBootstrap>();
        typeof(CorridaBootstrap).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(comp, null);
        var game = boot.GetComponent<Game>();
        typeof(Game).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(game, null);
        return game;
    }
    static void RenderShot(Camera cam, string name)
    {
        int w = 1280, h = 800;
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = null;
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "shots");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        Debug.Log("SHOT_OK " + name);
    }

    public static void CaptureEdit()
    {
        string shotMode = "city";
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "-shotMode") shotMode = args[i + 1];
        var game = BootEditScene();
        Camera cam = Camera.main;
        City.Tick(Game.Player.transform.position); City.SetStartSignal(0);
        if (shotMode == "grid")
        {
            City.Tick(Game.Player.transform.position);
            cam.transform.position = new Vector3(-342f, 7f, -326f);
            cam.transform.LookAt(new Vector3(-342f, 1f, -298f));
        }
        else if (shotMode == "accident")
        {
            game.SetupAccidentShot();
        }
        else if (shotMode == "ambulance")
        {
            game.SetupAmbulanceShot();
        }
        else if (shotMode == "onfoot")
        {
            game.SetupOnFootShot();
        }
        else if (shotMode == "ped")
        {
            game.SetupPedShot();
        }
        else if (shotMode == "checkpoint")
        {
            game.SetupCheckpointShot();
        }
        else if (shotMode == "light")
        {
            // Aproximacao norte do cruzamento (-38,-38): semaforo FLUTUANTE gigante
            // sobre a faixa do jogador, verde virado p/ ele; transversal vermelha.
            Game.Player.transform.position = new Vector3(-34.9f, 0.4f, -72f);
            Game.Player.transform.rotation = Quaternion.identity;
            City.Tick(Game.Player.transform.position);
            cam.transform.position = new Vector3(-34.9f, 5.6f, -88f);
            cam.transform.LookAt(new Vector3(-36f, 3.2f, -40f));
        }
        else if (shotMode == "centro" || shotMode == "parque" || shotMode == "comercial")
        {
            game.SetupDistrictShot(shotMode);
        }
        else if (shotMode == "traffic" || shotMode == "carclose" || shotMode == "station")
        {
            game.SetupV6Shot(shotMode);
        }
        else if (shotMode == "busstop" || shotMode == "orbit")
        {
            game.SetupV7Shot(shotMode);
        }
        else if (shotMode == "dyn" || shotMode == "train")
        {
            // V8/V9: camelo/guarda/outdoor/painel 3D (dyn) ou trem+aviao (train)
            Dyn.ForceShotScene();
            if (shotMode == "dyn")
            {
                Game.Player.transform.position = new Vector3(41.1f, 0.4f, 196f);
                Game.Player.transform.rotation = Quaternion.identity;
                City.Tick(Game.Player.transform.position);
                cam.transform.position = new Vector3(33f, 4.2f, 206f);
                cam.transform.LookAt(new Vector3(47.7f, 2.2f, 226f));
            }
            else
            {
                Game.Player.transform.position = new Vector3(41.1f, 0.4f, -118f);
                Game.Player.transform.rotation = Quaternion.identity;
                City.Tick(Game.Player.transform.position);
                cam.transform.position = new Vector3(-60f, 15f, -132f);
                cam.transform.LookAt(new Vector3(50f, 2f, Dyn.TrainZ)); // V10: corredor do trem
            }
        }
        else if (shotMode.StartsWith("sign") || shotMode.StartsWith("shop") || shotMode.StartsWith("cp"))
        {
            game.SetupSignShot(shotMode);
        }
        else // city: vista da cidade maior a partir da avenida do Centro
        {
            Game.Player.transform.position = new Vector3(41.1f, 0.4f, -120f);
            Game.Player.transform.rotation = Quaternion.identity;
            Game.Bots[0].transform.position = new Vector3(34.9f, 0.4f, -60f);
            Game.Bots[0].transform.rotation = Quaternion.Euler(0, 180f, 0);
            City.Tick(Game.Player.transform.position);
            cam.transform.position = new Vector3(38f, 24f, -190f);
            cam.transform.LookAt(new Vector3(42f, 4f, -10f));
        }
        RenderShot(cam, shotMode);
    }

    public static void BuildWindows()
    {
        PlayerPrefs.SetInt("corrida_autodrive", 0);
        PlayerPrefs.SetInt("corrida_autostart", 0);
        PlayerPrefs.Save();
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "Windows");
        Directory.CreateDirectory(dir);
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/Main.unity" },
            locationPathName = Path.Combine(dir, "CorridaTransito.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log("BUILD_RESULT " + report.summary.result + " size=" + report.summary.totalSize);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            EditorApplication.Exit(1);
    }
}
