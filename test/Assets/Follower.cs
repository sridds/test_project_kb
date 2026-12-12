using UnityEngine;

public class Follower : MonoBehaviour
{
    // How long IsMoving stays true after the last movement. Bridges frames where the leader didn't move
    // (e.g. no physics step that frame) so walk animations don't flicker back to idle.
    private const float MOVING_GRACE_TIME = 0.08f;

    public FollowerManager followManager;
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
}
