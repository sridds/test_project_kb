using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Loads one room at a time from prefabs listed in the RoomDatabase, instead of keeping every room in the scene.
/// Created once by the Bootstrapper and lives in the Bootstrap scene; rooms are instantiated into the active
/// gameplay scene so they unload with it.
///
/// Flow:
///  - GameManager calls LoadStartingRoom while the gameplay scenes are loading (screen still black)
///  - A RoomExit calls TravelThrough when the leader walks into it: fade out, swap the room prefab,
///    place the party at the target exit, fade back in
///  - GameManager calls UnloadCurrentRoom when leaving gameplay
/// </summary>
public class RoomManager : MonoBehaviour
{
    public static RoomManager Instance { get; private set; }

    [SerializeField]
    private RoomDatabase _database;

    [SerializeField]
    private float _roomFadeInTime = 0.3f;

    [SerializeField]
    private float _roomFadeOutTime = 0.3f;

    [SerializeField, Tooltip("Pause on the black screen after the new room is placed, before fading back in")]
    private float _blackHoldTime = 0.1f;

    private Room currentRoom;
    private bool isTransitioning;

    #region - Accessors -
    public RoomDatabase Database => _database;
    public Room CurrentRoom => currentRoom;
    public string CurrentRoomId => currentRoom != null ? currentRoom.RoomId : string.Empty;
    public bool IsTransitioning => isTransitioning;
    #endregion

    /// <summary>
    /// Fired once a room has been instantiated and the party placed in it (screen is still black)
    /// </summary>
    public event Action<Room> OnRoomLoaded;

