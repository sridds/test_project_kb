using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Makes followers trail behind the leader along the exact path the leader walked.
///
/// Global: created once by the Bootstrapper and lives in the Bootstrap scene. The leader and the followers live in
/// the gameplay scene and are handed to it at runtime (SetLeader / AddFollower / JoinRoutine). Following is
/// independent of the Party: anything with a Follower component can follow, party member or not.
///
/// The leader's path is recorded as a trail of points (newest first), each remembering which way the leader
/// was facing there. Follower i stands at a fixed walking distance of (i + 1) * spacing behind the leader along
/// that trail and faces the way the leader faced at that spot, so spacing stays the same whether the leader
/// walks or runs, followers stop exactly when the leader stops, and diagonal movement keeps one facing.
/// </summary>
public class FollowerManager : MonoBehaviour
{
    public static FollowerManager Instance { get; private set; }

    private const float MIN_RECORD_DISTANCE = 0.02f;   // leader must move this far before a new trail point is recorded
    private const float TRAIL_MARGIN = 1.0f;           // extra trail kept past the last follower
    private const float MOVING_THRESHOLD = 0.0001f;

    private struct TrailPoint
    {
        public Vector2 position;
        public EDirection direction;   // the leader's facing when it reached this point

        public TrailPoint(Vector2 position, EDirection direction)
        {
            this.position = position;
            this.direction = direction;
        }
    }

    [Header("Modifiers")]
    [SerializeField, Tooltip("Walking distance (world units) between each follower along the leader's path")]
    private float _followerSpacing = 1.9f;

    [SerializeField, Tooltip("How fast a new follower walks to their place in line. 0 uses the leader's walk speed.")]
    private float _joinWalkSpeed = 0f;

    [SerializeField, Tooltip("Keeps each follower a whole number of pixels away from the leader so they don't shimmer against it. Match the Pixel Perfect Camera's Assets PPU; 0 turns it off.")]
    private float _pixelsPerUnit = 16f;

    private UnitMovement leader;
    private readonly List<Follower> followerList = new List<Follower>();

    // Leader's path, newest point first. The leader's current position is always the implicit head of the trail.
    private readonly List<TrailPoint> trail = new List<TrailPoint>();

    // Followers currently being walked into place by a coroutine; normal following leaves them alone
    private readonly HashSet<Follower> arranging = new HashSet<Follower>();

    #region - Accessors -
    public float FollowerSpacing => _followerSpacing;
    public UnitMovement Leader => leader;
    public bool HasLeader => leader != null;

    /// <summary>
    /// Everyone following the leader, in line order (first is right behind the leader)
    /// </summary>
    public IReadOnlyList<Follower> Followers => followerList;
    #endregion

    private Vector2 LeaderPosition => leader.transform.position;

    // Statics survive play sessions when domain reload is turned off, so reset them on every Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Instance = null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning($"[{nameof(FollowerManager)}] A second FollowerManager was found on \"{name}\" in \"{gameObject.scene.name}\". Removing it. The FollowerManager is created by the Bootstrapper; remove this one from the scene.");
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    #region - Leader -

    /// <summary>
    /// Makes this unit the one everyone follows. The current followers stack on the new leader.
    /// Pass null to stop following anyone (followers stay where they are).
    /// </summary>
    public void SetLeader(UnitMovement newLeader)
    {
        if (newLeader == leader) return;

        leader = newLeader;
        trail.Clear();

        if (leader != null) Clear();
    }

    /// <summary>
    /// Drops the leader and every follower. Used when leaving gameplay (their objects unload with the scene).
    /// </summary>
    public void ResetAll()
    {
        StopAllCoroutines();
        arranging.Clear();

        foreach (Follower follower in followerList)
        {
            if (follower != null) follower.followManager = null;
        }

        followerList.Clear();
        trail.Clear();
        leader = null;
    }

    #endregion

    /// <summary>
    /// Forgets the path walked so far and stacks every follower on the leader (used after room transitions).
    /// Followers peel off one by one as the leader starts walking.
    /// </summary>
    public void Clear()
    {
        trail.Clear();
        if (leader == null) return;

        trail.Add(new TrailPoint(LeaderPosition, leader.Direction));

        foreach (Follower follower in followerList)
        {
            if (follower == null) continue;

            follower.transform.position = new Vector3(LeaderPosition.x, LeaderPosition.y, follower.transform.position.z);
            follower.direction = leader.Direction;
            follower.IsMoving = false;
        }
    }

    private void LateUpdate()
    {
        // Followers in an unloaded scene are gone; drop them so they don't hold a place in line
        followerList.RemoveAll(follower => follower == null);

        if (leader == null) return;

        // Runs after physics (and Rigidbody interpolation) has moved the leader this frame
        RecordLeaderPosition();
        UpdateFollowerPositions();
    }

