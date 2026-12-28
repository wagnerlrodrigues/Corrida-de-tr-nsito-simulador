using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.IO;
using System.Reflection;

// Pipeline batchmode: screenshot em PlayMode (com HUD) e build Windows.
// Unity -batchmode -executeMethod CorridaEditor.CapturePlay -shotMode race|menu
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
            bool found = false;
            for (int i = 0; i < arr.arraySize; i++)
                if (arr.GetArrayElementAtIndex(i).objectReferenceValue == Shader.Find("Standard")) found = true;
            if (!found)
            {
                arr.InsertArrayElementAtIndex(arr.arraySize);
                arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = Shader.Find("Standard");
                so.ApplyModifiedProperties();
            }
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
        PlayerPrefs.SetInt("corrida_autostart", mode == "race" ? 1 : 0);
        PlayerPrefs.SetInt("corrida_autodrive", mode == "race" ? 1 : 0);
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
        double wait = mode == "race" ? 13.0 : 3.0;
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

    public static void CaptureEdit()
    {
        var boot = new GameObject("CorridaBootstrap");
        var comp = boot.AddComponent<CorridaBootstrap>();
        typeof(CorridaBootstrap).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(comp, null);
        var game = boot.GetComponent<Game>();
        typeof(Game).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(game, null);
        // Posiciona jogador e camera p/ conferir cidade/carro
        Game.Player.transform.position = new Vector3(-90.6f, 0.4f, -34f);
        City.Tick(); City.SetStartSignal(0);
        Camera cam = Camera.main;
        cam.transform.position = new Vector3(-90.6f, 6.5f, -47f);
        cam.transform.LookAt(new Vector3(-88f, 1.2f, -8f));
        int w = 1280, h = 800;
        var rt = new RenderTexture(w, h, 24);
        cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
        RenderTexture.active = null; cam.targetTexture = null;
        string dir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "shots");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "edit.png"), tex.EncodeToPNG());
        Debug.Log("SHOT_OK edit");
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
