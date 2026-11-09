using System;
using UnityEngine;

namespace CrashKombat.Characters
{
    /// <summary>Presentation timeline only; never changes the body's movement or recovery.</summary>
    [Serializable]
    public sealed class BigLaunchMotion
    {
        [Min(.01f)] public float flightDuration = .45f;
        [Min(0f)] public float flightHeight = .45f;
        [Tooltip("Local Y offset of the resting body relative to the normal pose.")]
        public float groundOffset = -.2f;
        [Range(0, 4)] public int bounceCount = 2;
        [Min(0f)] public float bounceHeight = .18f;
        [Min(.01f)] public float bounceDuration = .2f;
        [Range(.1f, .9f)] public float bounceDecay = .6f;
        [Tooltip("Start at the lying/ground-contact part of Down; avoids standing up again after BigLaunch.")]
        [Range(0f, .99f)] public float downStartNormalized = .5f;
        [Min(.01f)] public float downDuration = .35f;

        public int BounceCount => Mathf.Clamp(bounceCount, 0, 4);
        public float FlightDuration => Mathf.Max(.01f, flightDuration);
        private float Decay => Mathf.Clamp(bounceDecay, .1f, .9f);

        // All presentation phases fit inside the existing reaction, with a short final hold.
        public float TimelineTime(float elapsed, float reactionDuration)
        {
            float sequence = Mathf.Max(LandingTime(BounceCount), FlightDuration + Mathf.Max(.01f, downDuration)) + .05f;
            float scale = Mathf.Min(1f, Mathf.Max(.001f, reactionDuration) / sequence);
            return Mathf.Max(0f, elapsed) / scale;
        }

        public float LandingTime(int index)
        {
            float result = FlightDuration;
            for (int i = 0; i < index; i++) result += BounceDuration(i);
            return result;
        }

        private float BounceDuration(int index) => Mathf.Max(.01f, bounceDuration) * Mathf.Pow(Decay, index);

        public float HeightAt(float time)
        {
            if (time < FlightDuration)
            {
                float progress = Mathf.Clamp01(time / FlightDuration);
                return Mathf.Lerp(0f, groundOffset, progress) + Mathf.Max(0f, flightHeight) * 4f * progress * (1f - progress);
            }
            for (int i = 0; i < BounceCount; i++)
            {
                float progress = (time - LandingTime(i)) / BounceDuration(i);
                if (progress < 1f)
                    return groundOffset + Mathf.Max(0f, bounceHeight) * Mathf.Pow(Decay, i) * 4f * progress * (1f - progress);
            }
            return groundOffset;
        }

        public float DownProgress(float time) => Mathf.Lerp(Mathf.Clamp(downStartNormalized, 0f, .99f), 1f,
            Mathf.Clamp01((time - FlightDuration) / Mathf.Max(.01f, downDuration)));
    }
}
