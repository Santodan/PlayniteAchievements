using System;

namespace PlayniteAchievements.Providers.Exophase
{
    /// <summary>
    /// Stops asking Exophase for award pages for a while once it keeps answering with its human
    /// check; one refresh can otherwise request dozens of pages that all fail.
    /// </summary>
    internal sealed class ExophaseBlockBreaker
    {
        internal const int Threshold = 3;
        internal static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(10);

        private readonly object _gate = new object();
        private readonly Func<DateTime> _now;
        private int _consecutive;
        private DateTime _blockedUntil;

        internal ExophaseBlockBreaker(Func<DateTime> now = null)
        {
            _now = now ?? (() => DateTime.UtcNow);
        }

        internal bool IsOpen
        {
            get { lock (_gate) return _now() < _blockedUntil; }
        }

        /// <summary>Returns true when this challenge starts a pause.</summary>
        internal bool RecordChallenge()
        {
            lock (_gate)
            {
                if (++_consecutive < Threshold || _now() < _blockedUntil) return false;
                _blockedUntil = _now() + Cooldown;
                return true;
            }
        }

        internal void RecordSuccess()
        {
            lock (_gate)
            {
                _consecutive = 0;
                _blockedUntil = default(DateTime);
            }
        }
    }
}
