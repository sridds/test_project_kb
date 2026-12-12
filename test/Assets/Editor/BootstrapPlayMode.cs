using Hank.Core.Systems;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Makes Play always start from the Bootstrap scene, then hands the scene you were editing to the Bootstrapper
/// so it can load that scene's group once all systems exist. Toggle with Tools > Hank > Always Start From Bootstrap.
/// </summary>
[InitializeOnLoad]
public static class BootstrapPlayMode
{
    private const string BootstrapScenePath = "Assets/Scenes/Bootstrap.unity";
    private const string ToggleMenuPath = "Tools/Hank/Always Start From Bootstrap";
    private const string EnabledPrefKey = "Hank.AlwaysStartFromBootstrap";

    static BootstrapPlayMode()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.delayCall += ApplyStartScene;
    }

    private static bool Enabled
    {
        get => EditorPrefs.GetBool(EnabledPrefKey, true);
        set => EditorPrefs.SetBool(EnabledPrefKey, value);
    }

    [UnityEditor.MenuItem(ToggleMenuPath)]
    private static void Toggle()
    {
        Enabled = !Enabled;
        ApplyStartScene();
    }

    [UnityEditor.MenuItem(ToggleMenuPath, true)]
    private static bool ToggleValidate()
    {
        // Fully qualified: the project has its own global Menu class
        UnityEditor.Menu.SetChecked(ToggleMenuPath, Enabled);
        return true;
    }

    private static void ApplyStartScene()
    {
        if (!Enabled)
        {
            EditorSceneManager.playModeStartScene = null;
            return;
        }

        SceneAsset bootstrapScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(BootstrapScenePath);
        if (bootstrapScene == null)
        {
            Debug.LogWarning($"[{nameof(BootstrapPlayMode)}] Couldn't find {BootstrapScenePath}. Play will start from the open scene.");
        }

        EditorSceneManager.playModeStartScene = bootstrapScene;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.ExitingEditMode) return;

        ApplyStartScene();

        if (Enabled)
        {
            SessionState.SetString(Bootstrapper.EditorStartSceneKey, SceneManager.GetActiveScene().path);
        }
        else
        {
            SessionState.EraseString(Bootstrapper.EditorStartSceneKey);
        }
    }
}
