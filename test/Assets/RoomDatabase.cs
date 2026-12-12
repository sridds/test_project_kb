using System.Collections.Generic;
using System.Linq;
using TriInspector;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Every room prefab the RoomManager can load, looked up by room id.
/// Exits and save files refer to rooms by id, so rooms never hold direct references to each other.
/// </summary>
[CreateAssetMenu(fileName = "RoomDatabase", menuName = "Hank/Room Database")]
public class RoomDatabase : ScriptableObject
{
    [SerializeField, Tooltip("Room prefabs (each with a Room component on its root)")]
    private Room[] _rooms;

    [SerializeField, Dropdown(nameof(GetRoomIds)), Tooltip("Room a new game starts in")]
    private string _startingRoomId;

    private Dictionary<string, Room> lookup;

    public string StartingRoomId => !string.IsNullOrEmpty(_startingRoomId) ? _startingRoomId : _rooms != null && _rooms.Length > 0 && _rooms[0] != null ? _rooms[0].RoomId : string.Empty;

    private void OnEnable() => lookup = null;

    private void OnValidate() => lookup = null;

    public IEnumerable<string> GetRoomIds()
    {
        return (_rooms ?? new Room[0]).Where(r => r != null).Select(r => r.RoomId);
    }

    /// <summary>
    /// Returns the prefab for the given room id, or null if there isn't one
    /// </summary>
    public Room GetRoomPrefab(string roomId)
    {
        if (string.IsNullOrEmpty(roomId)) return null;

        if (lookup == null)
        {
            lookup = new Dictionary<string, Room>();
            foreach (Room room in _rooms ?? new Room[0])
            {
                if (room == null || lookup.ContainsKey(room.RoomId)) continue;
                lookup.Add(room.RoomId, room);
            }
        }

        lookup.TryGetValue(roomId, out Room prefab);
        return prefab;
    }

    /// <summary>
    /// Checks for duplicate room ids, duplicate exit ids and exits that lead nowhere. Logs every problem found.
    /// </summary>
    [Button("Validate Rooms")]
    private void ValidateFromInspector() => Validate();

    public bool Validate()
    {
        bool ok = true;
        var seen = new HashSet<string>();

        foreach (Room room in _rooms ?? new Room[0])
        {
            if (room == null)
            {
                Debug.LogWarning($"[{nameof(RoomDatabase)}] An empty slot in the room list.", this);
                ok = false;
                continue;
            }

            if (!seen.Add(room.RoomId))
            {
                Debug.LogError($"[{nameof(RoomDatabase)}] Two rooms share the id \"{room.RoomId}\".", room);
                ok = false;
            }

            var exitIds = new HashSet<string>();
            foreach (RoomExit exit in room.GetComponentsInChildren<RoomExit>(true))
            {
                if (!exitIds.Add(exit.ExitId))
                {
                    Debug.LogError($"[{nameof(RoomDatabase)}] Room \"{room.RoomId}\" has two exits with the id \"{exit.ExitId}\".", room);
                    ok = false;
                }

                if (!exit.HasDestination) continue;

                Room target = GetRoomPrefab(exit.TargetRoomId);
                if (target == null)
                {
                    Debug.LogError($"[{nameof(RoomDatabase)}] Exit \"{room.RoomId}/{exit.ExitId}\" leads to room \"{exit.TargetRoomId}\", which isn't in the database.", room);
                    ok = false;
                }
                else if (!target.GetComponentsInChildren<RoomExit>(true).Any(e => e.ExitId == exit.TargetExitId))
                {
                    Debug.LogError($"[{nameof(RoomDatabase)}] Exit \"{room.RoomId}/{exit.ExitId}\" leads to exit \"{exit.TargetExitId}\", which room \"{target.RoomId}\" doesn't have.", room);
                    ok = false;
                }
            }
        }

        if (!string.IsNullOrEmpty(_startingRoomId) && GetRoomPrefab(_startingRoomId) == null)
        {
            Debug.LogError($"[{nameof(RoomDatabase)}] Starting room \"{_startingRoomId}\" isn't in the database.", this);
            ok = false;
        }

        if (ok) Debug.Log($"[{nameof(RoomDatabase)}] All {seen.Count} rooms look good.", this);
        return ok;
    }

#if UNITY_EDITOR
    private static RoomDatabase cachedProjectDatabase;

    /// <summary>
    /// Editor only: the first RoomDatabase asset in the project, for inspector dropdowns
    /// </summary>
    public static RoomDatabase FindInProject()
    {
        if (cachedProjectDatabase != null) return cachedProjectDatabase;

        string guid = AssetDatabase.FindAssets($"t:{nameof(RoomDatabase)}").FirstOrDefault();
        if (guid == null) return null;

        cachedProjectDatabase = AssetDatabase.LoadAssetAtPath<RoomDatabase>(AssetDatabase.GUIDToAssetPath(guid));
        return cachedProjectDatabase;
    }
#endif
}
