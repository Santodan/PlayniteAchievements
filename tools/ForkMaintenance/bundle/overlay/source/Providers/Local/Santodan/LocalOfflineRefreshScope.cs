using System;
using System.Threading;

namespace PlayniteAchievements.Providers.Local
{
    /// <summary>
    /// Marks a Local refresh started with "Refresh from local files (offline)": the Local provider
    /// makes no network request (Steam schema, Community pages, native Xbox definitions), so the save
    /// is compared with the offline schema cache and the definitions the game already has. The
    /// refresh itself asks no metadata source (it uses PreferCachedDefinitions). Flows with the
    /// refresh's execution context, so concurrent refreshes started elsewhere are unaffected.
    /// </summary>
    internal static class LocalOfflineRefreshScope
    {
        private static readonly AsyncLocal<bool> Active = new AsyncLocal<bool>();

        public static bool IsActive => Active.Value;

        public static IDisposable Enter()
        {
            var previous = Active.Value;
            Active.Value = true;
            return new Scope(previous);
        }

        private sealed class Scope : IDisposable
        {
            private readonly bool _previous;
            private bool _disposed;

            public Scope(bool previous) => _previous = previous;

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                Active.Value = _previous;
            }
        }
    }
}
