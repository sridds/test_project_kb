using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TriInspector;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Written by Seth Riddensdale
/// Referenced git-amend additive async multi-scene loader (see https://www.youtube.com/watch?v=JFP-cCFID7o)
/// </summary>
namespace Hank.Core.Systems
{
    public enum ESceneType
    {
        ActiveScene,
        MainMenu,
        HUD
    }
    
    /// <summary>
    /// A group of SceneDatas that will be loaded all at once
    /// </summary>
    [Serializable]
    public class SceneGroup
    {
        public string sceneGroupName;
        public SceneData[] scenes;

        public string GetScenePathByType(ESceneType type)
        {
            return scenes.FirstOrDefault(s => s.sceneType == type)?.scenePath;
        }

        public bool Contains(string scenePath)
        {
            return !string.IsNullOrEmpty(scenePath) && scenes != null && scenes.Any(s => s.scenePath == scenePath);
        }
    }
    
    /// <summary>
    /// An implementation of IProgress that can be repurposed for a loading screen
    /// </summary>
    public class LoadingProgress : IProgress<float>
    {
        public event Action<float> progressed;

        public void Report(float value)
        {
            progressed?.Invoke(value);
        }
    }

    /// <summary>
    /// A container of our scene path and scene type bundled together
    /// </summary>
    [Serializable]
    public class SceneData
    {
        [Scene] 
        public string scenePath;
        public ESceneType sceneType;
    }
    
    /// <summary>
    /// Manages the loading of scene groups as additive bundles
    /// </summary>
    public class SceneGroupManager
    {
        // A group of scene operations that we can check the progress of
        public readonly struct AsyncOperationGroup
        {
            public readonly List<AsyncOperation> operations;
            public float Progress => operations.Count == 0 ? 0 : operations.Average(o => o.progress);
            public bool IsDone => operations.All(o => o.isDone) || operations.Count == 0;

            public AsyncOperationGroup(int initialCapacity)
            {
                operations = new List<AsyncOperation>(initialCapacity);
            }
        }

        public event Action<string> OnSceneLoaded = delegate { };
        public event Action<string> OnSceneUnloaded = delegate { };
        public event Action<SceneGroup> OnSceneGroupLoaded = delegate { };

        public SceneGroup activeSceneGroup { get; private set; }

        public async Task LoadScenes(SceneGroup sceneGroup, IProgress<float> progress, string[] ignores = null, bool reloadDupes = false)
        {
            activeSceneGroup = sceneGroup;
            var loadedScenes = new List<string>();
            await UnloadScenes(ignores);

            // what scenes are still open
            int sceneCount = SceneManager.sceneCount;

            for (int i = 0; i < sceneCount; i++)
                loadedScenes.Add(SceneManager.GetSceneAt(i).path);
            
            int totalScenesToLoad = activeSceneGroup.scenes.Length;
            var operationGroup = new AsyncOperationGroup(totalScenesToLoad);
            var startedScenes = new List<string>(totalScenesToLoad);

            for (int i = 0; i < totalScenesToLoad; i++)
            {
                var sceneData = sceneGroup.scenes[i];
                if (!reloadDupes && loadedScenes.Contains(sceneData.scenePath)) continue;

                var operation = SceneManager.LoadSceneAsync(sceneData.scenePath, LoadSceneMode.Additive);
                if (operation == null)
                {
                    // Unity returns null (and logs its own error) when the scene isn't in Build Settings
                    Debug.LogError($"[{nameof(SceneGroupManager)}] Couldn't start loading \"{sceneData.scenePath}\". Is it in Build Settings?");
                    continue;
                }

                operationGroup.operations.Add(operation);
                startedScenes.Add(sceneData.scenePath);
            }

            // post a progress report (if we have a loading scene this is where we update progress)
            while (!operationGroup.IsDone)
            {
                progress?.Report(operationGroup.Progress);
                await Awaitable.NextFrameAsync();
            }

            // only report scenes as loaded once they actually are
            foreach (var scenePath in startedScenes)
                OnSceneLoaded?.Invoke(scenePath);

            // find and set the active scene
            Scene activeScene = SceneManager.GetSceneByPath(activeSceneGroup.GetScenePathByType(ESceneType.ActiveScene));
            if(activeScene.IsValid())
                SceneManager.SetActiveScene(activeScene);
            
            OnSceneGroupLoaded?.Invoke(activeSceneGroup);
        }

        public async Task UnloadScenes(string[] ignores = null)
        {
            var scenes = new List<string>();
            var activeScene = SceneManager.GetActiveScene().path;
            int sceneCount = SceneManager.sceneCount;

            for (int i = sceneCount - 1; i >= 0; i--)
            {
                var sceneAt = SceneManager.GetSceneAt(i);
                if (!sceneAt.isLoaded) continue;
                var scenePath = sceneAt.path;
                if (ignores != null && ignores.Contains(scenePath)) continue;
                
                scenes.Add(scenePath);
            }

            var operationGroup = new AsyncOperationGroup(scenes.Count);

            foreach (var scene in scenes)
            {
                var operation = SceneManager.UnloadSceneAsync(scene);
                if (operation == null) continue;
                
                operationGroup.operations.Add(operation);
                OnSceneUnloaded?.Invoke(scene);
            }

            while (!operationGroup.IsDone)
            {
                await Awaitable.NextFrameAsync();
            }
        }
    }
}
