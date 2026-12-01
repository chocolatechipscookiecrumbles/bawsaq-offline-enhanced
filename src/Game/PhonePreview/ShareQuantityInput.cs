using System;

namespace BawsaqOffline
{
    internal sealed class ShareQuantityInput
    {
        private const int InitialDelayMs = 320;
        private const int RepeatIntervalMs = 85;
        private int direction;
        private int initialStep;
        private int pressedAt;
        private int nextRepeatAt;

        internal int Press(int newDirection, int step, int now)
        {
            if (direction == newDirection)
                return 0;
            direction = newDirection;
            initialStep = step;
            pressedAt = now;
            nextRepeatAt = unchecked(now + InitialDelayMs);
            return direction * initialStep;
        }

        internal int Repeat(int now)
        {
            if (direction == 0 || unchecked(now - nextRepeatAt) < 0)
                return 0;

            nextRepeatAt = unchecked(now + RepeatIntervalMs);
            int heldMs = unchecked(now - pressedAt);
            int acceleratedStep = heldMs >= 2500 ? 500 : heldMs >= 1600 ? 100 :
                heldMs >= 1000 ? 25 : heldMs >= 550 ? 5 : 1;
            return direction * Math.Max(initialStep, acceleratedStep);
        }

        internal void Release(int releasedDirection)
        {
            if (direction == releasedDirection)
                Stop();
        }

        internal void Stop()
        {
            direction = 0;
        }

        internal static int Limit(int quantity, int delta, int maximum)
        {
            return maximum <= 0 ? 0 : (int)Math.Max(1L, Math.Min(maximum, (long)quantity + delta));
        }
    }
}