    private void RecordLeaderPosition()
    {
        if (trail.Count == 0 || Vector2.Distance(LeaderPosition, trail[0].position) >= MIN_RECORD_DISTANCE)
        {
            trail.Insert(0, new TrailPoint(LeaderPosition, leader.Direction));
            TrimTrail();
        }
    }

    private void UpdateFollowerPositions()
    {
        for (int i = 0; i < followerList.Count; i++)
        {
            Follower follower = followerList[i];
            if (follower == null || arranging.Contains(follower)) continue;

            Vector2 target = AlignToLeader(SampleTrail(SlotDistance(i), out EDirection? facing));
            Vector2 current = follower.transform.position;

            if (facing.HasValue) follower.direction = facing.Value;

            // Only ever set IsMoving to true here: Follower keeps it true for a moment, so a frame where the
            // leader happens not to move doesn't snap the walk animation back to idle
            if ((target - current).sqrMagnitude <= MOVING_THRESHOLD * MOVING_THRESHOLD) continue;

            follower.IsMoving = true;
            follower.transform.position = new Vector3(target.x, target.y, follower.transform.position.z);
        }
    }

    #region - Joining -

    /// <summary>
    /// Adds a follower to the end of the line instantly (no walking). Prefer JoinRoutine for in-game joins.
    /// </summary>
    public void AddFollower(Follower newFollower)
    {
        if (newFollower == null || followerList.Contains(newFollower)) return;

        newFollower.followManager = this;
        followerList.Add(newFollower);

        if (leader != null) EnsureTrailLength(SlotDistance(followerList.Count - 1));
    }

    public void RemoveFollower(Follower follower)
    {
        if (follower == null) return;

        followerList.Remove(follower);
        arranging.Remove(follower);
        if (follower.followManager == this) follower.followManager = null;
    }

    public bool IsFollowing(Follower follower) => follower != null && followerList.Contains(follower);

    /// <summary>
    /// Adds a follower to the end of the line and walks them to their place in it. Anyone already following
    /// who isn't standing in their place (e.g. still stacked on the leader after a room change) walks into
    /// place at the same time. Yields until everyone has arrived. With no leader it just adds them.
    /// </summary>
    public IEnumerator JoinRoutine(Follower newFollower)
    {
        if (newFollower == null || followerList.Contains(newFollower)) yield break;

        if (leader == null)
        {
            Debug.LogWarning($"[{nameof(FollowerManager)}] {newFollower.name} joined the line but there's no leader yet. They'll start following once one is set.");
            AddFollower(newFollower);
            yield break;
        }

        newFollower.followManager = this;
        followerList.Add(newFollower);

        // Make sure the trail reaches the new last place in line, even if the leader hasn't walked that far yet
        EnsureTrailLength(SlotDistance(followerList.Count - 1));

        float speed = _joinWalkSpeed > 0f ? _joinWalkSpeed : leader.WalkSpeed;
        var walks = new List<Coroutine>();

        for (int i = 0; i < followerList.Count; i++)
        {
            Follower follower = followerList[i];
            if (follower == null) continue;

            Vector2 slot = AlignToLeader(SampleTrail(SlotDistance(i), out _));
            bool needsToMove = follower == newFollower || Vector2.Distance(follower.transform.position, slot) > MIN_RECORD_DISTANCE;
            if (!needsToMove) continue;

            arranging.Add(follower);
            walks.Add(StartCoroutine(WalkToSlotRoutine(follower, i, speed)));
        }

        foreach (Coroutine walk in walks)
        {
            yield return walk;
        }
    }

    private IEnumerator WalkToSlotRoutine(Follower follower, int index, float speed)
    {
        Vector2 slot = AlignToLeader(SampleTrail(SlotDistance(index), out EDirection? slotFacing));

        // Pick one facing for the whole walk so a diagonal walk doesn't flip between two directions
        follower.direction = DominantDirection(slot - (Vector2)follower.transform.position, follower.direction);

        while (follower != null && leader != null && Vector2.Distance(follower.transform.position, slot) > MOVING_THRESHOLD)
        {
            Vector2 next = Vector2.MoveTowards(follower.transform.position, slot, speed * Time.deltaTime);

            follower.IsMoving = true;
            follower.transform.position = new Vector3(next.x, next.y, follower.transform.position.z);

            yield return null;
        }

        if (follower == null) yield break;

        // Arrived: face the way the line is facing so the first step afterwards looks natural
        follower.direction = slotFacing ?? (leader != null ? leader.Direction : follower.direction);
        follower.IsMoving = false;
        arranging.Remove(follower);
    }

