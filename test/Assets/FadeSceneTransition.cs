using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace Hank.Core.Systems
{
    /// <summary>
    /// Fades a full-screen CanvasGroup to opaque on the way in and back to clear on the way out.
    /// Uses unscaled time so it still works while the game is paused.
    /// </summary>
    public class FadeSceneTransition : SceneTransition
    {
        /// <summary>
        /// Builds a black overlay canvas with this transition on it, for when none is assigned in the Inspector
        /// </summary>
        public static FadeSceneTransition CreateDefault(Transform parent, float inTime = 0.3f, float outTime = 0.3f)
        {
            var root = new GameObject("Scene Transition (Fade)");
            root.transform.SetParent(parent, false);

            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;

            var group = root.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            var image = new GameObject("Fade", typeof(RectTransform), typeof(Image));
            image.transform.SetParent(root.transform, false);
            var rect = (RectTransform)image.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            image.GetComponent<Image>().color = Color.black;

            var transition = root.AddComponent<FadeSceneTransition>();
            transition.canvasGroup = group;
            transition._inTime = inTime;
            transition._outTime = outTime;
            return transition;
        }

        public override Awaitable PlayInAsync(CancellationToken cancellationToken = default)
        {
            return FadeAsync(1f, _inTime, cancellationToken);
        }

        public override Awaitable PlayOutAsync(CancellationToken cancellationToken = default)
        {
            return FadeAsync(0f, _outTime, cancellationToken);
        }

        private async Awaitable FadeAsync(float targetAlpha, float duration, CancellationToken cancellationToken)
        {
            float startAlpha = canvasGroup.alpha;

            if (duration <= 0f)
            {
                canvasGroup.alpha = targetAlpha;
                return;
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                await Awaitable.NextFrameAsync(cancellationToken);

                // cap the step so a long hitch (like a scene load) doesn't skip the whole fade
                elapsed += Mathf.Min(Time.unscaledDeltaTime, MAX_STEP_DELTA);
                canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, elapsed / duration);
            }

            canvasGroup.alpha = targetAlpha;
        }
    }
}
