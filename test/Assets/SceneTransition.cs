using System.Threading;
using TriInspector;
using UnityEngine;

namespace Hank.Core.Systems
{
    /// <summary>
    /// Written by Seth Riddensdale
    /// Basic definition for a transition between scenes
    /// Inheritors should define PlayInAsync and PlayOutAsync, they decide how the transition actually happens
    /// </summary>
    public abstract class SceneTransition : MonoBehaviour
    {
        protected const float MAX_STEP_DELTA = 1f / 30f;
        
        [Title("Properties")]
        [field: SerializeField]
        public CanvasGroup canvasGroup { get; protected set; }
        [SerializeField]
        protected float _inTime;
        [SerializeField]
        protected float _outTime;

        public abstract Awaitable PlayInAsync(CancellationToken cancellationToken = default);
        public abstract Awaitable PlayOutAsync(CancellationToken cancellationToken = default);
    }
}