    // Statics survive play sessions when domain reload is turned off, so reset them on every Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Only the component: it may sit on an object that holds other things (e.g. the old "Rooms" parent)
            Debug.LogWarning($"[{nameof(RoomManager)}] A second RoomManager was found on \"{name}\" in \"{gameObject.scene.name}\". Removing it. The RoomManager is created by the Bootstrapper; remove this one from the scene.");
            Destroy(this);
            return;
        }

        Instance = this;

        if (_database == null)
        {
            Debug.LogError($"[{nameof(RoomManager)}] No RoomDatabase assigned. Rooms can't be loaded.");
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    #region - Loading -

    /// <summary>
    /// Replaces whatever room is loaded with the given one and puts the party at its default spawn.
    /// Call while the screen is hidden. An empty or unknown id falls back to the database's starting room.
    /// Returns false if no room could be loaded.
    /// </summary>
    public bool LoadStartingRoom(string roomId = null)
    {
        if (_database == null)
        {
            Debug.LogError($"[{nameof(RoomManager)}] No RoomDatabase assigned. Can't load a room.");
            return false;
        }

        Room prefab = _database.GetRoomPrefab(roomId);
        if (prefab == null)
        {
            if (!string.IsNullOrEmpty(roomId))
            {
                Debug.LogWarning($"[{nameof(RoomManager)}] Room \"{roomId}\" isn't in the RoomDatabase. Loading the starting room \"{_database.StartingRoomId}\" instead.");
            }

            prefab = _database.GetRoomPrefab(_database.StartingRoomId);
        }

        if (prefab == null)
        {
            Debug.LogError($"[{nameof(RoomManager)}] The RoomDatabase has no starting room. Add room prefabs to it.");
            return false;
        }

        UnloadCurrentRoom();

        Room room = SpawnRoom(prefab);
        PlaceParty(room.DefaultSpawnPosition);
        room.ValidateRoom();
        OnRoomLoaded?.Invoke(room);
        room.EnterRoom();
        return true;
    }

    /// <summary>
    /// Destroys the loaded room, if any. Called when leaving gameplay.
    /// </summary>
    public void UnloadCurrentRoom()
    {
        if (currentRoom != null)
        {
            // Deactivate first: Destroy waits until the end of the frame and the old triggers mustn't fire meanwhile
            currentRoom.gameObject.SetActive(false);
            Destroy(currentRoom.gameObject);
        }

        currentRoom = null;
    }

    private Room SpawnRoom(Room prefab)
    {
        Scene target = SceneManager.GetActiveScene();
        if (target == gameObject.scene)
        {
            Debug.LogWarning($"[{nameof(RoomManager)}] The active scene is the Bootstrap scene, so room \"{prefab.RoomId}\" won't unload with the gameplay scenes. Give the gameplay scene group an ActiveScene entry.");
        }

        // Rooms are authored at their own coordinates, so keep the prefab's position
        Room room = Instantiate(prefab);
        room.name = prefab.name;
        SceneManager.MoveGameObjectToScene(room.gameObject, target);

        currentRoom = room;
        return room;
    }

    #endregion

    #region - Travel -

    /// <summary>
    /// Takes the party through the given exit into the room it leads to
    /// </summary>
    public void TravelThrough(RoomExit exit)
    {
        if (exit == null || isTransitioning) return;

        if (GameManager.Instance != null && GameManager.Instance.GameState != GameManager.EGameState.Playing) return;

        if (_database == null)
        {
            Debug.LogError($"[{nameof(RoomManager)}] No RoomDatabase assigned. Can't travel through \"{exit.name}\".");
            return;
        }

        Room prefab = _database.GetRoomPrefab(exit.TargetRoomId);
        if (prefab == null)
        {
            Debug.LogError($"[{nameof(RoomManager)}] Exit \"{CurrentRoomId}/{exit.ExitId}\" leads to room \"{exit.TargetRoomId}\", which isn't in the RoomDatabase.");
            return;
        }

        StartCoroutine(TravelRoutine(prefab, exit.TargetExitId));
    }

    private IEnumerator TravelRoutine(Room nextPrefab, string arrivalExitId)
    {
        isTransitioning = true;

        try
        {
            if (GameManager.Instance != null) GameManager.Instance.ChangeGameState(GameManager.EGameState.Cutscene);

            Fader fader = FindFirstObjectByType<Fader>();
            if (fader != null) fader.FadeIn(_roomFadeInTime);

            if (ShouldFadeMusic(nextPrefab)) AudioManager.Instance.FadeOutMusic(_roomFadeInTime);

            if (currentRoom != null) currentRoom.ExitRoom();

            yield return new WaitForSecondsRealtime(_roomFadeInTime);

            // Swap rooms while the screen is black
            UnloadCurrentRoom();
            Room room = SpawnRoom(nextPrefab);

            RoomExit arrival = room.GetExit(arrivalExitId);
            if (arrival == null)
            {
                Debug.LogWarning($"[{nameof(RoomManager)}] Room \"{room.RoomId}\" has no exit \"{arrivalExitId}\". Placing the party at its default spawn.");
            }

            PlaceParty(arrival != null ? arrival.ArrivalPosition : room.DefaultSpawnPosition);
            room.ValidateRoom();
            OnRoomLoaded?.Invoke(room);

            yield return new WaitForSecondsRealtime(_blackHoldTime);

            room.EnterRoom();
            if (fader != null) fader.FadeOut(_roomFadeOutTime);
            if (GameManager.Instance != null) GameManager.Instance.ChangeGameState(GameManager.EGameState.Playing);
        }
        finally
        {
            isTransitioning = false;
        }
    }

    // Fade the current music out when the next room plays something else (or nothing)
    private static bool ShouldFadeMusic(Room nextRoom)
    {
        AudioManager audio = AudioManager.Instance;
        if (audio == null) return false;

        switch (nextRoom.MusicPlayType)
        {
            case Room.ERoomMusicType.ExclusiveTrack:
                return audio.CurrentMusicTrack != nextRoom.ExclusiveMusic;
            case Room.ERoomMusicType.None:
                return true;
            default:
                return audio.CurrentMusicTrack != audio.DefaultAreaMusic;
        }
    }

    #endregion

    #region - Party -

    /// <summary>
    /// Moves the leader to the position and stacks the followers on them
    /// </summary>
    private static void PlaceParty(Vector2 position)
    {
        FollowerManager followers = FollowerManager.Instance;

        // The FollowerManager knows who leads; fall back to the tag for scenes played without the bootstrapper
        GameObject leader = followers != null && followers.Leader != null ? followers.Leader.gameObject : GameObject.FindWithTag("Leader");
        if (leader == null)
        {
            Debug.LogWarning($"[{nameof(RoomManager)}] No leader exists. The party wasn't moved.");
            return;
        }

        leader.transform.position = new Vector3(position.x, position.y, leader.transform.position.z);

        // Keep the physics body in step so interpolation doesn't drag the leader back for a frame
        Rigidbody2D body = leader.GetComponent<Rigidbody2D>();
        if (body != null)
        {
            body.position = position;
            body.linearVelocity = Vector2.zero;
        }

        if (followers != null) followers.Clear();
    }

    #endregion
}
