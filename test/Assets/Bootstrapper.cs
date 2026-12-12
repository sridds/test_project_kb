using TriInspector;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Hank.Core.Systems
{
    /// <summary>
    /// Written by Seth Riddensdale
    /// A single-entry point bootstrapper solution that helps initialize the game with all relevant systems
    /// </summary>
    public class Bootstrapper : MonoBehaviour
    {
        /// <summary>
        /// SessionState key the editor play-mode hook uses to tell us which scene was open when Play was pressed
        /// </summary>
        public const string EditorStartSceneKey = "Hank.Bootstrap.EditorStartScene";

        [SerializeField]
        private GameObject[] dependencies;
        [SerializeField, Scene]
        private string firstScene;

        /// <summary>
        /// True as soon as the Bootstrap scene starts running this session (set before dependencies are created,
        /// so their Awake can already tell they were spawned by the bootstrapper)
        /// </summary>
        public static bool IsActive { get; private set; }

        /// <summary>
        /// True once every dependency has been created
        /// </summary>
        public static bool HasBooted { get; private set; }

        // Statics survive play sessions when domain reload is turned off, so reset them on every Play
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsActive = false;
            HasBooted = false;
        }

        private void Awake()
        {
            IsActive = true;

            foreach (GameObject dependency in dependencies)
            {
                if (dependency == null)
                {
                    Debug.LogWarning($"[{nameof(Bootstrapper)}] A dependency slot is empty. Skipping it.");
                    continue;
                }

                GameObject instance = Instantiate(dependency, transform);
                instance.name = dependency.name;
                instance.transform.SetParent(null);
            }

            HasBooted = true;
        }

        private async void Start()
        {
            SceneLoader loader = SceneLoader.instance;
            if (loader == null)
            {
                Debug.LogError($"[{nameof(Bootstrapper)}] No SceneLoader found in the Bootstrap scene. Nothing to load.");
                return;
            }

            string startScene = firstScene;

#if UNITY_EDITOR
            // When Play was pressed in another scene, the editor hook redirected us here first. Go back to that scene.
            string editorScene = SessionState.GetString(EditorStartSceneKey, string.Empty);
            SessionState.EraseString(EditorStartSceneKey);

            if (!string.IsNullOrEmpty(editorScene) && editorScene != gameObject.scene.path)
            {
                if (loader.FindGroupContaining(editorScene) != null)
                {
                    startScene = editorScene;
                }
                else
                {
                    Debug.LogWarning($"[{nameof(Bootstrapper)}] \"{editorScene}\" isn't in any scene group on the SceneLoader, so it can't be loaded through the bootstrapper. Loading \"{firstScene}\" instead. Turn off Tools > Hank > Always Start From Bootstrap to play that scene on its own.");
                }
            }
#endif

            // Gameplay scenes go through the GameManager so the save gets applied
            if (loader.gameplayGroup != null && loader.gameplayGroup.Contains(startScene))
            {
                if (GameManager.Instance == null)
                {
                    Debug.LogError($"[{nameof(Bootstrapper)}] No GameManager found. Add the GameManager prefab to the Bootstrapper's dependencies.");
                    return;
                }

                GameManager.Instance.StartFromEditor();
                return;
            }

            SceneGroup group = loader.FindGroupContaining(startScene);
            if (group == null)
            {
                Debug.LogWarning($"[{nameof(Bootstrapper)}] First scene \"{startScene}\" isn't in any scene group. Loading the menu group.");
                group = loader.menuGroup;
            }

            await loader.TransitionAsync(group);
        }
    }
}