    #endregion

    #region - Trail -

    private float SlotDistance(int followerIndex) => (followerIndex + 1) * _followerSpacing;

    /// <summary>
    /// Returns the point the given walking distance behind the leader along the trail, and the way the leader
    /// was facing when it walked through there. Beyond the end of the trail it clamps to the trail's last point
    /// and returns no facing.
    /// </summary>
    private Vector2 SampleTrail(float distance, out EDirection? facing)
    {
        Vector2 newer = LeaderPosition;
        EDirection newerFacing = leader.Direction;
        float remaining = distance;

        for (int i = 0; i < trail.Count; i++)
        {
            TrailPoint older = trail[i];
            float segmentLength = Vector2.Distance(newer, older.position);

            if (segmentLength > 0f && remaining <= segmentLength)
            {
                // The facing recorded at the newer end is the input the leader held while walking this segment
                facing = newerFacing;
                return Vector2.Lerp(newer, older.position, remaining / segmentLength);
            }

            remaining -= segmentLength;
            newer = older.position;
            newerFacing = older.direction;
        }

        facing = null;
        return newer;
    }

    /// <summary>
    /// Rounds a follower position so its offset from the leader is a whole number of pixels. The leader and
    /// followers then cross pixel boundaries on the same frames instead of shimmering against each other.
    /// </summary>
    private Vector2 AlignToLeader(Vector2 position)
    {
        if (_pixelsPerUnit <= 0f) return position;

        Vector2 offset = position - LeaderPosition;
        offset.x = Mathf.Round(offset.x * _pixelsPerUnit) / _pixelsPerUnit;
        offset.y = Mathf.Round(offset.y * _pixelsPerUnit) / _pixelsPerUnit;
        return LeaderPosition + offset;
    }

    private float TrailLength()
    {
        float length = 0f;
        Vector2 newer = LeaderPosition;

        foreach (TrailPoint older in trail)
        {
            length += Vector2.Distance(newer, older.position);
            newer = older.position;
        }

        return length;
    }

    /// <summary>
    /// Extends the tail of the trail until it is at least `length` long, continuing in the direction the trail
    /// was already heading (or straight behind the leader if there's no trail yet).
    /// </summary>
    private void EnsureTrailLength(float length)
    {
        if (trail.Count == 0) trail.Add(new TrailPoint(LeaderPosition, leader.Direction));

        float missing = length - TrailLength();
        if (missing <= 0f) return;

        TrailPoint tail = trail[trail.Count - 1];
        Vector2 beforeTail = trail.Count > 1 ? trail[trail.Count - 2].position : LeaderPosition;
        Vector2 outward = tail.position - beforeTail;

        EDirection facing = tail.direction;
        if (outward.sqrMagnitude < 0.0001f)
        {
            // No path walked yet: line up straight behind the leader, facing the same way
            outward = -leader.Direction.ToVector();
            facing = leader.Direction;
            trail[trail.Count - 1] = new TrailPoint(tail.position, facing);
        }

        trail.Add(new TrailPoint(tail.position + outward.normalized * missing, facing));
    }

    private void TrimTrail()
    {
        float keepLength = SlotDistance(followerList.Count - 1) + TRAIL_MARGIN;
        float length = 0f;
        Vector2 newer = LeaderPosition;

        for (int i = 0; i < trail.Count; i++)
        {
            length += Vector2.Distance(newer, trail[i].position);
            newer = trail[i].position;

            if (length > keepLength)
            {
                // Keep this point (it covers the needed length) and drop everything older
                int removeFrom = i + 1;
                if (removeFrom < trail.Count) trail.RemoveRange(removeFrom, trail.Count - removeFrom);
                return;
            }
        }
    }

    private static EDirection DominantDirection(Vector2 delta, EDirection fallback)
    {
        if (delta.sqrMagnitude < 0.000001f) return fallback;

        if (Mathf.Abs(delta.x) >= Mathf.Abs(delta.y))
            return delta.x > 0f ? EDirection.Right : EDirection.Left;

        return delta.y > 0f ? EDirection.Up : EDirection.Down;
    }

    #endregion

    private void OnDrawGizmosSelected()
    {
        if (trail.Count == 0 || leader == null) return;

        Gizmos.color = Color.cyan;
        Vector2 newer = LeaderPosition;
        foreach (TrailPoint older in trail)
        {
            Gizmos.DrawLine(newer, older.position);
            newer = older.position;
        }

        Gizmos.color = Color.magenta;
        for (int i = 0; i < followerList.Count; i++)
        {
            Gizmos.DrawWireSphere(SampleTrail(SlotDistance(i), out _), 0.15f);
        }
    }
}
