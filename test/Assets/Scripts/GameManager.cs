using System;
using System.Collections.Generic;
using Hank.Core.Systems;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    // New states go at the END so the existing values don't change
    public enum EGameState
    {
        Playing,    // can enter cutscene, can enter battle, can pause
        Cutscene,   // cannot pause
        Paused,     // cannot enter battle or cutscene or play
        Battle,     // cannot pause or cutscene
        Boot,       // systems are starting up, nothing is loaded yet
        MainMenu,   // on the title menu
        Loading,    // a scene transition is running, nothing can move
    }

    // Which states each state is allowed to change into. Staying in the same state is always allowed.
    private static readonly Dictionary<EGameState, EGameState[]> allowedTransitions = new Dictionary<EGameState, EGameState[]>
    {
        { EGameState.Boot,     new[] { EGameState.MainMenu, EGameState.Loading, EGameState.Playing } },
        { EGameState.MainMenu, new[] { EGameState.Loading } },
        { EGameState.Loading,  new[] { EGameState.Playing, EGameState.MainMenu } },
        { EGameState.Playing,  new[] { EGameState.Cutscene, EGameState.Paused, EGameState.Battle, EGameState.Loading } },
        { EGameState.Cutscene, new[] { EGameState.Playing, EGameState.Loading } },
        { EGameState.Paused,   new[] { EGameState.Playing, EGameState.Loading } },
        { EGameState.Battle,   new[] { EGameState.Playing, EGameState.Loading } },
    };

    private EGameState state = EGameState.Boot;
    private SaveData activeSaveData = new SaveData();
    private bool isContinuing;

    #region - Accessors -
    public EGameState GameState { get { return state; } }
    public SaveData ActiveSaveData { get { return activeSaveData; } }

    /// <summary>
    /// True when the current session was started from a save file (Continue), false for a new game
    /// </summary>
    public bool IsContinuing { get { return isContinuing; } }
    #endregion

    #region - Delegates -
    public delegate void GameStateUpdated(EGameState state);
    public GameStateUpdated OnGameStateUpdated;
    #endregion

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Played a gameplay scene directly with the bootstrapper turned off: load the save now
        // so Start can put the player back where they saved
        if (!Bootstrapper.IsActive)
        {
            Debug.LogWarning($"[{nameof(GameManager)}] Started without the Bootstrap scene. Scene loading and the main menu won't work this session.");
            LoadSaveIfPresent();
        }
    }

    private void Start()
    {
        if (Instance != this || Bootstrapper.IsActive) return;

        EnterGameplayWorld();
        ChangeGameState(EGameState.Playing);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    #region - Game Flow -

    /// <summary>
    /// Called by the main menu once it has loaded
    /// </summary>
    public void EnterMainMenu()
    {
        ChangeGameState(EGameState.MainMenu);
    }

    /// <summary>
    /// Wipes the save file and starts the gameplay scenes from the beginning
    /// </summary>
    public void NewGame()
    {
        if (!CanStartTransition()) return;

        SaveManager.DeleteData();
        activeSaveData = new SaveData();
        isContinuing = false;

        BeginGameplay();
    }

    /// <summary>
    /// Loads the save file and starts the gameplay scenes from where the player saved.
    /// Returns false (and stays on the menu) if there's no save or it couldn't be read.
    /// </summary>
    public bool ContinueGame()
    {
        if (!CanStartTransition()) return false;

        if (!SaveManager.DoesSaveFileExist())
        {
            Debug.LogWarning($"[{nameof(GameManager)}] Continue was chosen but there's no save file.");
            return false;
        }

        try
        {
            activeSaveData = SaveManager.Load();
        }
        catch (Exception e)
        {
            Debug.LogError($"[{nameof(GameManager)}] Couldn't read the save file, staying on the menu. {e.Message}");
            return false;
        }

        isContinuing = true;
        BeginGameplay();
        return true;
    }

    /// <summary>
    /// Used by the Bootstrapper when Play was pressed in a gameplay scene: continue from the save if there is one,
    /// otherwise start fresh
    /// </summary>
    public void StartFromEditor()
    {
        if (!CanStartTransition()) return;

        LoadSaveIfPresent();
        BeginGameplay();
    }

    /// <summary>
    /// Leaves gameplay and goes back to the main menu. Unsaved progress is dropped.
    /// </summary>
    public void ReturnToMenu()
    {
        if (!CanStartTransition()) return;

        activeSaveData = new SaveData();
        isContinuing = false;

        // The room and the party's field objects go with the gameplay scene anyway; this also clears the
        // global managers' references to them
        RunTransition(SceneLoader.instance.menuGroup, LeaveGameplayWorld, EGameState.MainMenu);
    }

    private void LeaveGameplayWorld()
    {
        if (RoomManager.Instance != null) RoomManager.Instance.UnloadCurrentRoom();
        if (FollowerManager.Instance != null) FollowerManager.Instance.ResetAll();
        if (Party.Instance != null) Party.Instance.ResetParty();
    }

    private void BeginGameplay()
    {
        SceneLoader loader = SceneLoader.instance;

        string savedGroup = activeSaveData.sceneGroupName;
        if (isContinuing && !string.IsNullOrEmpty(savedGroup) && savedGroup != loader.gameplayGroup.sceneGroupName)
        {
            // Only one gameplay group exists for now. When there are more, look the saved one up here.
            Debug.LogWarning($"[{nameof(GameManager)}] Save was made in scene group \"{savedGroup}\", but only \"{loader.gameplayGroup.sceneGroupName}\" exists. Loading that instead.");
        }

        RunTransition(loader.gameplayGroup, EnterGameplayWorld, EGameState.Playing);
    }

    private bool CanStartTransition()
    {
        SceneLoader loader = SceneLoader.instance;
        if (loader == null)
        {
            Debug.LogError($"[{nameof(GameManager)}] No SceneLoader exists. Start the game from the Bootstrap scene.");
            return false;
        }

        if (loader.isTransitioning || state == EGameState.Loading)
        {
            Debug.LogWarning($"[{nameof(GameManager)}] A scene transition is already running.");
            return false;
        }

        return true;
    }

    // async void so exceptions still reach the console instead of disappearing into a discarded task
    private async void RunTransition(SceneGroup group, Action onLoaded, EGameState finalState)
    {
        ChangeGameState(EGameState.Loading);

        try
        {
            // onLoaded runs after the new scenes' Start methods, while the screen is still faded out
            await SceneLoader.instance.TransitionAsync(group, onLoaded);
        }
        catch (OperationCanceledException)
        {
            return; // the loader was destroyed (e.g. leaving Play mode)
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }

        ChangeGameState(finalState);
    }

    #endregion

    #region - Saving & Loading -

    private void LoadSaveIfPresent()
    {
        activeSaveData = new SaveData();
        isContinuing = false;

        if (!SaveManager.DoesSaveFileExist()) return;

        try
        {
            activeSaveData = SaveManager.Load();
            isContinuing = true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[{nameof(GameManager)}] Couldn't read the save file, starting fresh. {e.Message}");
        }
    }

    // Runs once the gameplay scenes have loaded, while the screen is still black: spawns the party (Hank alone on a
    // new game, the saved leader and followers when continuing), loads the room (the saved one when continuing,
    // otherwise the starting room) and restores the player's position.
    private void EnterGameplayWorld()
    {
        // Spawn the party first: loading the room places the leader at its spawn point
        SpawnParty();

        RoomManager rooms = RoomManager.Instance;
        if (rooms == null)
        {
            Debug.LogError($"[{nameof(GameManager)}] No RoomManager exists, so no room was loaded. Add the RoomManager prefab to the Bootstrapper's dependencies and start from the Bootstrap scene.");
        }
        else if (!rooms.LoadStartingRoom(isContinuing ? activeSaveData.roomId : null))
        {
            return;
        }

        // The saved position only makes sense in the saved room; an older save without a room id starts fresh
        if (!isContinuing || rooms == null || string.IsNullOrEmpty(activeSaveData.roomId) || rooms.CurrentRoomId != activeSaveData.roomId) return;

        UnitMovement leader = FindLeader();
        if (leader == null)
        {
            Debug.LogWarning($"[{nameof(GameManager)}] No leader (UnitMovement) in the loaded scenes. Couldn't restore the player position.");
            return;
        }

        Vector2 savedPosition = new Vector2(activeSaveData.hankPositionX, activeSaveData.hankPositionY);
        leader.transform.position = new Vector3(savedPosition.x, savedPosition.y, leader.transform.position.z);

        // Keep the physics body in step so interpolation doesn't drag the leader back for a frame
        if (leader.TryGetComponent(out Rigidbody2D body)) body.position = savedPosition;

        // Snap followers onto the leader so they don't trail in from the room's spawn point
        if (FollowerManager.Instance != null) FollowerManager.Instance.Clear();
    }

    private void SpawnParty()
    {
        Party party = Party.Instance;
        if (party == null)
        {
            Debug.LogError($"[{nameof(GameManager)}] No Party exists, so nobody was spawned. Add the Party prefab to the Bootstrapper's dependencies and start from the Bootstrap scene.");
            return;
        }

        // Followers from a previous session are gone with their scene; start the line from scratch
        if (FollowerManager.Instance != null) FollowerManager.Instance.ResetAll();

        // Spawn at the origin; the room load right after moves everyone to the right spot
        if (isContinuing) party.LoadFromSave(activeSaveData, Vector2.zero);
        else party.StartNewGame(Vector2.zero);
    }

    // The FollowerManager knows who leads; fall back to a search for scenes played without the bootstrapper
    private static UnitMovement FindLeader()
    {
        if (FollowerManager.Instance != null && FollowerManager.Instance.Leader != null) return FollowerManager.Instance.Leader;
        return FindFirstObjectByType<UnitMovement>();
    }

    public void ActivateSavePoint()
    {
        UnitMovement movement = FindLeader();
        RoomManager roomManager = RoomManager.Instance;

        if (movement == null || roomManager == null || roomManager.CurrentRoom == null)
        {
            Debug.LogError($"[{nameof(GameManager)}] Can't save: no leader (UnitMovement), RoomManager or loaded room.");
            return;
        }

        // Record position of leader
        activeSaveData.hankPositionX = movement.transform.position.x;
        activeSaveData.hankPositionY = movement.transform.position.y;

        // Record the scene group, scene and room the player is currently in
        SceneGroup activeGroup = SceneLoader.instance != null ? SceneLoader.instance.manager.activeSceneGroup : null;
        activeSaveData.sceneGroupName = activeGroup != null ? activeGroup.sceneGroupName : string.Empty;
        activeSaveData.currentSceneIndex = SceneManager.GetActiveScene().buildIndex;
        activeSaveData.roomId = roomManager.CurrentRoomId;

        // Record who is in the party, who leads and who is following (in line order)
        if (Party.Instance != null) Party.Instance.WriteToSave(activeSaveData);
        else Debug.LogWarning($"[{nameof(GameManager)}] No Party exists, so party members weren't saved.");

        // Save flag list
        // Save value lists

        if (SaveManager.Save(activeSaveData))
        {
            isContinuing = true;
        }
    }

    #endregion

    /// <summary>
    /// Changes the game state if the current state allows it. Returns false (and logs a warning) if it doesn't.
    /// </summary>
    public bool ChangeGameState(EGameState newState)
    {
        if (newState == state) return true;

        if (!allowedTransitions.TryGetValue(state, out EGameState[] allowed) || Array.IndexOf(allowed, newState) < 0)
        {
            Debug.LogWarning($"[{nameof(GameManager)}] Ignored game state change {state} -> {newState}: not allowed.");
            return false;
        }

        state = newState;
        OnGameStateUpdated?.Invoke(state);
        return true;
    }
}
