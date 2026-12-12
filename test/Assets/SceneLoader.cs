using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TriInspector;
using UnityEngine;

namespace Hank.Core.Systems
{
    /// <summary>
    /// Written by Seth Riddensdale
    /// A class that interfaces with the SceneGroupManager. Designed to allow programmers to simply call "load this group of scenes"
    /// Referenced git-amend additive async multi-scene loader (see https://www.youtube.com/watch?v=JFP-cCFID7o)
    /// </summary>
    public class SceneLoader : MonoBehaviour
    {
        public static SceneLoader instance;
        
        [Title("Properties")]
        [SerializeField, Tooltip("Contains all scenes relevant to the main menu")]
        public SceneGroup menuGroup;
        
        [SerializeField, Tooltip("Contains all scenes relevant to gameplay")]
        public SceneGroup gameplayGroup;
        
        [SerializeField, Scene, Tooltip("Scenes that we shouldn't unload")]
        private string[] scenePathsToIgnore;
        
        [Title("Transitions")]
        [SerializeField]
        private SceneTransition _defaultSceneTransition;
        
        [SerializeField]
        private float _minHoldTime = 0.15f;

        public readonly SceneGroupManager manager = new SceneGroupManager();
        
        public bool isTransitioning { get; private set; }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogWarning($"[{nameof(SceneLoader)}] A second SceneLoader was found in \"{gameObject.scene.name}\". Destroying it.");
                Destroy(gameObject);
                return;
            }

            instance = this;

            // Never unload the scene this loader lives in (the Bootstrap scene), whatever the Inspector list says
            string ownScenePath = gameObject.scene.path;
            if (scenePathsToIgnore == null || !scenePathsToIgnore.Contains(ownScenePath))
            {
                scenePathsToIgnore = (scenePathsToIgnore ?? Array.Empty<string>()).Append(ownScenePath).ToArray();
            }

            // No transition assigned in the Inspector: build a plain black fade so transitions still work
            if (_defaultSceneTransition == null)
            {
                _defaultSceneTransition = FadeSceneTransition.CreateDefault(transform);
            }

            manager.OnSceneLoaded += OnSceneLoaded;
            manager.OnSceneUnloaded += OnSceneUnloaded;
            manager.OnSceneGroupLoaded += OnSceneGroupLoaded;
        }
        
        // Fire a debug message upon successfully loading a scene
        private void OnSceneLoaded(string scenePath) => Debug.Log($"[{nameof(SceneLoader)}] Loaded scene {Path.GetFileNameWithoutExtension(scenePath)}");
        // Fire a debug message upon successfully unloading a scene
        private void OnSceneUnloaded(string scenePath) => Debug.Log($"[{nameof(SceneLoader)}] Unloaded scene {Path.GetFileNameWithoutExtension(scenePath)}");
        // Fire a debug message upon successfully loading a scene group
        private void OnSceneGroupLoaded(SceneGroup sceneGroup) => Debug.Log($"[{nameof(SceneLoader)}] Loaded scene group {sceneGroup.sceneGroupName}");

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        /// <summary>
        /// Returns the menu or gameplay group that contains the given scene path, or null if neither does
        /// </summary>
        public SceneGroup FindGroupContaining(string scenePath)
        {
            if (menuGroup != null && menuGroup.Contains(scenePath)) return menuGroup;
            if (gameplayGroup != null && gameplayGroup.Contains(scenePath)) return gameplayGroup;
            return null;
        }

        /// <summary>
        /// Asynchronous load process for all additive scenes that belong to the "Menu" group
        /// If you want to wait for this operation to complete, you can either await it, or pass an callback to be fired on complete
        /// </summary>
        public async Task LoadMenuGroup(Action onComplete = null)
        {
            await LoadSceneGroup(menuGroup);
            onComplete?.Invoke();
        }

        /// <summary>
        /// Asynchronous load process for all additive scenes that belong to the "Gameplay" group
        /// If you want to wait for this operation to complete, you can either await it, or pass an callback to be fired on complete
        /// </summary>
        public async Task LoadGameplayGroup(Action onComplete = null)
        {
            await LoadSceneGroup(gameplayGroup);
            onComplete?.Invoke();
        }
        
        /// <summary>
        /// Asynchronous load process for all additive scenes that belong to the provided group. Immediate load, does not use transitions
        /// </summary>
        public async Task LoadSceneGroup(SceneGroup group)
        {
            if (group == null)
            {
                Debug.LogError($"[{nameof(SceneLoader)}]: Failed to load scene group! Provided group was null.");
                return;
            }

            // right now this doesn't get used for anything but use it for a loading screen later
            LoadingProgress progress = new LoadingProgress();
            await manager.LoadScenes(group, progress, scenePathsToIgnore);
        }

        /// <summary>
        /// Transitions to a scene group
        /// </summary>
        public async Awaitable TransitionAsync(SceneGroup nextGroup, Action onComplete = null)
        {
            if (isTransitioning)
            {
                Debug.LogWarning($"[{nameof(SceneLoader)}] A transition is already in progress! Ignoring new call to transition to \"{nextGroup.sceneGroupName}\"");
                return;
            }
            
            isTransitioning = true;
            var cancellationToken = destroyCancellationToken;
            _defaultSceneTransition.canvasGroup.blocksRaycasts = true;

            try
            {
                // transition in
                await _defaultSceneTransition.PlayInAsync(cancellationToken);
                
                // wait for load to complete
                float start = Time.unscaledTime;
                await LoadSceneGroup(nextGroup);

                // Give the new scenes one frame so their Start methods run before onComplete touches them
                await Awaitable.NextFrameAsync(cancellationToken);

                // Hold on this for a little bit so transitions arent jarring (this is optional, minHoldTime can be 0
                if (_minHoldTime > 0.0f)
                {
                    while (Time.unscaledTime < start + _minHoldTime)
                    {
                        await Awaitable.NextFrameAsync(cancellationToken);
                    }
                }
                // fire on complete then transition out
                onComplete?.Invoke();

                await _defaultSceneTransition.PlayOutAsync(cancellationToken);
            }
            finally
            {
                _defaultSceneTransition.canvasGroup.blocksRaycasts = false;
                isTransitioning = false;
            }
        }
    }
}
