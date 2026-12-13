using System.Collections;
using UnityEngine;

/// <summary>
/// Lets an object trail behind the leader. Following has nothing to do with being in the Party: party members,
/// escorted NPCs, a stray dog, anything with this component can join or leave the line.
/// </summary>
public class Follower : MonoBehaviour
{
    // How long IsMoving stays true after the last movement. Bridges frames where the leader didn't move
    // (e.g. no physics step that frame) so walk animations don't flicker back to idle.
    private const float MOVING_GRACE_TIME = 0.08f;

    [HideInInspector]
    public FollowerManager followManager;   // set by the FollowerManager while this is in the line
    public EDirection direction;

    private float lastMovedTime = float.NegativeInfinity;

    /// <summary>
    /// True while this follower is moving (following the leader or walking into place). Use this, not the
    /// leader's IsMoving, to drive walk animations. Setting true marks a movement; setting false stops at once.
    /// </summary>
    public bool IsMoving
    {
        get { return Time.time - lastMovedTime <= MOVING_GRACE_TIME; }
        set { lastMovedTime = value ? Time.time : float.NegativeInfinity; }
    }

    public bool IsFollowing => followManager != null && followManager.IsFollowing(this);

    /// <summary>
    /// Joins the end of the line instantly (no walking into place)
    /// </summary>
    public void StartFollowing()
    {
        if (FollowerManager.Instance == null)
        {
            Debug.LogError($"[{nameof(Follower)}] No FollowerManager exists, so {name} can't follow. Start the game from the Bootstrap scene.");
            return;
        }

        FollowerManager.Instance.AddFollower(this);
    }

    /// <summary>
    /// Joins the end of the line and walks into place. Yields until everyone in line has arrived.
    /// </summary>
    public IEnumerator StartFollowingRoutine()
    {
        if (FollowerManager.Instance == null)
        {
            Debug.LogError($"[{nameof(Follower)}] No FollowerManager exists, so {name} can't follow. Start the game from the Bootstrap scene.");
            yield break;
        }

        yield return FollowerManager.Instance.JoinRoutine(this);
    }

    /// <summary>
    /// Leaves the line and stays where they are
    /// </summary>
    public void StopFollowing()
    {
        if (followManager != null) followManager.RemoveFollower(this);
        IsMoving = false;
    }

    private void OnDestroy()
    {
        if (followManager != null) followManager.RemoveFollower(this);
    }
}
