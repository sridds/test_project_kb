using UnityEngine;
using TriInspector;
using System.Collections.Generic;

/// <summary>
/// Put on any component inside a room prefab to hear about the room being loaded, entered and left
/// </summary>
public interface IRoomBehavior
{
    void OnRoomValidate(); // The room has just been loaded and the screen is still black
    void OnRoomEnter(); // The screen has started fading back in and the player can move
    void OnRoomExit(); // The player is leaving; the room is unloaded right after
}

/// <summary>
/// The root of a room prefab. The RoomManager instantiates one room at a time from the RoomDatabase.
/// Each room is built at its own coordinates; exits (RoomExit) anywhere under it lead to other rooms.
/// </summary>
public class Room : MonoBehaviour
{
    public enum ERoomMusicType
    {
        UseDefault,
        ExclusiveTrack,
        None
    }

    #region Inspector Fields
    [Title("Identity")]
    [SerializeField, Tooltip("Saved to the save file and used by exits to find this room. Empty uses the prefab's name.")]
    private string _roomId;

    [Title("Modifiers")]
    [SerializeField, Tooltip("Camera stays inside these bounds")]
    private BoxCollider2D _collider;
    [SerializeField, Tooltip("Where the party starts when this room is loaded without coming through an exit (new game). Empty uses the first exit, or the room's origin.")]
    private Transform _defaultSpawn;

    [Title("Music")]
    [SerializeField]
    private ERoomMusicType _musicPlayType;
    [SerializeField, ShowIf(nameof(_musicPlayType), ERoomMusicType.ExclusiveTrack)]
    private MusicStream _roomExclusiveMusic;

    [Title("Sound")]
    [SerializeField]
    private bool _hasEnteranceSound;
    [SerializeField]
    private bool _hasExitSound;
    [SerializeField, ShowIf(nameof(_hasEnteranceSound))]
    private AudioStream _roomEnterStream;
    [SerializeField, ShowIf(nameof(_hasExitSound))]
    private AudioStream _roomExitStream;
    #endregion

    #region Accessors
    public string RoomId => string.IsNullOrEmpty(_roomId) ? name : _roomId;
    public Bounds RoomBounds => _collider != null ? _collider.bounds : new Bounds(transform.position, Vector3.one * 10000f);
    public ERoomMusicType MusicPlayType => _musicPlayType;
    public MusicStream ExclusiveMusic => _roomExclusiveMusic;
    #endregion

    private readonly List<IRoomBehavior> roomBehaviors = new List<IRoomBehavior>();
    private readonly Dictionary<string, RoomExit> exits = new Dictionary<string, RoomExit>();
    private CameraController cam;

    private void Awake()
    {
        if (_collider == null) _collider = GetComponent<BoxCollider2D>();
        cam = FindFirstObjectByType<CameraController>();

        roomBehaviors.AddRange(GetComponentsInChildren<IRoomBehavior>(true));

        foreach (RoomExit exit in GetComponentsInChildren<RoomExit>(true))
        {
            if (exits.ContainsKey(exit.ExitId))
            {
                Debug.LogWarning($"[{nameof(Room)}] \"{RoomId}\" has two exits with the id \"{exit.ExitId}\". Only the first can be arrived at.");
                continue;
            }

            exits.Add(exit.ExitId, exit);
        }
    }

    public RoomExit GetExit(string exitId)
    {
        if (string.IsNullOrEmpty(exitId)) return null;
        exits.TryGetValue(exitId, out RoomExit exit);
        return exit;
    }

    /// <summary>
    /// Where the leader goes when the room is loaded without an entrance
    /// </summary>
    public Vector2 DefaultSpawnPosition
    {
        get
        {
            if (_defaultSpawn != null) return _defaultSpawn.position;

            foreach (RoomExit exit in exits.Values) return exit.ArrivalPosition;

            return transform.position;
        }
    }

    /// <summary>
    /// Called by the RoomManager right after the room is instantiated, while the screen is still black
    /// </summary>
    public void ValidateRoom()
    {
        UpdateCameraBounds();

        foreach (IRoomBehavior behavior in roomBehaviors) behavior.OnRoomValidate();
    }

    public void EnterRoom()
    {
        Debug.Log($"Entered room: [{RoomId}]");

        HandleAudioOnEnter();
        UpdateMusic();

        foreach (IRoomBehavior behavior in roomBehaviors) behavior.OnRoomEnter();
    }

    public void ExitRoom()
    {
        Debug.Log($"Exited room: [{RoomId}]");

        HandleAudioOnExit();

        foreach (IRoomBehavior behavior in roomBehaviors) behavior.OnRoomExit();
    }

    private void UpdateCameraBounds()
    {
        if (cam == null) cam = FindFirstObjectByType<CameraController>();
        if (cam == null)
        {
            Debug.LogWarning($"[{nameof(Room)}] No CameraController in the loaded scenes, so the camera bounds weren't set for \"{RoomId}\".");
            return;
        }

        cam.SetBounds(RoomBounds);
    }

    private void HandleAudioOnExit()
    {
        if (_hasExitSound && _roomExitStream != null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySound(_roomExitStream);
        }
    }

    private void HandleAudioOnEnter()
    {
        if (_hasEnteranceSound && _roomEnterStream != null && AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySound(_roomEnterStream);
        }
    }

    private void UpdateMusic()
    {
        AudioManager audio = AudioManager.Instance;
        if (audio == null) return;

        if (_musicPlayType == ERoomMusicType.ExclusiveTrack) audio.PlayTrack(_roomExclusiveMusic);
        else if (_musicPlayType == ERoomMusicType.UseDefault && audio.CurrentMusicTrack != audio.DefaultAreaMusic) audio.PlayTrack(audio.DefaultAreaMusic);
        else if (_musicPlayType == ERoomMusicType.None) audio.PauseMusic();
    }

    private void OnDrawGizmosSelected()
    {
        BoxCollider2D box = _collider != null ? _collider : GetComponent<BoxCollider2D>();
        if (box != null)
        {
            Gizmos.color = new Color(1, 1, 0, 0.3f);
            Gizmos.DrawCube(box.bounds.center, box.bounds.size);
        }

        if (_defaultSpawn != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(_defaultSpawn.position, 0.3f);
        }
    }
}
