using System;

namespace BawsaqOffline
{
    internal sealed class StoryEventDetector
    {
        private const int CompletionWindowMilliseconds = 10000;
        private StoryEvent? candidate;
        private int baseline;
        private int lastSeen;
        private int lastTime;
        private DateTime lastClock;
        private bool completionHeard;
        private bool wasPlaying;

        public StoryEvent? Observe(StoryEvent? running, int? completedCount, bool completionPlaying,
            int gameTime, DateTime clock)
        {
            if (!completedCount.HasValue || completedCount.Value < 0 || gameTime < lastTime || clock < lastClock)
                Reset();

            bool completionStarted = completionPlaying && !wasPlaying;
            wasPlaying = completionPlaying;
            lastTime = gameTime;
            lastClock = clock;
            if (!completedCount.HasValue || completedCount.Value < 0)
                return null;

            if (candidate.HasValue && ((running.HasValue && candidate != running) ||
                (long)gameTime - lastSeen > CompletionWindowMilliseconds))
                candidate = null;

            if (!candidate.HasValue)
            {
                if (running.HasValue)
                {
                    candidate = running;
                    baseline = completedCount.Value;
                    lastSeen = gameTime;
                    completionHeard = false;
                }
                return null;
            }

            if (running == candidate)
            {
                lastSeen = gameTime;
                completionHeard |= completionStarted;
            }

            long progress = (long)completedCount.Value - baseline;
            if (progress < 0 || progress > 1)
            {
                candidate = null;
                return null;
            }
            if (progress != 1 || !completionHeard)
                return null;

            StoryEvent completed = candidate.Value;
            candidate = null;
            return completed;
        }

        public void Reset()
        {
            candidate = null;
            lastTime = 0;
            lastClock = default(DateTime);
            wasPlaying = false;
        }
    }
}
