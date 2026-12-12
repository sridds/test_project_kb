using System.Collections.Generic;
using TriInspector;
using UnityEngine;
using UnityEngine.Serialization;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// A doorway out of a room, and the spot the party arrives at when they come in through it.
/// Walking into its trigger asks the RoomManager to load the target room and place the party at the target exit.
/// A room can have as many exits as it needs; each one names the room and exit it leads to.
/// </summary>
public class RoomExit : MonoBehaviour
{
    [Title("Identity")]
    [SerializeField, Tooltip("Unique within this room. Other rooms' exits point here by this id.")]
    private string _exitId = "Exit";

    [Title("Destination")]
    [SerializeField, Dropdown(nameof(GetRoomIds), ValidationMessageType = TriMessageType.Warning)]
    [Tooltip("Room this exit leads to (the room's id in the RoomDatabase). Leave empty for an entrance-only spot.")]
    private string _targetRoomId;

    [SerializeField, Dropdown(nameof(GetTargetExitIds), ValidationMessageType = TriMessageType.Warning)]
    [Tooltip("Exit in the target room the party arrives at")]
    private string _targetExitId;

    [Title("Arrival")]
    [SerializeField, FormerlySerializedAs("_enterDirection")]
    [Tooltip("Which way to step away from this exit when arriving through it, so the party doesn't land back on the trigger")]
    private EDirection _arriveDirection = EDirection.Down;

    [SerializeField, Min(0f), Tooltip("How far (world units) from the exit the party is placed when arriving")]
    private float _arriveDistance = 1.0f;

    private Room room;

    public string ExitId => _exitId;
    public string TargetRoomId => _targetRoomId;
    public string TargetExitId => _targetExitId;
    public bool HasDestination => !string.IsNullOrEmpty(_targetRoomId);
    public EDirection ArriveDirection => _arriveDirection;
    public Room Room => room != null ? room : room = GetComponentInParent<Room>();

    /// <summary>
    /// Where the leader is placed when arriving in this room through this exit
    /// </summary>
    public Vector2 ArrivalPosition => (Vector2)transform.position + _arriveDirection.ToVector() * _arriveDistance;

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!collision.CompareTag("Leader")) return;
        if (!HasDestination) return;

        if (RoomManager.Instance == null)
        {
            Debug.LogError($"[{nameof(RoomExit)}] \"{name}\" was entered but no RoomManager exists. Start the game from the Bootstrap scene.");
            return;
        }

        RoomManager.Instance.TravelThrough(this);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = HasDestination ? new Color(0.2f, 0.6f, 1f, 0.8f) : new Color(0.6f, 0.6f, 0.6f, 0.8f);
        Gizmos.DrawLine(transform.position, ArrivalPosition);
        Gizmos.DrawWireSphere(ArrivalPosition, 0.2f);
    }

    #region - Editor dropdowns -

    // Always compiled so the Dropdown attributes resolve; they only return values in the editor
    private IEnumerable<string> GetRoomIds()
    {
        var ids = new List<string> { string.Empty };
#if UNITY_EDITOR
        RoomDatabase database = RoomDatabase.FindInProject();
        if (database != null) ids.AddRange(database.GetRoomIds());
#endif
        return ids;
    }

    private IEnumerable<string> GetTargetExitIds()
    {
        var ids = new List<string> { string.Empty };
#if UNITY_EDITOR
        RoomDatabase database = RoomDatabase.FindInProject();
        Room target = database != null ? database.GetRoomPrefab(_targetRoomId) : null;
        if (target != null)
        {
            foreach (RoomExit exit in target.GetComponentsInChildren<RoomExit>(true))
            {
                ids.Add(exit.ExitId);
            }
        }
#endif
        return ids;
    }

    #endregion
}
