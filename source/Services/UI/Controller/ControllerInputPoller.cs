using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Playnite.SDK;

namespace PlayniteAchievements.Services.UI.Controller
{
    /// <summary>
    /// Polls every connected controller on one background thread and reports each change in a
    /// controller's held buttons. The thread runs only while at least one subscriber holds a lease:
    /// the hotkey service while controller shortcuts are enabled, and the settings page during
    /// capture. Handlers run on the poller thread and must marshal to the UI themselves.
    /// </summary>
    internal sealed class ControllerInputPoller
    {
        private const int PollIntervalMs = 16;

        private readonly object _sync = new object();
        private readonly List<Action<ControllerStateChange>> _handlers = new List<Action<ControllerStateChange>>();
        private bool _running;

        private ControllerInputPoller()
        {
        }

        public static ControllerInputPoller Shared { get; } = new ControllerInputPoller();

        /// <summary>Logger used by the poller thread; the first non-null assignment wins.</summary>
        public ILogger Logger
        {
            get => _logger;
            set
            {
                if (_logger == null)
                {
                    _logger = value;
                }
            }
        }

        private ILogger _logger;

        public IDisposable Subscribe(Action<ControllerStateChange> handler)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            lock (_sync)
            {
                _handlers.Add(handler);
                if (!_running)
                {
                    _running = true;
                    var thread = new Thread(Run)
                    {
                        IsBackground = true,
                        Name = "PlayniteAchievements controller poller",
                        Priority = ThreadPriority.BelowNormal
                    };
                    thread.Start();
                }
            }

            return new Lease(this, handler);
        }

        private void Unsubscribe(Action<ControllerStateChange> handler)
        {
            lock (_sync)
            {
                _handlers.Remove(handler);
            }
        }

        private void Run()
        {
            var logger = Logger;
            var reader = new ControllerStateReader(logger);
            var states = new List<ControllerDeviceState>();
            var last = new Dictionary<string, ControllerDeviceState>(StringComparer.Ordinal);
            logger?.Debug("Controller shortcut poller started.");

            while (true)
            {
                Action<ControllerStateChange>[] handlers;
                lock (_sync)
                {
                    if (_handlers.Count == 0)
                    {
                        _running = false;
                        logger?.Debug("Controller shortcut poller stopped.");
                        return;
                    }

                    handlers = _handlers.ToArray();
                }

                try
                {
                    states.Clear();
                    reader.Read(states);
                    Publish(states, last, handlers, logger);
                }
                catch (Exception ex)
                {
                    logger?.Debug(ex, "Controller shortcut poll failed.");
                }

                Thread.Sleep(PollIntervalMs);
            }
        }

        private static void Publish(
            List<ControllerDeviceState> states,
            Dictionary<string, ControllerDeviceState> last,
            Action<ControllerStateChange>[] handlers,
            ILogger logger)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var state in states)
            {
                seen.Add(state.DeviceKey);
                last.TryGetValue(state.DeviceKey, out var previous);
                if (previous.Buttons != state.Buttons)
                {
                    Notify(handlers, new ControllerStateChange(state.DeviceKey, state.Source, previous.Buttons, state.Buttons), logger);
                }

                last[state.DeviceKey] = state;
            }

            // A controller that disconnected releases everything it held.
            foreach (var gone in last.Keys.Where(key => !seen.Contains(key)).ToList())
            {
                var previous = last[gone];
                last.Remove(gone);
                if (previous.Buttons != 0)
                {
                    Notify(handlers, new ControllerStateChange(gone, previous.Source, previous.Buttons, 0), logger);
                }
            }
        }

        private static void Notify(Action<ControllerStateChange>[] handlers, ControllerStateChange change, ILogger logger)
        {
            foreach (var handler in handlers)
            {
                try
                {
                    handler(change);
                }
                catch (Exception ex)
                {
                    logger?.Debug(ex, "Controller shortcut handler failed.");
                }
            }
        }

        private sealed class Lease : IDisposable
        {
            private ControllerInputPoller _owner;
            private readonly Action<ControllerStateChange> _handler;

            public Lease(ControllerInputPoller owner, Action<ControllerStateChange> handler)
            {
                _owner = owner;
                _handler = handler;
            }

            public void Dispose()
            {
                Interlocked.Exchange(ref _owner, null)?.Unsubscribe(_handler);
            }
        }
    }
}
